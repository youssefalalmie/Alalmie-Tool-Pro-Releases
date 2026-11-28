using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

internal static class OwnedAdb
{
    // IPv4 TCP owner table: check the connected server socket before sending any ADB command.
    [DllImport("iphlpapi.dll")]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size,
        [MarshalAs(UnmanagedType.Bool)] bool order, int family, int tableClass, uint reserved);

    internal static void Stop(string directory, Action<string> log)
    {
        var adb = Path.Combine(directory, "platform-tools", "adb.exe");
        using var socket = new TcpClient(AddressFamily.InterNetwork);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { socket.ConnectAsync(IPAddress.Loopback, 5037, timeout.Token).AsTask().GetAwaiter().GetResult(); }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused) { return; }

        var port = ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        var pid = ServerPid(port);
        if (pid == 0) throw new IOException("Could not identify the ADB server.");
        using var server = Process.GetProcessById(pid);
        if (!string.Equals(server.MainModule?.FileName, adb, StringComparison.OrdinalIgnoreCase))
        {
            log($"ADB server PID {pid} belongs to another installation; leaving it running.");
            return;
        }

        log($"Requesting graceful shutdown of bundled ADB (PID {pid}).");
        using var stream = socket.GetStream();
        stream.WriteAsync(Encoding.ASCII.GetBytes("0009host:kill"), timeout.Token).AsTask().GetAwaiter().GetResult();
        if (!server.WaitForExit(10000))
            throw new IOException("The bundled ADB server did not close. Close any tools using it and retry.");
    }

    private static int ServerPid(int clientPort)
    {
        const int insufficientBuffer = 122;
        const int ownerPidAll = 5;
        int size = 0;
        if (GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, ownerPidAll, 0) != insufficientBuffer)
            throw new IOException("Could not size the TCP owner table.");

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var table = Marshal.AllocHGlobal(size);
            try
            {
                var result = GetExtendedTcpTable(table, ref size, false, 2, ownerPidAll, 0);
                if (result == insufficientBuffer) continue;
                if (result != 0) throw new IOException($"Could not read TCP ownership ({result}).");
                const int rowSize = 24;
                const int loopback = 0x0100007F;
                var count = Marshal.ReadInt32(table);
                for (var index = 0; index < count; index++)
                {
                    var row = IntPtr.Add(table, 4 + index * rowSize);
                    if (Marshal.ReadInt32(row, 0) == 5 &&
                        Marshal.ReadInt32(row, 4) == loopback && ReadPort(row, 8) == 5037 &&
                        Marshal.ReadInt32(row, 12) == loopback && ReadPort(row, 16) == clientPort)
                        return Marshal.ReadInt32(row, 20);
                }
                return 0;
            }
            finally { Marshal.FreeHGlobal(table); }
        }
        throw new IOException("The TCP owner table kept changing.");
    }

    private static int ReadPort(IntPtr row, int offset) =>
        (ushort)IPAddress.NetworkToHostOrder(Marshal.ReadInt16(row, offset));
}
