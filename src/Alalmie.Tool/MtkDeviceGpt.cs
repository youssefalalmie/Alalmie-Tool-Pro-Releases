using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Alalmie.Tool;

// Parses an ON-DEVICE GPT header/entry array captured by an authorized service engine.
// The file is a prefix of the device, not a whole-disk image; capacity is therefore not inferred.
internal static class MtkDeviceGpt
{
    internal sealed record Partition(string Name, ulong StartBytes, ulong LengthBytes)
    {
        internal string SizeLabel => LengthBytes >= 1073741824
            ? (LengthBytes / 1073741824d).ToString("0.##", CultureInfo.InvariantCulture) + " GiB"
            : (LengthBytes / 1048576d).ToString("0.##", CultureInfo.InvariantCulture) + " MiB";
        public override string ToString() => Name + " (" + SizeLabel + ")";
    }

    internal sealed record Map(int SectorSize, string Sha256, IReadOnlyList<Partition> Partitions)
    {
        internal string Summary => "Device GPT: " + Partitions.Count + " partitions; sector " + SectorSize +
            " bytes; primary header CRC OK; partition-array CRC OK.";
    }

    internal static Map Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < 1024 || info.Length > 8L * 1024 * 1024)
            throw new InvalidDataException("Device GPT capture is absent or outside the 1 KiB–8 MiB supported range.");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var sha = SHA256.Create();
        string digest = Convert.ToHexString(sha.ComputeHash(file));
        foreach (int sector in new[] { 512, 4096 })
        {
            if (file.Length < (long)sector * 2) continue;
            file.Position = sector;
            var header = new byte[sector];
            file.ReadExactly(header);
            if (!header.AsSpan(0, 8).SequenceEqual("EFI PART"u8)) continue;
            return Parse(file, header, sector, digest);
        }
        throw new InvalidDataException("The captured device data has no supported primary GPT header.");
    }

    private static Map Parse(FileStream file, byte[] header, int sector, string digest)
    {
        uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(o, 4));
        ulong U64(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(o, 8));
        uint size = U32(header, 12), storedHeaderCrc = U32(header, 16);
        if (size < 92 || size > sector || U32(header, 8) != 0x00010000 || U64(header, 24) != 1)
            throw new InvalidDataException("Invalid GPT header revision, size or current LBA.");
        var check = header.AsSpan(0, (int)size).ToArray();
        check.AsSpan(16, 4).Clear();
        if (Crc32(check) != storedHeaderCrc)
            throw new InvalidDataException("Device GPT header CRC mismatch.");

        ulong first = U64(header, 40), last = U64(header, 48), tableLba = U64(header, 72), backupLba = U64(header, 32);
        uint count = U32(header, 80), entrySize = U32(header, 84);
        if (first < 3 || first > last || backupLba <= last || tableLba < 2 || tableLba >= first)
            throw new InvalidDataException("Invalid GPT usable region or table location.");
        if (count < 1 || count > 4096 || entrySize < 128 || entrySize > 1024 || entrySize % 128 != 0)
            throw new InvalidDataException("Unsupported GPT entry count or size.");

        int bytes = checked((int)(count * entrySize));
        ulong tableSectors = ((ulong)bytes + (ulong)sector - 1) / (ulong)sector;
        if (tableSectors > first - tableLba)
            throw new InvalidDataException("Partition-entry array overlaps the usable disk region.");
        ulong tableOffset = checked(tableLba * (ulong)sector);
        if (tableOffset > (ulong)file.Length || (ulong)bytes > (ulong)file.Length - tableOffset)
            throw new InvalidDataException("Incomplete GPT entry array in device capture.");

        file.Position = checked((long)tableOffset);
        var entries = new byte[bytes];
        file.ReadExactly(entries);
        if (Crc32(entries) != U32(header, 88))
            throw new InvalidDataException("Device GPT partition-array CRC mismatch.");

        var partitions = new List<Partition>();
        var extents = new List<(ulong Start, ulong End)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            var entry = entries.AsSpan(i * (int)entrySize, (int)entrySize);
            if (entry.Slice(0, 16).IndexOfAnyExcept((byte)0) < 0) continue;
            ulong start = U64(entry, 32), end = U64(entry, 40);
            if (start < first || end < start || end > last)
                throw new InvalidDataException("Partition " + i + " exceeds the device GPT usable bounds.");
            string name = Encoding.Unicode.GetString(entry.Slice(56, 72)).TrimEnd('\0');
            // Only ASCII partition identifiers may be passed back to the external read-only CLI.
            if (!Regex.IsMatch(name, @"\A[A-Za-z0-9_.-]{1,64}\z") || name is "." or "..")
                throw new InvalidDataException("Unsupported or unsafe GPT partition name at index " + i + ".");
            if (!names.Add(name)) throw new InvalidDataException("Duplicate GPT partition name: " + name);
            extents.Add((start, end));
            ulong startBytes = checked(start * (ulong)sector);
            ulong lengthBytes = checked((end - start + 1) * (ulong)sector);
            partitions.Add(new Partition(name, startBytes, lengthBytes));
        }
        var ordered = extents.OrderBy(x => x.Start).ToArray();
        for (int i = 1; i < ordered.Length; i++)
            if (ordered[i].Start <= ordered[i - 1].End)
                throw new InvalidDataException("Overlapping GPT partitions.");
        if (partitions.Count == 0)
            throw new InvalidDataException("Device GPT has no usable partitions.");
        return new Map(sector, digest, partitions.AsReadOnly());
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0u);
        }
        return ~crc;
    }
}
