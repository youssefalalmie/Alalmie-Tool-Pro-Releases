using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Alalmie.Tool;

// Local, read-only DA container inspection. No DA execution, device access, or authentication.
internal static class LocalDaInspector
{
    internal sealed record Region(uint FileOffset, uint Length, uint LoadAddress, uint PayloadLength, uint SignatureLength);
    internal sealed record Entry(ushort HardwareCode, ushort HardwareSubcode, ushort HardwareVersion, ushort SoftwareVersion,
        ushort PageSize, IReadOnlyList<Region> Regions);
    internal sealed record Package(string Version, IReadOnlyList<Entry> Entries);

    private const long MaxFileBytes = 128L * 1024 * 1024;
    private const int HeaderLength = 0x6C;
    private const int EntriesStart = 0x6C;
    private const int XflashEntrySize = 0xDC;
    private const int LegacyEntrySize = 0xD8;
    private const int RegionStart = 0x14;
    private const int RegionSize = 20;

    internal static Package Parse(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length < HeaderLength || file.Length > MaxFileBytes)
            throw new InvalidDataException("DA file must be at least 108 bytes and no larger than 128 MiB.");

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var header = new byte[HeaderLength];
        stream.ReadExactly(header);
        if (AsciiField(header, 0, 32) != "MTK_DOWNLOAD_AGENT")
            throw new InvalidDataException("Unrecognized MediaTek DA signature.");
        if (U32(header, 0x60) != 4 || U32(header, 0x64) != 0x22668899)
            throw new InvalidDataException("Unsupported DA container version or magic.");

        uint count = U32(header, 0x68);
        if (count == 0 || count > 512)
            throw new InvalidDataException("Invalid DA chipset entry count.");

        int stride = DetectEntrySize(stream, count);
        long tableEnd = EntriesStart + (long)count * stride;
        if (tableEnd > file.Length)
            throw new InvalidDataException("Truncated DA chipset table.");

        var entries = new List<Entry>((int)count);
        var record = new byte[stride];
        for (int i = 0; i < count; i++)
        {
            stream.Position = EntriesStart + (long)i * stride;
            stream.ReadExactly(record);
            if (U16(record, 0) != 0xDADA)
                throw new InvalidDataException("Invalid DA entry marker at index " + i + ".");
            ushort code = U16(record, 2);
            ushort subcode = U16(record, 4);
            ushort hardwareVersion = U16(record, 6);
            ushort softwareVersion = U16(record, 8);
            ushort pageSize = U16(record, 12);
            int regionCount = U16(record, 18);
            if (code == 0 || regionCount <= 0 || regionCount > (stride - RegionStart) / RegionSize)
                throw new InvalidDataException("Invalid DA entry data at index " + i + ".");

            var regions = new List<Region>(regionCount);
            for (int r = 0; r < regionCount; r++)
            {
                int p = RegionStart + r * RegionSize;
                uint offset = U32(record, p);
                uint length = U32(record, p + 4);
                uint address = U32(record, p + 8);
                uint payloadLength = U32(record, p + 12);
                uint signatureLength = U32(record, p + 16);
                if (length == 0 || offset < tableEnd || (ulong)offset + length > (ulong)file.Length ||
                    payloadLength > length || signatureLength > length)
                    throw new InvalidDataException("DA region out of file bounds at entry " + i + ", region " + r + ".");
                regions.Add(new Region(offset, length, address, payloadLength, signatureLength));
            }
            entries.Add(new Entry(code, subcode, hardwareVersion, softwareVersion, pageSize, regions.AsReadOnly()));
        }

        return new Package(AsciiField(header, 0x20, 0x60), entries.AsReadOnly());
    }

    private static int DetectEntrySize(FileStream stream, uint count)
    {
        if (count == 1)
        {
            // A single entry has no following marker. Use the modern layout for modern DA names.
            stream.Position = 0x20;
            var name = new byte[0x40];
            stream.ReadExactly(name);
            return Encoding.ASCII.GetString(name).Contains("MTK_AllInOne_DA_v3", StringComparison.Ordinal) ||
                   Encoding.ASCII.GetString(name).Contains("MTK_DA_v6", StringComparison.Ordinal)
                ? XflashEntrySize : LegacyEntrySize;
        }

        bool HasMarker(int size)
        {
            long pos = EntriesStart + size;
            if (pos + 2 > stream.Length) return false;
            stream.Position = pos;
            Span<byte> bytes = stackalloc byte[2];
            stream.ReadExactly(bytes);
            return BinaryPrimitives.ReadUInt16LittleEndian(bytes) == 0xDADA;
        }

        bool modern = HasMarker(XflashEntrySize);
        bool legacy = HasMarker(LegacyEntrySize);
        if (modern == legacy)
            throw new InvalidDataException("Cannot determine DA entry layout unambiguously.");
        return modern ? XflashEntrySize : LegacyEntrySize;
    }

    internal static string Inspect(string path, string? chipsetProfile = null)
    {
        var package = Parse(path);
        var file = new FileInfo(path);
        using var sha = SHA256.Create();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        string digest = Convert.ToHexString(sha.ComputeHash(stream));
        var codes = package.Entries.Select(e => e.HardwareCode).Distinct().ToHashSet();
        var result = new StringBuilder();
        result.AppendLine("File: " + file.Name);
        result.AppendLine("Size: " + file.Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
        result.AppendLine("SHA-256: " + digest);
        result.AppendLine("Container: MTK_DOWNLOAD_AGENT (entry table and file regions validated)");
        result.AppendLine("Version: " + package.Version);
        result.AppendLine("DA entries: " + package.Entries.Count);
        result.AppendLine("Chipset entries: " + string.Join(", ", codes.OrderBy(x => x).Select(x => "MT" + x.ToString("X4"))));

        if (!string.IsNullOrWhiteSpace(chipsetProfile))
        {
            var requested = Regex.Matches(chipsetProfile, @"MT([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)
                .Select(m => ushort.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).Distinct().ToArray();
            if (requested.Length > 0)
            {
                var matches = package.Entries.Where(e => requested.Contains(e.HardwareCode)).ToArray();
                result.AppendLine(matches.Length == 0
                    ? "WARNING: No exact chipset-label entry found for profile " + chipsetProfile + "."
                    : "Matching chipset-label entries: " + string.Join(", ", matches.Select(e =>
                        "MT" + e.HardwareCode.ToString("X4") + " (" + e.Regions.Count + " regions)")));
            }
        }

        result.AppendLine();
        result.AppendLine("Local container metadata only. Entry matching is NOT proof of device compatibility, valid signatures, or authorization.");
        result.AppendLine("No DA upload, memory read, or device write was performed.");
        return result.ToString();
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset, 2));
    private static uint U32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, 4));

    private static string AsciiField(byte[] bytes, int offset, int end)
    {
        int stop = offset;
        while (stop < end && bytes[stop] >= 32 && bytes[stop] <= 126) stop++;
        return Encoding.ASCII.GetString(bytes, offset, stop - offset);
    }
}
