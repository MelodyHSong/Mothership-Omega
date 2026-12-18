using System.Runtime.InteropServices;

namespace Mothership.Win32;

public enum BackdropKind
{
    ClearGlass = 0, // Crisp UNBLURRED per-pixel WPF transparency (matches Windows Terminal useAcrylic:false)
    Solid = 1,
    Mica = 2,
    Acrylic = 3,
    MicaAlt = 4,
}

/// <summary>
/// Windows 11 backdrop controller for transparent WPF windows:
/// - ClearGlass: disables blur so WPF's per-pixel alpha (85%) shows razor-sharp wallpaper behind every pane
/// - Acrylic / Mica / MicaAlt: enables DWM frosted blur behind the transparent WPF surface via SetWindowCompositionAttribute
/// - Solid: disables blur and renders fully opaque theme brushes
/// </summary>
public static class DwmBackdropService
{
    private const int WcaAccentPolicy = 19;
    private const int AccentDisabled = 0;
    private const int AccentEnableBlurBehind = 3;
    private const int AccentEnableAcrylicBlurBehind = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public nint Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttributeData data);

    public static void ApplyBackdrop(nint hwnd, BackdropKind kind, int? borderColorRef = null)
    {
        if (hwnd == 0) return;
        try
        {
            var policy = kind switch
            {
                BackdropKind.Acrylic => new AccentPolicy
                {
                    AccentState = AccentEnableAcrylicBlurBehind,
                    AccentFlags = 2,
                    // Subtle dark frosted tint (AABBGGRR) beneath WPF's own translucent brushes
                    GradientColor = 0x18100C18u,
                },
                BackdropKind.Mica or BackdropKind.MicaAlt => new AccentPolicy
                {
                    AccentState = AccentEnableBlurBehind,
                    AccentFlags = 2,
                    GradientColor = 0x00000000u,
                },
                _ => new AccentPolicy
                {
                    // ClearGlass & Solid: zero blur! ClearGlass relies on WPF AllowsTransparency="True"
                    // for razor-sharp unblurred 85% transparency (exact Windows Terminal useAcrylic:false look).
                    AccentState = AccentDisabled,
                    AccentFlags = 0,
                    GradientColor = 0,
                },
            };

            int size = Marshal.SizeOf<AccentPolicy>();
            nint ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, ptr, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = WcaAccentPolicy,
                    Data = ptr,
                    SizeOfData = size,
                };
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch
        {
            // Graceful fallback on older Windows builds
        }
    }
}
