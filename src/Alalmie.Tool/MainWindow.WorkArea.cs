using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Alalmie.Tool;

public partial class MainWindow
{
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(RespectMonitorWorkArea);
    }

    private static IntPtr RespectMonitorWorkArea(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        const uint MONITOR_DEFAULTTONEAREST = 2;
        if (msg != WM_GETMINMAXINFO || lParam == IntPtr.Zero) return IntPtr.Zero;

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero) return IntPtr.Zero;
        var bounds = new WorkAreaMonitorInfo { Size = Marshal.SizeOf<WorkAreaMonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref bounds)) return IntPtr.Zero;

        var info = Marshal.PtrToStructure<WorkAreaMinMaxInfo>(lParam);
        info.MaxPosition = new WorkAreaPoint { X = bounds.Work.Left - bounds.Monitor.Left, Y = bounds.Work.Top - bounds.Monitor.Top };
        info.MaxSize = new WorkAreaPoint { X = bounds.Work.Right - bounds.Work.Left, Y = bounds.Work.Bottom - bounds.Work.Top };
        Marshal.StructureToPtr(info, lParam, false);
        handled = true;
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WorkAreaPoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WorkAreaRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WorkAreaMinMaxInfo
    {
        public WorkAreaPoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WorkAreaMonitorInfo
    {
        public int Size;
        public WorkAreaRect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref WorkAreaMonitorInfo info);
}
