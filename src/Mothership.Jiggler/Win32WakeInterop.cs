using System.Runtime.InteropServices;

namespace Mothership.Jiggler;

/// <summary>
/// Native Win32 kernel wake-lock, idle input detection, and hardware mouse pulse interop.
/// Zero external dependencies and requires no elevated administrator privileges.
/// </summary>
internal static class Win32WakeInterop
{
    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;
    private const uint MouseEventFMove = 0x0001;

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint cbSize;
        public uint dwTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint esFlags);

    [DllImport("kernel32.dll")]
    private static extern uint GetTickCount();

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo plii);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, nuint dwExtraInfo);

    public static void SetWakeLock(bool enable)
    {
        try
        {
            uint flags = enable
                ? (EsContinuous | EsSystemRequired | EsDisplayRequired)
                : EsContinuous;
            SetThreadExecutionState(flags);
        }
        catch { }
    }

    public static double GetIdleSeconds()
    {
        try
        {
            var lii = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (GetLastInputInfo(ref lii))
            {
                uint now = GetTickCount();
                uint elapsedMs = unchecked(now - lii.dwTime);
                return Math.Max(0.0, elapsedMs / 1000.0);
            }
        }
        catch { }
        return 9999.0;
    }

    public static (int X, int Y) GetCursorPosition()
    {
        return GetCursorPos(out var pt) ? (pt.X, pt.Y) : (0, 0);
    }

    public static void SetCursorPosition(int x, int y)
    {
        try { SetCursorPos(x, y); } catch { }
    }

    public static void RelativeMouseMove(int dx, int dy)
    {
        try { mouse_event(MouseEventFMove, dx, dy, 0, 0); } catch { }
    }
}
