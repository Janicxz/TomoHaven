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

    internal sealed record Display(string? Id, string Label, Forms.Screen? Screen, bool Primary = false);

    internal static Display[] Displays() => Forms.Screen.AllScreens.Select(screen =>
    {
        var monitor = new DisplayDevice { Size = (uint)Marshal.SizeOf<DisplayDevice>() };
        string? path = EnumDisplayDevices(screen.DeviceName, 0, ref monitor, 1)
            ? monitor.Id : null; // EDD_GET_DEVICE_INTERFACE_NAME
        string id = string.IsNullOrWhiteSpace(path) ? "gdi:" + screen.DeviceName : "interface:" + path;
        string label = string.IsNullOrWhiteSpace(monitor.Description) ? screen.DeviceName
            : $"{monitor.Description} ({screen.DeviceName})";
        if (screen.Primary) label += " · primary";
        return new Display(id, label, screen, screen.Primary);
    }).ToArray();

    internal static Display? ResolveDisplay(Display[] screens, string? preferred, SidebarPosition? position = null)
    {
        Display? Find(string? id) => id is null ? null :
            screens.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        return Find(position?.DisplayId) ?? Find(preferred) ?? screens.FirstOrDefault(s => s.Primary) ?? screens.FirstOrDefault();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string adapter, uint number, ref DisplayDevice device, uint flags);

    internal static bool IsIdleFor(uint milliseconds)
    {
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref input) && unchecked((uint)Environment.TickCount - input.Tick) >= milliseconds;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Tick; }

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInput input);

    internal const int SidebarWidth = 380;
    internal const int SidebarHeight = 840;

    internal static Rectangle SidebarBounds(Rectangle work, uint dpi, SidebarPosition? position = null)
    {
        if (work.Width <= 0 || work.Height <= 0) return Rectangle.Empty;
        double scale = (dpi is >= 48 and <= 768 ? dpi : 96) / 96.0;
        int inset = Math.Min((int)Math.Round(14 * scale), Math.Min(work.Width - 1, work.Height - 1) / 2);
        int width = Math.Max(1, Math.Min((int)Math.Round(SidebarWidth * scale), Math.Min(work.Width - 2 * inset, work.Width * 3 / 5)));
        int height = Math.Max(1, Math.Min((int)Math.Round(SidebarHeight * scale), Math.Min(work.Height - 2 * inset, (int)(work.Height * 0.88))));
        if (position is { } saved && saved.IsValid())
            return new Rectangle(work.Left + (int)Math.Round((work.Width - width) * saved.X),
                work.Top + (int)Math.Round((work.Height - height) * saved.Y), width, height);
        return new Rectangle(work.Right - inset - width, work.Top + inset, width, height);
    }

    internal static SidebarPosition CaptureSidebarPosition(string displayId, Rectangle work, uint dpi, Point current)
    {
        var size = SidebarBounds(work, dpi).Size;
        static double Fraction(int offset, int range) => range > 0 ? Math.Clamp((double)offset / range, 0, 1) : 0;
        return new SidebarPosition(displayId, Fraction(current.X - work.Left, work.Width - size.Width),
            Fraction(current.Y - work.Top, work.Height - size.Height));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    internal static Rectangle? WindowBounds(nint window) =>
        GetWindowRect(window, out var r) && r.Right > r.Left && r.Bottom > r.Top
            ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : null;

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out NativeRect rectangle);

    internal static uint DisplayDpi(Rectangle work)
    {
        var monitor = MonitorFromPoint(new Point(work.Left + work.Width / 2, work.Top + work.Height / 2), 2);
        return monitor != 0 && GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi : 96;
    }

    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);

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
