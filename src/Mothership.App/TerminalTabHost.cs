using System.IO;
using System.Windows;
using System.Windows.Media;
using EasyWindowsTerminalControl;
using Microsoft.Terminal.Wpf;
using Mothership.Core;
using Mothership.PowerShell;

namespace Mothership.App;

public static class TerminalTabHost
{
    public static EasyTerminalControl CreateTerminalControl(
        TerminalProfileKind kind,
        string? workingDirectory,
        ThemeDefinition theme,
        string? initialCommand = null,
        AppearanceSettings? appearance = null)
    {
        var cwd = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            ? workingDirectory
            : MothershipPaths.Root;

        var cmdLine = PowerShellRouter.BuildTerminalCommandLine(kind, cwd, initialCommand);
        var fontName = !string.IsNullOrWhiteSpace(appearance?.TerminalFontFamily)
            ? appearance.TerminalFontFamily
            : (!string.IsNullOrWhiteSpace(theme.Typography.MonoFont) ? theme.Typography.MonoFont : "Cascadia Code");
        var fontSize = appearance is not null ? Math.Clamp(appearance.TerminalFontSize, 8, 22) : 11;

        var control = new EasyTerminalControl
        {
            StartupCommandLine = cmdLine,
            WorkingDirectory = cwd,
            FontFamilyWhenSettingTheme = new FontFamily(fontName),
            FontSizeWhenSettingTheme = fontSize,
            Theme = BuildTerminalTheme(theme),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };

        return control;
    }

    public static void ApplyTheme(EasyTerminalControl control, ThemeDefinition theme, AppearanceSettings? appearance = null)
    {
        try
        {
            var fontName = !string.IsNullOrWhiteSpace(appearance?.TerminalFontFamily)
                ? appearance.TerminalFontFamily
                : (!string.IsNullOrWhiteSpace(theme.Typography.MonoFont) ? theme.Typography.MonoFont : "Cascadia Code");
            var fontSize = appearance is not null ? Math.Clamp(appearance.TerminalFontSize, 8, 22) : 11;

            control.FontFamilyWhenSettingTheme = new FontFamily(fontName);
            control.FontSizeWhenSettingTheme = fontSize;
            control.Theme = BuildTerminalTheme(theme);
        }
        catch
        {
            // Ignore if underlying terminal control has already been disposed
        }
    }

    public static TerminalTheme BuildTerminalTheme(ThemeDefinition theme)
    {
        uint bg = HexToColorRef(theme.Surfaces.Canvas, "#0E1418");
        uint panel = HexToColorRef(theme.Surfaces.PanelElevated, "#1D2A33");
        uint fg = HexToColorRef(theme.Text.Primary, "#E2F1EF");
        uint muted = HexToColorRef(theme.Text.Muted, "#678280");
        uint sel = HexToColorRef(theme.Surfaces.Hover, "#233640");
        uint primary = HexToColorRef(theme.Accents.Primary, "#5ED6C6");
        uint secondary = HexToColorRef(theme.Accents.Secondary, "#A79BFF");
        uint warn = HexToColorRef(theme.Accents.WarmAlert, "#F2B866");
        uint red = HexToColorRef(theme.Accents.Destructive, "#F07F85");
        uint green = HexToColorRef(theme.Accents.Success, "#7FE09E");
        uint blue = HexToColorRef("#8AC8FF", "#8AC8FF");
        uint white = HexToColorRef("#F7FCFB", "#F7FCFB");

        return new TerminalTheme
        {
            DefaultBackground = bg,
            DefaultForeground = fg,
            DefaultSelectionBackground = sel,
            CursorStyle = CursorStyle.BlinkingBar,
            ColorTable =
            [
                panel,     // 0 Black
                red,       // 1 Red
                green,     // 2 Green
                warn,      // 3 Yellow
                blue,      // 4 Blue
                secondary, // 5 Magenta
                primary,   // 6 Cyan
                fg,        // 7 White
                muted,     // 8 Bright Black
                red,       // 9 Bright Red
                green,     // 10 Bright Green
                warn,      // 11 Bright Yellow
                blue,      // 12 Bright Blue
                secondary, // 13 Bright Magenta
                primary,   // 14 Bright Cyan
                white,     // 15 Bright White
            ],
        };
    }

    private static uint HexToColorRef(string? hex, string fallback)
    {
        var c = ThemeResourceManager.ParseColor(hex, fallback);
        // Win32 COLORREF is 0x00BBGGRR
        return ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;
    }
}
