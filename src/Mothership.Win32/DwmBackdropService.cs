using System.Runtime.InteropServices;

namespace Mothership.Win32;

public enum BackdropKind
{
    Solid = 1,
    Mica = 2,
    Acrylic = 3,
    MicaAlt = 4,
}

/// <summary>
/// Windows 11 DWM translucent frosted glass (Acrylic / Mica / Mica Alt),
/// immersive dark mode frame, rounded corners, and suppression of the
/// Windows 11 accent-colored title bar bleed-through (ColorPrevalence).
/// </summary>
public static class DwmBackdropService
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaSystemBackdropType = 38;

    private const int DwmcpRound = 2;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);

    public static void ApplyBackdrop(nint hwnd, BackdropKind kind, int? borderColorRef = null)
    {
        if (hwnd == 0) return;
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            int round = DwmcpRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));

            // Suppress Windows 11 accent-color titlebar bleed-through when
            // "Show accent color on title bars and window borders" is enabled.
            int capNone = DwmwaColorNone;
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref capNone, sizeof(int));

            int bdrColor = borderColorRef ?? DwmwaColorNone;
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref bdrColor, sizeof(int));

            int backdropVal = (int)kind;
            DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdropVal, sizeof(int));

            var margins = kind != BackdropKind.Solid
                ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 }
                : new Margins { Left = 0, Right = 0, Top = 0, Bottom = 0 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);
        }
        catch
        {
            // Graceful fallback on older Windows builds
        }
    }
}
