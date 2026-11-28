using System.Buffers.Binary;
using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text;
using Alalmie.Tool;
using K4os.Compression.LZ4.Streams;

// Offline checks of the Samsung ODIN flash path against a simulated Download Mode phone.
internal static class SamsungFlashSmoke
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAILED: " + name);
        Console.WriteLine("PASS: " + name);
    }

    private static byte[] Data(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        for (int i = 0; i < length; i += 7) bytes[i] = 0; // keep it partly compressible
        return bytes;
    }

    private static byte[] Lz4(byte[] data, bool contentSize)
    {
        using var output = new MemoryStream();
        using (var encoder = LZ4Stream.Encode(output, leaveOpen: true))
            encoder.Write(data);
        var frame = output.ToArray();
        if (!contentSize) return frame;
        // Samsung packages carry the decompressed size in the frame header (lz4 --content-size).
        var descriptor = new byte[10];
        descriptor[0] = (byte)(frame[4] | 0x08);
        descriptor[1] = frame[5];
        BinaryPrimitives.WriteUInt64LittleEndian(descriptor.AsSpan(2), (ulong)data.Length);
        byte checksum = (byte)(K4os.Hash.xxHash.XXH32.DigestOf(descriptor) >> 8);
        return [.. frame[..4], .. descriptor, checksum, .. frame[7..]];
    }

    private static string Package(string directory, string name, params (string Name, byte[] Data)[] files)
    {
        string path = Path.Combine(directory, name);
        using (var stream = File.Create(path))
        {
            using (var writer = new TarWriter(stream, TarEntryFormat.Gnu, leaveOpen: true))
                foreach (var (entryName, data) in files)
                    writer.WriteEntry(new GnuTarEntry(TarEntryType.RegularFile, entryName) { DataStream = new MemoryStream(data) });
            stream.Position = 0;
            string md5 = Convert.ToHexString(MD5.HashData(stream)).ToLowerInvariant();
            stream.Position = stream.Length;
            stream.Write(Encoding.ASCII.GetBytes($"{md5}  {name[..^4]}\n"));
        }
        return path;
    }

    private static byte[] Pit(params (uint Binary, uint Device, uint Id, string Partition, string File)[] entries)
    {
        var pit = new byte[28 + entries.Length * 132];
        BinaryPrimitives.WriteUInt32LittleEndian(pit, 0x12349876);
        BinaryPrimitives.WriteUInt32LittleEndian(pit.AsSpan(4), (uint)entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            int p = 28 + i * 132;
            BinaryPrimitives.WriteUInt32LittleEndian(pit.AsSpan(p), entries[i].Binary);
            BinaryPrimitives.WriteUInt32LittleEndian(pit.AsSpan(p + 4), entries[i].Device);
            BinaryPrimitives.WriteUInt32LittleEndian(pit.AsSpan(p + 8), entries[i].Id);
            Encoding.ASCII.GetBytes(entries[i].Partition).CopyTo(pit, p + 36);
            Encoding.ASCII.GetBytes(entries[i].File).CopyTo(pit, p + 68);
        }
        return pit;
    }

    internal static void Run()
    {
        string directory = Path.Combine(Path.GetTempPath(), "samsung-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var boot = Data(300_000, 1);
            var sboot = Data(5_000, 2);
            var modem = Data(70_000, 3);
            string bl = Package(directory, "BL_A515FXXU5FWA1_test.tar.md5", ("sboot.bin", sboot));
            string ap = Package(directory, "AP_A515FXXU5FWA1_test.tar.md5",
                ("boot.img.lz4", Lz4(boot, contentSize: true)), ("meta-data/fota.zip", Data(100, 4)), ("A515F.pit", Data(64, 5)));
            string cp = Package(directory, "CP_A515FXXU5FWA1_test.tar.md5", ("modem.bin.lz4", Lz4(modem, contentSize: false)));
            var files = new Dictionary<string, string> { ["BL"] = bl, ["AP"] = ap, ["CP"] = cp };
            var quiet = new Progress<string>(_ => { });

            var entries = SamsungFirmwareEngine.Prepare(files, CancellationToken.None, quiet);
            Check(entries.Select(e => e.FlashName).SequenceEqual(["sboot.bin", "boot.img", "modem.bin"]),
                "Packages read in BL, AP, CP order; metadata and bundled PIT skipped");
            Check(entries[1].FlashLength == boot.Length, "LZ4 size from frame header");
            Check(entries[2].FlashLength == modem.Length, "LZ4 size counted when the header has none");

            var pit = Pit((0, 2, 1, "BOOTLOADER", "sboot.bin"), (0, 2, 5, "BOOT", "boot.img"),
                (1, 2, 7, "RADIO", "modem.bin"), (0, 2, 9, "USERDATA", "userdata.img"));
            var phone = new FakePhone(pit, largePackets: false);
            var options = new SamsungOdinFlasher.TransferOptions(SmallPacket: 4096, SmallSequence: 4, LargePacket: 8192, LargeSequence: 3);
            double lastPercent = 0;
            SamsungOdinFlasher.Flash(phone.Read, phone.Write, entries, SamsungFirmwarePackage.OpenFlashStream, reboot: true,
                CancellationToken.None, quiet, new SyncProgress(p => lastPercent = p), options);
            Check(phone.Written["phone:1"].SequenceEqual(sboot), "Raw file written byte-for-byte");
            Check(phone.Written["phone:5"].SequenceEqual(boot), "LZ4 file decompressed and written byte-for-byte");
            Check(phone.Written["modem:2"].SequenceEqual(modem), "Modem file sent to the modem destination");
            Check(phone.TotalBytes == (ulong)(boot.Length + sboot.Length + modem.Length), "Total size announced");
            Check(phone.Ends.Count(e => e.Id == 5) == (boot.Length + 16383) / 16384 && phone.Ends.Last(e => e.Id == 5).Eof == 1
                && phone.Ends.Where(e => e.Id == 5).SkipLast(1).All(e => e.Eof == 0), "Multi-sequence transfer marks only the last block");
            Check(phone.Closed && phone.Rebooted && Math.Abs(lastPercent - 100) < 0.001, "Session closed, reboot sent, progress 100%");

            var large = new FakePhone(pit, largePackets: true);
            SamsungOdinFlasher.Flash(large.Read, large.Write, entries, SamsungFirmwarePackage.OpenFlashStream, reboot: false,
                CancellationToken.None, quiet, null, options);
            Check(large.PacketSize == 8192 && large.Written["phone:5"].SequenceEqual(boot) && large.Closed && !large.Rebooted,
                "Larger packet size negotiated when the phone supports it");

            var wrong = new FakePhone(Pit((0, 2, 1, "BOOTLOADER", "sboot.bin")), largePackets: false);
            try
            {
                SamsungOdinFlasher.Flash(wrong.Read, wrong.Write, entries, SamsungFirmwarePackage.OpenFlashStream, true,
                    CancellationToken.None, quiet, null, options);
                throw new Exception("FAILED: firmware that does not match the PIT was flashed");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("no PIT partition"))
            {
                Check(wrong.FileTransfers == 0 && wrong.Closed && !wrong.Rebooted, "Mismatched firmware refused before any write");
            }

            var damaged = File.ReadAllBytes(ap);
            damaged[600] ^= 0xFF;
            string damagedPath = Path.Combine(directory, "AP_damaged.tar.md5");
            File.WriteAllBytes(damagedPath, damaged);
            try
            {
                SamsungFirmwarePackage.VerifyMd5(damagedPath, CancellationToken.None, quiet);
                throw new Exception("FAILED: damaged package accepted");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("MD5 mismatch")) { Check(true, "Damaged package rejected by MD5"); }

            const string info = "Samsung Download Mode | COM5\nModel          : SM-A515F\nBit            : 5\n";
            SamsungFirmwareEngine.ValidateSelection(files, info);
            Check(true, "Matching model and bootloader bit accepted");
            string older = Package(directory, "AP_A515FXXU4EWA1_test.tar.md5", ("boot.img", boot));
            try
            {
                SamsungFirmwareEngine.ValidateSelection(new Dictionary<string, string> { ["AP"] = older }, info);
                throw new Exception("FAILED: older bootloader bit accepted");
            }
            catch (InvalidDataException) { Check(true, "Older bootloader bit refused"); }

            Console.WriteLine("Samsung ODIN flash smoke tests passed.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private sealed class FakePhone(byte[] pit, bool largePackets)
    {
        private readonly Queue<byte> output = new();
        private bool handshaken;
        private int pendingParts, partIndex;
        private MemoryStream sequence = new();
        internal int PacketSize { get; private set; } = 4096;
        internal Dictionary<string, MemoryStream> WrittenStreams { get; } = [];
        internal Dictionary<string, byte[]> Written => WrittenStreams.ToDictionary(x => x.Key, x => x.Value.ToArray());
        internal List<(uint Destination, uint Length, uint Device, uint Id, uint Eof)> Ends { get; } = [];
        internal ulong TotalBytes { get; private set; }
        internal int FileTransfers { get; private set; }
        internal bool Closed { get; private set; }
        internal bool Rebooted { get; private set; }

        internal int Read(byte[] buffer, int offset, int count)
        {
            if (output.Count == 0) throw new TimeoutException();
            int n = 0;
            while (n < count && output.Count > 0) buffer[offset + n++] = output.Dequeue();
            return n;
        }

        private void Reply(uint type, uint value)
        {
            var packet = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(packet, type);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), value);
            foreach (var b in packet) output.Enqueue(b);
        }

        private static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);

        internal void Write(byte[] buffer, int offset, int count)
        {
            var data = buffer.AsSpan(offset, count);
            if (!handshaken)
            {
                if (!data.SequenceEqual("ODIN"u8)) throw new Exception("Fake phone: expected ODIN");
                handshaken = true;
                foreach (var b in "LOKE"u8.ToArray()) output.Enqueue(b);
                return;
            }
            if (pendingParts > 0)
            {
                if (count != PacketSize) throw new Exception($"Fake phone: data part {count} bytes, expected {PacketSize}");
                sequence.Write(data);
                pendingParts--;
                Reply(0, (uint)partIndex++);
                return;
            }
            if (count != 1024) throw new Exception("Fake phone: control packet must be 1024 bytes");
            uint type = U32(data, 0), request = U32(data, 4);
            switch (type, request)
            {
                case (0x64, 0): Reply(0x64, largePackets ? 1u : 0u); break;
                case (0x64, 5): PacketSize = (int)U32(data, 8); Reply(0x64, 0); break;
                case (0x64, 2): TotalBytes = BinaryPrimitives.ReadUInt64LittleEndian(data[8..]); Reply(0x64, 0); break;
                case (0x65, 1): Reply(0x65, (uint)pit.Length); break;
                case (0x65, 2):
                    int start = (int)U32(data, 8) * 500;
                    foreach (var b in pit.AsSpan(start, Math.Min(500, pit.Length - start)).ToArray()) output.Enqueue(b);
                    break;
                case (0x65, 3): Reply(0x65, 0); break;
                case (0x66, 0): FileTransfers++; Reply(0x66, 0); break;
                case (0x66, 2):
                    uint bytes = U32(data, 8);
                    if (bytes % PacketSize != 0) throw new Exception("Fake phone: sequence is not whole packets");
                    pendingParts = (int)(bytes / PacketSize);
                    partIndex = 0;
                    sequence = new MemoryStream();
                    Reply(0x66, 0);
                    break;
                case (0x66, 3):
                    uint destination = U32(data, 8), length = U32(data, 12), device = U32(data, 20);
                    uint id = destination == 0 ? U32(data, 24) : 0, eof = destination == 0 ? U32(data, 28) : U32(data, 24);
                    string key = destination == 0 ? "phone:" + id : "modem:" + device;
                    if (!WrittenStreams.TryGetValue(key, out var target)) WrittenStreams[key] = target = new MemoryStream();
                    target.Write(sequence.GetBuffer(), 0, (int)length);
                    Ends.Add((destination, length, device, id, eof));
                    Reply(0x66, 0);
                    break;
                case (0x67, 0): Closed = true; Reply(0x67, 0); break;
                case (0x67, 1): Rebooted = true; Reply(0x67, 0); break;
                default: throw new Exception($"Fake phone: unexpected packet {type:X}/{request}");
            }
        }
    }
}
