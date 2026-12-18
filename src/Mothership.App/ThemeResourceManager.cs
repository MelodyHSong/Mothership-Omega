using System.Windows;
using System.Windows.Media;
using Mothership.Core;

namespace Mothership.App;

public static class ThemeResourceManager
{
    public static void Apply(ThemeDefinition theme, AppearanceSettings? appearance = null)
    {
        var res = Application.Current?.Resources;
        if (res is null)
            return;

        bool isSolid = appearance is null || appearance.Backdrop.Equals("Solid", StringComparison.OrdinalIgnoreCase);
        bool isClear = appearance is not null && appearance.Backdrop.Equals("ClearGlass", StringComparison.OrdinalIgnoreCase);
        double glassOp = appearance is not null ? Math.Clamp(appearance.GlassOpacity, 0.35, 1.0) : 1.0;

        // Avoid double-darkening stacked borders:
        // In ClearGlass mode (like Windows Terminal 85% unblurred), keep outer canvas light so
        // nested panels + viewports settle cleanly around the target GlassOpacity (e.g. ~85%).
        byte canvasAlpha;
        byte panelAlpha;
        byte elevatedAlpha;
        byte viewportAlpha;

        if (isSolid)
        {
            canvasAlpha = 255;
            panelAlpha = 255;
            elevatedAlpha = 255;
            viewportAlpha = 255;
        }
        else if (isClear)
        {
            // Stacked effective opacity over 2 layers (TopBar/Sidebar) ≈ 73% and over 3 layers (Explorer/Terminal) ≈ 83-85%
            // at the default 85% GlassOpacity — matching the crisp unblurred Windows Terminal 85% look!
            double rootA = Math.Clamp(glassOp * 0.50, 0.20, 0.85);
            double panelA = Math.Clamp(glassOp * 0.62, 0.24, 0.88);
            double elevA = Math.Clamp(glassOp * 0.84, 0.44, 0.96);
            double vpA = Math.Clamp(glassOp * 0.45, 0.16, 0.85);

            canvasAlpha = (byte)Math.Round(rootA * 255);
            panelAlpha = (byte)Math.Round(panelA * 255);
            elevatedAlpha = (byte)Math.Round(elevA * 255);
            viewportAlpha = (byte)Math.Round(vpA * 255);
        }
        else
        {
            canvasAlpha = (byte)Math.Round(Math.Clamp(glassOp * 0.72, 0.25, 0.96) * 255);
            panelAlpha = (byte)Math.Round(Math.Clamp(glassOp * 0.84, 0.38, 0.98) * 255);
            elevatedAlpha = (byte)Math.Round(Math.Clamp(glassOp * 0.92, 0.48, 0.99) * 255);
            viewportAlpha = (byte)Math.Round(Math.Clamp(glassOp * 0.76, 0.30, 0.95) * 255);
        }

        res["BrushCanvas"] = MakeBrush(theme.Surfaces.Canvas, "#0E1418", canvasAlpha);
        res["BrushCanvasOpaque"] = MakeBrush(theme.Surfaces.Canvas, "#0E1418", 255);
        res["BrushViewport"] = MakeBrush(theme.Surfaces.Canvas, "#0E1418", viewportAlpha);
        res["BrushPanel"] = MakeBrush(theme.Surfaces.Panel, "#151F26", panelAlpha);
        res["BrushPanelElevated"] = MakeBrush(theme.Surfaces.PanelElevated, "#1D2A33", elevatedAlpha);
        res["BrushBorderSubtle"] = MakeBrush(theme.Surfaces.BorderSubtle, "#2E4A52", 185);
        res["BrushHover"] = MakeBrush(theme.Surfaces.Hover, "#233640", 220);

        res["BrushTextPrimary"] = MakeBrush(theme.Text.Primary, "#E2F1EF");
        res["BrushTextSecondary"] = MakeBrush(theme.Text.Secondary, "#9CB8B5");
        res["BrushTextMuted"] = MakeBrush(theme.Text.Muted, "#678280");

        res["BrushAccentPrimary"] = MakeBrush(theme.Accents.Primary, "#5ED6C6");
        res["BrushAccentSecondary"] = MakeBrush(theme.Accents.Secondary, "#A79BFF");
        res["BrushWarmAlert"] = MakeBrush(theme.Accents.WarmAlert, "#F2B866");
        res["BrushDestructive"] = MakeBrush(theme.Accents.Destructive, "#F07F85");
        res["BrushSuccess"] = MakeBrush(theme.Accents.Success, "#7FE09E");

        res["ColorCanvas"] = ParseColor(theme.Surfaces.Canvas, "#0E1418");
        res["ColorTextPrimary"] = ParseColor(theme.Text.Primary, "#E2F1EF");
        res["ColorAccentPrimary"] = ParseColor(theme.Accents.Primary, "#5ED6C6");

        res["FontUi"] = new FontFamily(string.IsNullOrWhiteSpace(theme.Typography.UiFont) ? "Segoe UI Variable" : theme.Typography.UiFont);
        res["FontMono"] = new FontFamily(string.IsNullOrWhiteSpace(theme.Typography.MonoFont) ? "Cascadia Code" : theme.Typography.MonoFont);

        res["RadiusPanel"] = new CornerRadius(theme.Geometry.CornerRadiusPanel);
        res["RadiusControl"] = new CornerRadius(theme.Geometry.CornerRadiusControl);
    }

    public static Color ParseColor(string? hex, string fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
                return (Color)ColorConverter.ConvertFromString(hex.Trim());
        }
        catch { }

        return (Color)ColorConverter.ConvertFromString(fallback);
    }

    private static SolidColorBrush MakeBrush(string? hex, string fallback, byte? overrideAlpha = null)
    {
        var c = ParseColor(hex, fallback);
        if (overrideAlpha.HasValue)
            c = Color.FromArgb(overrideAlpha.Value, c.R, c.G, c.B);
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }
}
