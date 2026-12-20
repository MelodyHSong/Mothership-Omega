using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class AppearanceSettings
{
    [JsonPropertyName("backdrop")] public string Backdrop { get; set; } = "ClearGlass";
    [JsonPropertyName("glassOpacity")] public double GlassOpacity { get; set; } = 0.85;
    [JsonPropertyName("windowOpacity")] public double WindowOpacity { get; set; } = 1.00;
    [JsonPropertyName("terminalEngine")] public string TerminalEngine { get; set; } = "CozyGlass"; // CozyGlass | NativeConPty
    [JsonPropertyName("ambientStarfield")] public bool AmbientStarfield { get; set; } = true;
    [JsonPropertyName("showMediaPill")] public bool ShowMediaPill { get; set; } = true;

    [JsonPropertyName("watermarkEnabled")] public bool WatermarkEnabled { get; set; } = true;
    [JsonPropertyName("watermarkImagePath")] public string WatermarkImagePath { get; set; } = "";
    [JsonPropertyName("watermarkOpacity")] public double WatermarkOpacity { get; set; } = 0.10;
    [JsonPropertyName("watermarkSize")] public double WatermarkSize { get; set; } = 240;
    [JsonPropertyName("watermarkAlignment")] public string WatermarkAlignment { get; set; } = "BottomRight";
    [JsonPropertyName("watermarkOnExplorer")] public bool WatermarkOnExplorer { get; set; } = true;
    [JsonPropertyName("watermarkOnTerminal")] public bool WatermarkOnTerminal { get; set; } = true;

    [JsonPropertyName("terminalRetroCrt")] public bool TerminalRetroCrt { get; set; } = true;
    [JsonPropertyName("terminalScanlineOpacity")] public double TerminalScanlineOpacity { get; set; } = 0.22;
    [JsonPropertyName("terminalPhosphorGlow")] public double TerminalPhosphorGlow { get; set; } = 0.28;
    [JsonPropertyName("terminalFontFamily")] public string TerminalFontFamily { get; set; } = "Cascadia Code";
    [JsonPropertyName("terminalFontSize")] public int TerminalFontSize { get; set; } = 11;

    // Startup Landing Pad & Status Bar Clock
    [JsonPropertyName("startupFolderMode")] public string StartupFolderMode { get; set; } = "Desktop"; // Desktop | Home | MothershipRoot | LastSession | Custom
    [JsonPropertyName("startupCustomFolder")] public string StartupCustomFolder { get; set; } = "";
    [JsonPropertyName("statusClock24h")] public bool StatusClock24h { get; set; } = false;

    // v1.3 Cozy Desktop Polish: Wallpaper-Adaptive ClearGlass & System-Wide Snap Zones
    [JsonPropertyName("wallpaperAdaptiveTint")] public bool WallpaperAdaptiveTint { get; set; } = false;
    [JsonPropertyName("snapZonesEnabled")] public bool SnapZonesEnabled { get; set; } = false;
    [JsonPropertyName("snapZonesLayout")] public string SnapZonesLayout { get; set; } = "priority"; // halves | thirds | priority | command | focus | quadrants
    [JsonPropertyName("snapZonesGap")] public int SnapZonesGap { get; set; } = 8;

    public string ResolveStartupFolder(string? lastSessionFolder = null)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var fallback = Directory.Exists(desktop) ? desktop : (Directory.Exists(home) ? home : MothershipPaths.Root);

        return (StartupFolderMode ?? "Desktop").Trim() switch
        {
            "Home" => Directory.Exists(home) ? home : fallback,
            "MothershipRoot" => Directory.Exists(MothershipPaths.Root) ? MothershipPaths.Root : fallback,
            "LastSession" => (!string.IsNullOrWhiteSpace(lastSessionFolder) && Directory.Exists(lastSessionFolder))
                ? lastSessionFolder
                : fallback,
            "Custom" => (!string.IsNullOrWhiteSpace(StartupCustomFolder) && Directory.Exists(StartupCustomFolder))
                ? StartupCustomFolder
                : fallback,
            _ => fallback,
        };
    }

    public string ResolveWatermarkPath()
    {
        if (!string.IsNullOrWhiteSpace(WatermarkImagePath) && File.Exists(WatermarkImagePath))
            return WatermarkImagePath;
        return Path.Combine(MothershipPaths.AssetsDir, "app_icon.png");
    }
}

public sealed class SidebarShortcut
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("icon")] public string Icon { get; set; } = "☆";
    [JsonPropertyName("label")] public string Label { get; set; } = "Quick Action";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "ps7"; // folder | ps7 | ps51 | python | exe | url
    [JsonPropertyName("target")] public string Target { get; set; } = "";
    [JsonPropertyName("args")] public string Args { get; set; } = "";
}

public sealed class SidebarConfig
{
    [JsonPropertyName("showShellConsoles")] public bool ShowShellConsoles { get; set; } = true;
    [JsonPropertyName("showDockedWorkspaces")] public bool ShowDockedWorkspaces { get; set; } = true;
    [JsonPropertyName("showCustomShortcuts")] public bool ShowCustomShortcuts { get; set; } = true;
    [JsonPropertyName("showWidgetControls")] public bool ShowWidgetControls { get; set; } = true;
    [JsonPropertyName("showPsRouter")] public bool ShowPsRouter { get; set; } = true;
    [JsonPropertyName("customShortcuts")] public List<SidebarShortcut> CustomShortcuts { get; set; } =
    [
        new SidebarShortcut { Id = "doctor", Icon = "☆", Label = "Env Doctor", Kind = "python", Target = "{ROOT}\\modules\\doctor\\doctor.py" },
        new SidebarShortcut { Id = "ports", Icon = "⚡", Label = "Listening Ports", Kind = "ps7", Target = "ports" },
    ];
}

public static class DeckCustomizationStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static AppearanceSettings LoadAppearance(MothershipDatabase db)
    {
        var raw = db.GetSetting("appearance_json", "");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<AppearanceSettings>(raw, JsonOpts);
                if (parsed is not null)
                {
                    // One-time upgrade from pre-ClearGlass settings to crisp 85% ClearGlass + CozyGlass terminal
                    if (!raw.Contains("\"terminalEngine\"", StringComparison.OrdinalIgnoreCase))
                    {
                        parsed.Backdrop = "ClearGlass";
                        parsed.GlassOpacity = 0.85;
                        parsed.WindowOpacity = 1.00;
                        parsed.TerminalEngine = "CozyGlass";
                        SaveAppearance(db, parsed);
                    }
                    return parsed;
                }
            }
            catch { }
        }
        return new AppearanceSettings();
    }

    public static void SaveAppearance(MothershipDatabase db, AppearanceSettings settings)
    {
        db.SetSetting("appearance_json", JsonSerializer.Serialize(settings, JsonOpts));
    }

    public static SidebarConfig LoadSidebar(MothershipDatabase db)
    {
        var raw = db.GetSetting("sidebar_json", "");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<SidebarConfig>(raw, JsonOpts);
                if (parsed is not null) return parsed;
            }
            catch { }
        }
        return new SidebarConfig();
    }

    public static void SaveSidebar(MothershipDatabase db, SidebarConfig config)
    {
        db.SetSetting("sidebar_json", JsonSerializer.Serialize(config, JsonOpts));
    }
}
