using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using K4os.Compression.LZ4.Streams;

namespace Alalmie.Tool;

// Reads official Samsung .tar / .tar.md5 packages without extracting them to disk.
internal static class SamsungFirmwarePackage
{
    internal sealed record Entry(string Slot, string Package, string Name, long Offset, long StoredLength, bool Lz4, long FlashLength)
    {
        internal string FileName => Name.Split('/', '\\')[^1];
        internal string FlashName => Lz4 ? FileName[..^4] : FileName;
    }

    private const int Block = 512;
    private const uint Lz4FrameMagic = 0x184D2204;

    /// <summary>Checks the MD5 trailer of a .tar.md5 package and returns the length of the tar data.</summary>
    internal static long VerifyMd5(string path, CancellationToken token, IProgress<string> progress)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        long length = stream.Length;
        if (!path.EndsWith(".md5", StringComparison.OrdinalIgnoreCase))
        {
            if (length % Block != 0) throw new InvalidDataException(Path.GetFileName(path) + " is not a valid tar package.");
            progress.Report(Path.GetFileName(path) + ": no MD5 trailer (.tar), integrity not checked.");
            return length;
        }

        int tailLength = (int)Math.Min(length, 1024);
        var tail = new byte[tailLength];
        stream.Position = length - tailLength;
        stream.ReadExactly(tail);
        var text = Encoding.Latin1.GetString(tail);
        var match = Regex.Match(text, @"([0-9a-fA-F]{32})[ \t]+\*?[^\0\r\n]+\r?\n?$");
        if (!match.Success) throw new InvalidDataException(Path.GetFileName(path) + " has no MD5 trailer.");
        long tarLength = length - (tailLength - match.Index);
        if (tarLength <= 0 || tarLength % Block != 0)
            throw new InvalidDataException(Path.GetFileName(path) + " has an invalid MD5 trailer position.");

        progress.Report($"Checking MD5 of {Path.GetFileName(path)}…");
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var buffer = new byte[4 << 20];
        stream.Position = 0;
        long done = 0;
        int lastTenth = 0;
        while (done < tarLength)
        {
            token.ThrowIfCancellationRequested();
            int count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, tarLength - done));
            if (count == 0) throw new EndOfStreamException("Package ended during MD5 check.");
            md5.AppendData(buffer, 0, count);
            done += count;
            int tenth = (int)(done * 10 / tarLength);
            if (tenth > lastTenth && tenth < 10) { lastTenth = tenth; progress.Report($"  MD5 {tenth * 10}%"); }
        }
        string actual = Convert.ToHexString(md5.GetHashAndReset());
        if (!actual.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{Path.GetFileName(path)}: MD5 mismatch. The file is damaged or incomplete; download it again.");
        progress.Report($"  MD5 OK ({actual.ToLowerInvariant()})");
        return tarLength;
    }

    /// <summary>Lists regular files in the tar part of a package and works out how many bytes each one sends to the phone.</summary>
    internal static IReadOnlyList<Entry> ReadEntries(string slot, string path, long tarLength, CancellationToken token)
    {
        var entries = new List<Entry>();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var header = new byte[Block];
        long position = 0;
        string? longName = null;
        long? paxSize = null;
        while (position + Block <= tarLength)
        {
            token.ThrowIfCancellationRequested();
            stream.Position = position;
            stream.ReadExactly(header);
            if (header.All(b => b == 0)) break;
            if (!ChecksumValid(header)) throw new InvalidDataException($"{Path.GetFileName(path)}: damaged tar header at byte {position}.");

            char type = (char)header[156];
            string name = longName ?? HeaderName(header);
            long size = paxSize ?? ParseSize(header.AsSpan(124, 12));
            longName = null;
            paxSize = null;
            position += Block;
            long dataStart = position;
            if (size < 0 || dataStart + size > tarLength)
                throw new InvalidDataException($"{Path.GetFileName(path)}: tar entry '{name}' runs past the end of the package.");
            position += (size + Block - 1) / Block * Block;

            if (type is 'L' or 'x')
            {
                if (size > 64 * 1024) throw new InvalidDataException("Tar extended header is too large.");
                var data = new byte[size];
                stream.Position = dataStart;
                stream.ReadExactly(data);
                if (type == 'L') longName = Encoding.UTF8.GetString(data).TrimEnd('\0');
                else (longName, paxSize) = ParsePax(Encoding.UTF8.GetString(data));
                continue;
            }
            if (type is not ('0' or '\0' or '7')) continue;

            bool lz4 = name.EndsWith(".lz4", StringComparison.OrdinalIgnoreCase);
            long flashLength = lz4 ? Lz4ContentLength(stream, dataStart, size, token) : size;
            entries.Add(new Entry(slot, path, name, dataStart, size, lz4, flashLength));
        }
        if (entries.Count == 0) throw new InvalidDataException(Path.GetFileName(path) + " contains no files.");
        return entries;
    }

    /// <summary>Opens the bytes that are sent to the phone for an entry, decompressing LZ4 on the fly.</summary>
    internal static Stream OpenFlashStream(Entry entry)
    {
        var file = new FileStream(entry.Package, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        try
        {
            var slice = new SliceStream(file, entry.Offset, entry.StoredLength);
            return entry.Lz4 ? LZ4Stream.Decode(slice, leaveOpen: false) : slice;
        }
        catch { file.Dispose(); throw; }
    }

    private static long Lz4ContentLength(FileStream stream, long offset, long length, CancellationToken token)
    {
        var header = new byte[14];
        if (length < 7) throw new InvalidDataException("LZ4 entry is too small.");
        stream.Position = offset;
        stream.ReadExactly(header, 0, (int)Math.Min(header.Length, length));
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Lz4FrameMagic)
            throw new InvalidDataException("Unsupported LZ4 format (expected an LZ4 frame).");
        bool hasContentSize = (header[4] & 0x08) != 0;
        if (hasContentSize && length >= 14)
        {
            long size = (long)BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(6));
            if (size > 0) return size;
        }

        // No size in the frame header: decompress once to count the bytes.
        using var slice = new SliceStream(stream, offset, length, ownsBase: false);
        using var decoder = LZ4Stream.Decode(slice, leaveOpen: true);
        var buffer = new byte[1 << 20];
        long total = 0;
        int count;
        while ((count = decoder.Read(buffer, 0, buffer.Length)) > 0)
        {
            token.ThrowIfCancellationRequested();
            total += count;
        }
        return total;
    }

    private static bool ChecksumValid(byte[] header)
    {
        long stored = ParseOctal(header.AsSpan(148, 8));
        long sum = 0;
        for (int i = 0; i < Block; i++) sum += i is >= 148 and < 156 ? (byte)' ' : header[i];
        return stored == sum;
    }

    private static string HeaderName(byte[] header)
    {
        static string Field(ReadOnlySpan<byte> span)
        {
            int end = span.IndexOf((byte)0);
            return Encoding.UTF8.GetString(end < 0 ? span : span[..end]);
        }
        string name = Field(header.AsSpan(0, 100));
        bool ustar = header.AsSpan(257, 5).SequenceEqual("ustar"u8);
        string prefix = ustar ? Field(header.AsSpan(345, 155)) : "";
        return prefix.Length > 0 ? prefix + "/" + name : name;
    }

    private static long ParseSize(ReadOnlySpan<byte> field)
    {
        if ((field[0] & 0x80) == 0) return ParseOctal(field);
        long value = field[0] & 0x7F;
        for (int i = 1; i < field.Length; i++)
        {
            if (value > (long.MaxValue >> 8)) throw new InvalidDataException("Tar entry size is too large.");
            value = (value << 8) | field[i];
        }
        return value;
    }

    private static long ParseOctal(ReadOnlySpan<byte> field)
    {
        long value = 0;
        bool started = false;
        foreach (byte b in field)
        {
            if (b is (byte)' ' or 0) { if (started) break; continue; }
            if (b is < (byte)'0' or > (byte)'7') throw new InvalidDataException("Invalid number in tar header.");
            started = true;
            value = value * 8 + (b - '0');
        }
        return value;
    }

    private static (string? Path, long? Size) ParsePax(string text)
    {
        string? path = null;
        long? size = null;
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int space = line.IndexOf(' ');
            int equals = line.IndexOf('=');
            if (space < 0 || equals < space) continue;
            string key = line[(space + 1)..equals];
            string value = line[(equals + 1)..];
            if (key == "path") path = value;
            else if (key == "size" && long.TryParse(value, out var parsed)) size = parsed;
        }
        return (path, size);
    }

    private sealed class SliceStream(Stream baseStream, long start, long length, bool ownsBase = true) : Stream
    {
        private long position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long remaining = length - position;
            if (remaining <= 0) return 0;
            baseStream.Position = start + position;
            int read = baseStream.Read(buffer, offset, (int)Math.Min(count, remaining));
            if (read == 0) throw new EndOfStreamException("Firmware package ended unexpectedly.");
            position += read;
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && ownsBase) baseStream.Dispose();
            base.Dispose(disposing);
        }
    }
}
