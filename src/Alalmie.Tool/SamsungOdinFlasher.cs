using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Alalmie.Tool;

// Samsung Download Mode (ODIN/LOKE) flashing. Packet layout follows Heimdall's
// BeginSession, TotalBytes, ReceivePitFile, SendFile and EndSession sequences.
internal static class SamsungOdinFlasher
{
    internal sealed record PitTarget(string Partition, string FileName, uint BinaryType, uint DeviceType, uint Identifier);
    internal sealed record Plan(SamsungFirmwarePackage.Entry Entry, PitTarget Target);
    internal sealed record TransferOptions(int SmallPacket = 128 * 1024, int SmallSequence = 800,
        int LargePacket = 1024 * 1024, int LargeSequence = 30, int SequenceTimeoutSeconds = 120);

    private const uint SessionSetup = 0x64, PitFile = 0x65, FileTransfer = 0x66, EndSession = 0x67, FilePart = 0x00;
    private const int ControlSize = 1024, PitHeaderSize = 28, PitEntrySize = 132, PitPartSize = 500;
    private const uint BinaryModem = 1;

    /// <summary>Removes package entries Odin does not write: metadata and a bundled PIT (re-partition is not offered).</summary>
    internal static IReadOnlyList<SamsungFirmwarePackage.Entry> SelectFlashable(
        IEnumerable<SamsungFirmwarePackage.Entry> entries, IProgress<string> log)
    {
        var result = new List<SamsungFirmwarePackage.Entry>();
        foreach (var entry in entries)
        {
            if (entry.Name.StartsWith("meta-data/", StringComparison.OrdinalIgnoreCase))
                log.Report($"  {entry.Slot}: skip {entry.Name} (package metadata)");
            else if (entry.FileName.EndsWith(".pit", StringComparison.OrdinalIgnoreCase))
                log.Report($"  {entry.Slot}: skip {entry.FileName} (re-partition is not used)");
            else result.Add(entry);
        }
        return result;
    }

    internal static IReadOnlyList<PitTarget> ParsePit(ReadOnlySpan<byte> pit)
    {
        if (pit.Length < PitHeaderSize || BinaryPrimitives.ReadUInt32LittleEndian(pit) != 0x12349876)
            throw new InvalidDataException("Invalid Samsung PIT header.");
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(pit[4..]);
        if (count == 0 || count > (pit.Length - PitHeaderSize) / PitEntrySize)
            throw new InvalidDataException("Invalid or incomplete Samsung PIT entries.");
        var targets = new List<PitTarget>((int)count);
        for (int i = 0; i < count; i++)
        {
            var entry = pit.Slice(PitHeaderSize + i * PitEntrySize, PitEntrySize);
            targets.Add(new PitTarget(Text(entry.Slice(36, 32)), Text(entry.Slice(68, 32)),
                BinaryPrimitives.ReadUInt32LittleEndian(entry), BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]),
                BinaryPrimitives.ReadUInt32LittleEndian(entry[8..])));
        }
        return targets;
    }

    /// <summary>Matches each firmware file to the phone's PIT by flash file name, like Odin does.</summary>
    internal static IReadOnlyList<Plan> MapToPit(IReadOnlyList<SamsungFirmwarePackage.Entry> entries, IReadOnlyList<PitTarget> pit)
    {
        var plans = new List<Plan>();
        var missing = new List<string>();
        foreach (var entry in entries)
        {
            var matches = pit.Where(target => target.FileName.Length > 0
                && target.FileName.Equals(entry.FlashName, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 1) plans.Add(new Plan(entry, matches[0]));
            else if (matches.Length == 0) missing.Add($"{entry.Slot}/{entry.FlashName}");
            else throw new InvalidDataException($"PIT lists {entry.FlashName} more than once; flashing stopped.");
        }
        if (missing.Count > 0)
            throw new InvalidDataException("There is no PIT partition for: " + string.Join(", ", missing)
                + ". This firmware does not match the connected phone.");
        if (plans.Count == 0) throw new InvalidDataException("Nothing to flash.");
        return plans;
    }

    /// <summary>Runs one complete ODIN session: handshake, PIT read, file transfer and end of session.</summary>
    internal static void Flash(Func<byte[], int, int, int> read, Action<byte[], int, int> write,
        IReadOnlyList<SamsungFirmwarePackage.Entry> entries, Func<SamsungFirmwarePackage.Entry, Stream> open,
        bool reboot, CancellationToken token, IProgress<string> log, IProgress<double>? percent = null,
        TransferOptions? options = null)
    {
        options ??= new TransferOptions();
        if (entries.Count == 0) throw new InvalidDataException("Nothing to flash.");
        var link = new Link(read, write, token);

        link.Send("ODIN"u8.ToArray());
        byte[] reply;
        try { reply = link.Receive(4, "ODIN handshake", TimeSpan.FromSeconds(5)); }
        catch (TimeoutException)
        {
            throw new TimeoutException("Samsung did not answer the ODIN handshake. Restart the phone into Download Mode "
                + "(do not use Read partition map first) and press Flash again.");
        }
        if (!reply.AsSpan().SequenceEqual("LOKE"u8)) throw new InvalidDataException("Samsung did not reply with LOKE.");
        log.Report("ODIN / LOKE handshake confirmed.");

        link.Control(SessionSetup, 0);
        uint defaultPacket = link.Response(SessionSetup, "session open", TimeSpan.FromSeconds(30));
        int packetSize = options.SmallPacket, sequenceParts = options.SmallSequence;
        if (defaultPacket != 0)
        {
            packetSize = options.LargePacket;
            sequenceParts = options.LargeSequence;
            link.Control(SessionSetup, 5, packet => Put32(packet, 8, (uint)packetSize));
            if (link.Response(SessionSetup, "packet size", TimeSpan.FromSeconds(10)) != 0)
                throw new InvalidDataException("Samsung rejected the transfer packet size.");
        }
        log.Report($"Session open · {packetSize / 1024} KiB packets.");

        long total = entries.Sum(entry => entry.FlashLength);
        link.Control(SessionSetup, 2, packet => BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(8), (ulong)total));
        if (link.Response(SessionSetup, "total size", TimeSpan.FromSeconds(10)) != 0)
            throw new InvalidDataException("Samsung rejected the total firmware size.");

        var pit = ParsePit(ReceivePit(link));
        IReadOnlyList<Plan> plans;
        try { plans = MapToPit(entries, pit); }
        catch
        {
            CloseSession(link, reboot: false);
            throw;
        }
        log.Report($"PIT read · {plans.Count} file(s) mapped. Writing to the phone — do not disconnect the cable.");

        long sent = 0;
        foreach (var plan in plans)
        {
            log.Report($"{plan.Entry.Slot}: {plan.Entry.FlashName} → {plan.Target.Partition} ({Size(plan.Entry.FlashLength)})");
            using var source = open(plan.Entry);
            SendFile(link, plan, source, packetSize, sequenceParts, TimeSpan.FromSeconds(options.SequenceTimeoutSeconds),
                bytes => { sent += bytes; percent?.Report(total == 0 ? 100 : sent * 100.0 / total); }, log);
        }

        CloseSession(link, reboot);
        log.Report(reboot ? "All files written. Samsung accepted the reboot request." : "All files written.");
    }

    private static byte[] ReceivePit(Link link)
    {
        link.Control(PitFile, 1);
        uint length = link.Response(PitFile, "PIT size", TimeSpan.FromSeconds(10));
        if (length < PitHeaderSize || length > PitHeaderSize + 1024 * PitEntrySize + 4096)
            throw new InvalidDataException($"Unsupported PIT length: {length} bytes.");
        var data = new byte[(int)length];
        for (int offset = 0; offset < data.Length; offset += PitPartSize)
        {
            link.Control(PitFile, 2, packet => Put32(packet, 8, (uint)(offset / PitPartSize)));
            link.Receive(Math.Min(PitPartSize, data.Length - offset), "PIT transfer", TimeSpan.FromSeconds(10)).CopyTo(data, offset);
        }
        link.Control(PitFile, 3);
        if (link.Response(PitFile, "PIT completion", TimeSpan.FromSeconds(10)) != 0)
            throw new InvalidDataException("Samsung did not confirm PIT completion.");
        return data;
    }

    private static void SendFile(Link link, Plan plan, Stream source, int packetSize, int sequenceParts,
        TimeSpan sequenceTimeout, Action<long> advanced, IProgress<string> log)
    {
        long length = plan.Entry.FlashLength;
        if (length <= 0) throw new InvalidDataException($"{plan.Entry.FlashName} is empty.");
        link.Control(FileTransfer, 0);
        if (link.Response(FileTransfer, "file transfer start", TimeSpan.FromSeconds(10)) != 0)
            throw new InvalidDataException($"Samsung refused to start writing {plan.Target.Partition}.");

        bool modem = plan.Target.BinaryType == BinaryModem;
        var buffer = new byte[packetSize];
        long sequenceBytes = (long)packetSize * sequenceParts;
        long remaining = length;
        int lastReported = 0;
        while (remaining > 0)
        {
            long effective = Math.Min(remaining, sequenceBytes);
            int parts = (int)((effective + packetSize - 1) / packetSize);
            bool last = effective == remaining;
            link.Control(FileTransfer, 2, packet => Put32(packet, 8, (uint)(parts * packetSize)));
            if (link.Response(FileTransfer, "sequence start", TimeSpan.FromSeconds(10)) != 0)
                throw new InvalidDataException($"Samsung rejected a data block for {plan.Target.Partition}.");

            long left = effective;
            for (int part = 0; part < parts; part++)
            {
                int bytes = (int)Math.Min(packetSize, left);
                Fill(source, buffer, bytes, plan.Entry.FlashName);
                if (bytes < packetSize) Array.Clear(buffer, bytes, packetSize - bytes);
                link.Send(buffer);
                uint index = link.Response(FilePart, "data block", TimeSpan.FromSeconds(30));
                if (index != part) throw new InvalidDataException($"Samsung acknowledged block {index}, expected {part}.");
                left -= bytes;
                advanced(bytes);
            }

            link.Control(FileTransfer, 3, packet =>
            {
                Put32(packet, 8, modem ? 1u : 0u);
                Put32(packet, 12, (uint)effective);
                Put32(packet, 16, 0);
                Put32(packet, 20, plan.Target.DeviceType);
                if (modem) Put32(packet, 24, last ? 1u : 0u);
                else
                {
                    Put32(packet, 24, plan.Target.Identifier);
                    Put32(packet, 28, last ? 1u : 0u);
                }
            });
            if (link.Response(FileTransfer, "sequence write", sequenceTimeout) != 0)
                throw new InvalidDataException($"Samsung reported a write failure on {plan.Target.Partition}.");
            remaining -= effective;

            int done = (int)((length - remaining) * 100 / length);
            if (done / 25 > lastReported / 25 && done < 100) { lastReported = done; log.Report($"  {done}%"); }
        }
        if (source.Read(buffer, 0, 1) != 0)
            throw new InvalidDataException($"{plan.Entry.FlashName} is larger than its declared size.");
        log.Report("  100% · OK");
    }

    private static void CloseSession(Link link, bool reboot)
    {
        link.Control(EndSession, 0);
        if (link.Response(EndSession, "session close", TimeSpan.FromSeconds(10)) != 0)
            throw new InvalidDataException("Samsung did not confirm the session closed.");
        if (!reboot) return;
        link.Control(EndSession, 1);
        if (link.Response(EndSession, "reboot", TimeSpan.FromSeconds(10)) != 0)
            throw new InvalidDataException("Samsung rejected the reboot request.");
    }

    private static void Fill(Stream source, byte[] buffer, int count, string name)
    {
        int offset = 0;
        while (offset < count)
        {
            int read = source.Read(buffer, offset, count - offset);
            if (read == 0) throw new InvalidDataException($"{name} is smaller than its declared size.");
            offset += read;
        }
    }

    private static void Put32(byte[] packet, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(offset), value);

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? bytes : bytes[..end]).Trim();
    }

    private static string Size(long bytes) => bytes >= 1 << 20 ? $"{bytes / 1048576.0:0.0} MB" : $"{bytes / 1024.0:0.0} KB";

    private sealed class Link(Func<byte[], int, int, int> read, Action<byte[], int, int> write, CancellationToken token)
    {
        internal void Send(byte[] bytes)
        {
            token.ThrowIfCancellationRequested();
            write(bytes, 0, bytes.Length);
        }

        internal void Control(uint type, uint request, Action<byte[]>? fill = null)
        {
            var packet = new byte[ControlSize];
            Put32(packet, 0, type);
            Put32(packet, 4, request);
            fill?.Invoke(packet);
            Send(packet);
        }

        internal uint Response(uint type, string stage, TimeSpan timeout)
        {
            var packet = Receive(8, stage, timeout);
            if (BinaryPrimitives.ReadUInt32LittleEndian(packet) != type)
                throw new InvalidDataException($"Unexpected Samsung response during {stage}.");
            return BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4));
        }

        internal byte[] Receive(int count, string stage, TimeSpan timeout)
        {
            var buffer = new byte[count];
            var timer = Stopwatch.StartNew();
            int offset = 0;
            while (offset < count)
            {
                token.ThrowIfCancellationRequested();
                if (timer.Elapsed >= timeout)
                    throw new TimeoutException($"Samsung timed out during {stage} ({offset}/{count} bytes).");
                try { offset += read(buffer, offset, count - offset); }
                catch (TimeoutException) { }
            }
            return buffer;
        }
    }
}
