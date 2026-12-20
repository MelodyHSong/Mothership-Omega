using System.Runtime.InteropServices;

namespace Mothership.Win32;

/// <summary>
/// Explicitly applies ICON_SMALL (16x16) and ICON_BIG (32x32) via Win32 WM_SETICON so
/// frameless ClearGlass windows (WindowStyle="None", AllowsTransparency="True") always display
/// the crisp Møthership Ω emblem in Taskbar, Alt+Tab, Task Manager, and Volume Mixer.
/// </summary>
public static class WindowIconWin32
{
    private const uint WmSetIcon = 0x0080;
    private const nint IconSmall = 0;
    private const nint IconBig = 1;

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    public static void ApplyWindowIcons(nint hwnd, nint smallHIcon, nint bigHIcon)
    {
        if (hwnd == 0) return;
        try
        {
            if (smallHIcon != 0)
                SendMessage(hwnd, WmSetIcon, IconSmall, smallHIcon);
            if (bigHIcon != 0)
                SendMessage(hwnd, WmSetIcon, IconBig, bigHIcon);
        }
        catch { }
    }
}
