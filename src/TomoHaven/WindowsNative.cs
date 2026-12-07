using System;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Linq;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal static class WindowsNative
{
    internal const int HotkeyMessage = 0x0312;
    internal const int DisplayChange = 0x007e;
    internal const uint HotkeyModifiers = 0x0002 | 0x0004 | 0x4000; // Ctrl+Shift, no repeats
    internal const uint ToggleKey = 0x7b; // F12

    internal static Forms.Screen? ResolveDisplay(Forms.Screen[] screens, string? preferred) =>
        screens.FirstOrDefault(s => s.DeviceName == preferred)
        ?? screens.FirstOrDefault(s => s.Primary) ?? screens.FirstOrDefault();

    internal static bool Place(nint window, Rectangle area) =>
        SetWindowPos(window, 0, area.X, area.Y, area.Width, area.Height, 0x0004 | 0x0010); // no z-order / activation

    internal static double? CpuPercent((ulong Idle, ulong Total)? before, (ulong Idle, ulong Total)? now)
    {
        if (before is not { } a || now is not { } b || b.Total <= a.Total || b.Idle < a.Idle)
            return null;
        ulong total = b.Total - a.Total, idle = b.Idle - a.Idle;
        return idle <= total ? 100.0 * (total - idle) / total : null;
    }

    internal static (ulong Idle, ulong Total)? Cpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        return (ToTicks(idle), ToTicks(kernel) + ToTicks(user)); // kernel already includes idle
    }

    internal static uint? Memory()
    {
        var info = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref info) && info.Load <= 100 ? info.Load : null;
    }

    private static ulong ToTicks(FILETIME time) => ((ulong)time.High << 32) | time.Low;

    [StructLayout(LayoutKind.Sequential)] private struct FILETIME { public uint Low, High; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile,
            TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
    }

    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus info);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(nint window, int id);
}
