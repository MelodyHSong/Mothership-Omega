using System.Runtime.InteropServices;
using System.Text;

namespace Mothership.Win32;

/// <summary>
/// Lightweight Win32 fullscreen detector so ambient animations automatically
/// pause to 0% GPU/CPU whenever a fullscreen game or video is running on Monitor #1.
/// </summary>
public static class FullscreenDetector
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out Rect rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;

    public static bool IsFullscreenAppOnPrimaryMonitor(nint ignoreSelfHwnd = 0)
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == 0 || fg == ignoreSelfHwnd) return false;

            var cls = new StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            var clsName = cls.ToString();
            if (clsName is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return false;

            if (!GetWindowRect(fg, out var r)) return false;

            int screenW = GetSystemMetrics(SmCxScreen);
            int screenH = GetSystemMetrics(SmCyScreen);
            if (screenW <= 0 || screenH <= 0) return false;

            // Covers full primary monitor (allowing ±2px tolerance)
            return r.Left <= 2 && r.Top <= 2 && r.Right >= screenW - 2 && r.Bottom >= screenH - 2;
        }
        catch
        {
            return false;
        }
    }
}
