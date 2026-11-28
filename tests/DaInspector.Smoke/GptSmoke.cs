using System.Buffers.Binary;
using System.Text;
using Alalmie.Tool;

internal static class GptSmoke
{
    private const int Sector = 512;
    private static void U32(byte[] data, int offset, uint n) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), n);
    private static void U64(byte[] data, int offset, ulong n) =>
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(offset, 8), n);

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = crc >> 1 ^ ((crc & 1) == 1 ? 0xEDB88320u : 0u);
        }
        return ~crc;
    }

    private static byte[] Valid()
    {
        const int count = 128, entrySize = 128;
        var data = new byte[Sector * 34];
        int header = Sector, entries = Sector * 2;
        Encoding.ASCII.GetBytes("EFI PART").CopyTo(data, header);
        U32(data, header + 8, 0x00010000);
        U32(data, header + 12, 92);
        U64(data, header + 24, 1);
        U64(data, header + 32, 2047);
        U64(data, header + 40, 34);
        U64(data, header + 48, 1999);
        U64(data, header + 72, 2);
        U32(data, header + 80, count);
        U32(data, header + 84, entrySize);
        Add(data, entries, 0, "boot", 40, 55);
        Add(data, entries, 1, "recovery", 56, 95);
        Recalculate(data);
        return data;
    }

    private static void Add(byte[] data, int start, int index, string name, ulong lba, ulong last)
    {
        int offset = start + index * 128;
        data[offset] = 0xAB; // Nonzero type GUID marks entry used.
        U64(data, offset + 32, lba);
        U64(data, offset + 40, last);
        Encoding.Unicode.GetBytes(name).CopyTo(data, offset + 56);
    }

    private static void Recalculate(byte[] data)
    {
        U32(data, Sector + 88, Crc32(data.AsSpan(Sector * 2, 128 * 128)));
        U32(data, Sector + 16, 0);
        U32(data, Sector + 16, Crc32(data.AsSpan(Sector, 92)));
    }

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("GPT TEST FAILED: " + name);
        Console.WriteLine("PASS: " + name);
    }

    public static void Run()
    {
        string path = Path.Combine(Path.GetTempPath(), "mtk-device-gpt-" + Guid.NewGuid().ToString("N") + ".bin");
        try
        {
            var good = Valid();
            File.WriteAllBytes(path, good);
            var map = MtkDeviceGpt.Read(path);
            Check(map.SectorSize == Sector, "GPT sector size");
            Check(map.Partitions.Count == 2 && map.Partitions[0].Name == "boot" &&
                  map.Partitions[1].Name == "recovery", "Read real GPT partition names");
            Check(map.Partitions[0].StartBytes == 40 * 512 &&
                  map.Partitions[0].LengthBytes == 16 * 512, "LBA to byte conversions");
            Check(map.Sha256.Length == 64, "GPT SHA256");

            void Reject(byte[] invalid, string name)
            {
                File.WriteAllBytes(path, invalid);
                try { MtkDeviceGpt.Read(path); }
                catch (InvalidDataException) { Console.WriteLine("PASS: " + name); return; }
                throw new Exception("FAILED: accepted invalid GPT " + name);
            }

            var corrupt = Valid();
            corrupt[Sector + 16] ^= 0x01;
            Reject(corrupt, "Header CRC mismatch");

            corrupt = Valid();
            corrupt[Sector * 2 + 56] ^= 0x01;
            Reject(corrupt, "Partition table CRC mismatch");

            corrupt = Valid();
            U64(corrupt, Sector * 2 + 128 + 32, 50);
            Recalculate(corrupt);
            Reject(corrupt, "Overlapping partitions");

            corrupt = Valid();
            Array.Clear(corrupt, Sector * 2 + 56, 72);
            Encoding.Unicode.GetBytes("../boot").CopyTo(corrupt, Sector * 2 + 56);
            Recalculate(corrupt);
            Reject(corrupt, "Unsafe partition name");

            corrupt = Valid();
            U64(corrupt, Sector * 2 + 128 + 40, 5000);
            Recalculate(corrupt);
            Reject(corrupt, "Out-of-bounds partition");
            Console.WriteLine("GPT synthetic read-only validation tests passed.");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
