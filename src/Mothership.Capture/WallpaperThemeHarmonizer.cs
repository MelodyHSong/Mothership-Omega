using System.IO;
using Mothership.Core;

namespace Mothership.Capture;

/// <summary>
/// Samples the active Windows desktop wallpaper and derives a softly harmonized
/// ClearGlass ThemeDefinition (preserving dark-glass readability while adapting
/// accent glow and border tint to the user's wallpaper).
/// </summary>
public static class WallpaperThemeHarmonizer
{
    public static ThemeDefinition? BuildHarmonizedTheme(ThemeDefinition baseTheme, string? overrideWallpaperPath = null)
    {
        try
        {
            var wp = !string.IsNullOrWhiteSpace(overrideWallpaperPath) && File.Exists(overrideWallpaperPath)
                ? overrideWallpaperPath
                : ScreenCaptureHelper.GetActiveWallpaperPath();

            if (string.IsNullOrWhiteSpace(wp) || !File.Exists(wp))
                return null;

            var bmp = ScreenCaptureHelper.LoadImageFile(wp);
            if (bmp is null) return null;

            var palette = PaletteAnalyzer.ExtractPalette(bmp, count: 6);
            if (palette.Count == 0) return null;

            var adapted = PaletteAnalyzer.BuildClearGlassThemeFromPalette($"{baseTheme.Name} (Wallpaper)", palette);
            adapted.Id = baseTheme.Id; // Keep base ID so toggling off restores cleanly
            adapted.Typography = new ThemeTypography
            {
                UiFont = baseTheme.Typography.UiFont,
                MonoFont = baseTheme.Typography.MonoFont,
            };
            adapted.Geometry = new ThemeGeometry
            {
                CornerRadiusPanel = baseTheme.Geometry.CornerRadiusPanel,
                CornerRadiusControl = baseTheme.Geometry.CornerRadiusControl,
                BorderThickness = baseTheme.Geometry.BorderThickness,
                GlowOpacity = baseTheme.Geometry.GlowOpacity,
            };
            return adapted;
        }
        catch
        {
            return null;
        }
    }
}
