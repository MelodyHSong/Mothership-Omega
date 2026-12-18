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
/// immersive dark mode frame, and rounded window corners.
/// </summary>
public static class DwmBackdropService
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmcpRound = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref Margins margins);

    public static void ApplyBackdrop(nint hwnd, BackdropKind kind)
    {
        if (hwnd == 0) return;
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            int round = DwmcpRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref round, sizeof(int));

            int backdropVal = (int)kind;
            DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdropVal, sizeof(int));

            if (kind != BackdropKind.Solid)
            {
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
        }
        catch
        {
            // Graceful fallback on older Windows builds
        }
    }
}
