using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;

namespace Alalmie.Tool;

internal static class SamsungDownloadReader
{
    private const int PitHeaderSize = 28;
    private const int PitEntrySize = 132;
    private const int PitPartSize = 500;
    private const int MaxEntries = 1024;
    private const uint Session = 0x64, Pit = 0x65, EndSession = 0x67;

    internal sealed record Partition(string Name, uint Id, uint StartOrBlockSize, uint Blocks);
    internal sealed record Result(string Port, IReadOnlyList<Partition> Partitions, string ChipsetHint, byte[] RawPit);

    internal static Result Read(CancellationToken token, IProgress<string> progress)
    {
        using var serial = OpenDownloadPort(token, progress);
        var data = RunOdinSession(serial.Read, (buffer) => serial.Write(buffer, 0, buffer.Length), token, progress, exit: false);
        var partitions = Parse(data);
        return new Result(serial.PortName, partitions, InferChipset(partitions), data);
    }

    internal static string ReadDeviceInfo(CancellationToken token, IProgress<string> progress)
    {
        using var serial = OpenDownloadPort(token, progress);
        token.ThrowIfCancellationRequested();
        var command = "DVIF"u8.ToArray();
        serial.Write(command, 0, command.Length);
        var response = new byte[8192];
        int length = 0;
        var deadline = Stopwatch.StartNew();
        var idle = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(6) && length < response.Length)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                int count = serial.Read(response, length, response.Length - length);
                length += count;
                if (count > 0) idle.Restart();
            }
            catch (TimeoutException) when (length > 0 && idle.Elapsed >= TimeSpan.FromMilliseconds(750)) { break; }
            catch (TimeoutException) { }
        }
        token.ThrowIfCancellationRequested();
        if (length == 0) throw new TimeoutException("No device information reply. Re-enter Download Mode and retry.");
        if (length == response.Length) throw new InvalidDataException("Samsung device information reply exceeds the limit.");
        return FormatDeviceInfo(serial.PortName, System.Text.Encoding.ASCII.GetString(response, 0, length));
    }

    internal static string FormatDeviceInfo(string port, string response)
    {
        // DVIF returns one or more semicolon-separated @# records.
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in response.Replace("@#", ";").Split(';'))
        {
            int equals = field.IndexOf('=');
            if (equals <= 0) continue;
            string value = field[(equals + 1)..].Trim('\0', '\r', '\n', ' ');
            if (value.Length is > 0 and <= 128 && value.All(c => c is >= ' ' and <= '~'))
                fields.TryAdd(field[..equals].Trim('\0', '\r', '\n', ' '), value);
        }

        string? Value(string field) => fields.GetValueOrDefault(field);
        string? model = Value("MODEL");
        if (model is null) throw new InvalidDataException("Samsung did not report a model in the Download Mode reply.");
        string? ap = Value("VER");
        string? csc = Value("SALES");
        var bit = System.Text.RegularExpressions.Regex.Match(ap ?? "", @"[US]([0-9A-Z])[0-9A-Z]{4}$");
        var report = new System.Text.StringBuilder().AppendLine($"Samsung Download Mode | {port}");
        void Show(string name, string? value) => report.AppendLine($"{name,-15}: {value ?? "Unavailable"}");
        Show("Model", model);
        Show("CSC", csc);
        Show("AP version", ap);
        Show("Bit", bit.Success ? bit.Groups[1].Value : null);
        Show("FWVER", Value("FWVER"));
        Show("Unique number", Value("UN"));
        Show("Storage", Value("CAPA"));
        Show("Vendor", Value("VENDOR"));
        Show("Disk", Value("PRODUCT"));
        Show("DID", Value("DID"));
        Show("TMU_TEMP", Value("TMU_TEMP"));
        if (csc is not null)
            Show("Firmware", "https://samfw.com/firmware/" + Uri.EscapeDataString(model) + "/" + Uri.EscapeDataString(csc));
        return report.ToString();
    }

    private static SerialPort OpenDownloadPort(CancellationToken token, IProgress<string> progress)
    {
        var wait = Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromSeconds(10))
        {
            token.ThrowIfCancellationRequested();
            var ports = NativeComInventory.Scan().Where(item => item.Ready
                && item.HardwareIds.Contains("VID_04E8&PID_685D", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (ports.Length > 1)
                throw new IOException("Multiple Samsung Download Mode ports found. Connect one phone at a time.");
            if (ports.Length == 1)
            {
                var port = ports[0].Port;
                progress.Report("Opening Samsung Download Mode on " + port);
                var serial = new SerialPort(port, 115200, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 250, WriteTimeout = 1000, Handshake = Handshake.None
                };
                try { serial.Open(); return serial; }
                catch { serial.Dispose(); throw; }
            }
            token.WaitHandle.WaitOne(200);
        }
        token.ThrowIfCancellationRequested();
        throw new TimeoutException("No ready Samsung Download Mode COM port found within 10 seconds.");
    }

    internal static string FlashFirmware(IReadOnlyList<SamsungFirmwarePackage.Entry> entries, CancellationToken token,
        IProgress<string> progress, IProgress<double> percent)
    {
        using var serial = OpenDownloadPort(token, progress);
        serial.WriteTimeout = 30000;
        SamsungOdinFlasher.Flash(serial.Read, serial.Write, entries, SamsungFirmwarePackage.OpenFlashStream,
            reboot: true, token, progress, percent);
        return serial.PortName;
    }

    internal static string ExitDownloadMode(CancellationToken token, IProgress<string> progress)
    {
        using var serial = OpenDownloadPort(token, progress);
        RunOdinSession(serial.Read, buffer => serial.Write(buffer, 0, buffer.Length), token, progress, exit: true);
        return serial.PortName;
    }

    // Stock session framing follows Heimdall's BeginSession, ReceivePitFile and EndSession.
    internal static byte[] RunOdinSession(Func<byte[], int, int, int> read, Action<byte[]> write,
        CancellationToken token, IProgress<string> progress, bool exit)
    {
        void Send(byte[] bytes)
        {
            token.ThrowIfCancellationRequested();
            write(bytes);
        }

        byte[] Receive(int count, string stage)
        {
            var buffer = new byte[count];
            var timer = Stopwatch.StartNew();
            int offset = 0;
            while (offset < count)
            {
                token.ThrowIfCancellationRequested();
                if (timer.Elapsed >= TimeSpan.FromSeconds(5))
                    throw new TimeoutException($"Samsung timed out during {stage} ({offset}/{count} bytes).");
                try { offset += read(buffer, offset, count - offset); }
                catch (TimeoutException) { }
            }
            return buffer;
        }

        void Command(uint type, uint request, uint argument = 0)
        {
            var packet = new byte[1024];
            BinaryPrimitives.WriteUInt32LittleEndian(packet, type);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), request);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(8), argument);
            Send(packet);
        }

        uint Response(uint type, string stage)
        {
            var packet = Receive(8, stage);
            if (UInt32(packet) != type)
                throw new InvalidDataException($"Unexpected Samsung response during {stage}.");
            return UInt32(packet.AsSpan(4));
        }

        Send("ODIN"u8.ToArray());
        if (!Receive(4, "ODIN handshake").AsSpan().SequenceEqual("LOKE"u8))
            throw new InvalidDataException("Samsung did not reply with LOKE.");
        progress.Report("ODIN / LOKE handshake confirmed.");

        Command(Session, 0);
        _ = Response(Session, "session open");
        if (exit)
        {
            Command(EndSession, 0);
            if (Response(EndSession, "session close") != 0)
                throw new InvalidDataException("Samsung rejected session closure.");
            Command(EndSession, 1);
            if (Response(EndSession, "reboot confirmation") != 0)
                throw new InvalidDataException("Samsung rejected the reboot request.");
            return [];
        }
        Command(Pit, 1);
        uint length = Response(Pit, "PIT size");
        if (length < PitHeaderSize || length > PitHeaderSize + MaxEntries * PitEntrySize + 4096)
            throw new InvalidDataException($"Unsupported PIT length: {length} bytes.");
        var data = new byte[(int)length];
        for (int offset = 0; offset < data.Length; offset += PitPartSize)
        {
            Command(Pit, 2, (uint)(offset / PitPartSize));
            var part = Receive(Math.Min(PitPartSize, data.Length - offset), "PIT transfer");
            part.CopyTo(data, offset);
        }
        Command(Pit, 3);
        if (Response(Pit, "PIT completion") != 0)
            throw new InvalidDataException("Samsung did not confirm PIT completion.");
        Command(EndSession, 0);
        if (Response(EndSession, "session close") != 0)
            throw new InvalidDataException("Samsung did not confirm the read-only session closed.");

        return data;
    }

    internal static IReadOnlyList<Partition> Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < PitHeaderSize || UInt32(data) != 0x12349876)
            throw new InvalidDataException("Invalid Samsung PIT header.");
        uint count = UInt32(data[4..]);
        if (count == 0 || count > MaxEntries || count > (data.Length - PitHeaderSize) / PitEntrySize)
            throw new InvalidDataException("Invalid or incomplete Samsung PIT entries.");
        var partitions = new List<Partition>((int)count);
        for (int index = 0; index < count; index++)
        {
            var entry = data.Slice(PitHeaderSize + index * PitEntrySize, PitEntrySize);
            var bytes = entry.Slice(36, 32);
            int terminator = bytes.IndexOf((byte)0);
            if (terminator >= 0) bytes = bytes[..terminator];
            string name = new(bytes.ToArray().Select(value => value is >= 32 and <= 126 ? (char)value : '?').ToArray());
            partitions.Add(new Partition(name.Length == 0 ? "(unnamed)" : name,
                UInt32(entry[8..]), UInt32(entry[20..]), UInt32(entry[24..])));
        }
        return partitions;
    }

    private static uint UInt32(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static string InferChipset(IReadOnlyList<Partition> partitions)
    {
        var names = partitions.Select(partition => partition.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var possible = new List<string>(3);
        if (names.Contains("PRELOADER")) possible.Add("MediaTek");
        if (names.Contains("SBOOT")) possible.Add("Exynos");
        if ((names.Contains("XBL") || names.Contains("XBL_A")) &&
            (names.Contains("ABL") || names.Contains("ABL_A"))) possible.Add("Qualcomm");
        return possible.Count == 1 ? possible[0] + " (partition-name hint only)" : "Unknown";
    }
}
