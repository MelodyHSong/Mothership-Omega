using System.Text.Json.Serialization;

namespace Mothership.Widgets;

public sealed class WidgetConfig
{
    [JsonPropertyName("id")] public string Id { get; set; } = "telemetry-hud";
    [JsonPropertyName("name")] public string Name { get; set; } = "Orbital Telemetry HUD";
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("monitor")] public int Monitor { get; set; }
    [JsonPropertyName("anchor")] public string Anchor { get; set; } = "top-right";
    [JsonPropertyName("marginX")] public int MarginX { get; set; } = 24;
    [JsonPropertyName("marginY")] public int MarginY { get; set; } = 24;
    [JsonPropertyName("customX")] public int CustomX { get; set; } = 40;
    [JsonPropertyName("customY")] public int CustomY { get; set; } = 40;
    [JsonPropertyName("width")] public int Width { get; set; } = 295;
    [JsonPropertyName("opacity")] public double Opacity { get; set; } = 0.90;
    [JsonPropertyName("clickThrough")] public bool ClickThrough { get; set; } = true;
    [JsonPropertyName("pinToDesktop")] public bool PinToDesktop { get; set; }
    [JsonPropertyName("time24h")] public bool Time24h { get; set; }
    [JsonPropertyName("showSeconds")] public bool ShowSeconds { get; set; }
    [JsonPropertyName("showCpu")] public bool ShowCpu { get; set; } = true;
    [JsonPropertyName("showRam")] public bool ShowRam { get; set; } = true;
    [JsonPropertyName("showDisk")] public bool ShowDisk { get; set; } = true;
    [JsonPropertyName("showNetwork")] public bool ShowNetwork { get; set; } = true;
    [JsonPropertyName("showUptime")] public bool ShowUptime { get; set; } = true;
    [JsonPropertyName("diskDrive")] public string DiskDrive { get; set; } = "C:\\";
}

public sealed class FocusWidgetConfig
{
    [JsonPropertyName("id")] public string Id { get; set; } = "focus-terrarium";
    [JsonPropertyName("name")] public string Name { get; set; } = "Orbital Focus Terrarium";
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("monitor")] public int Monitor { get; set; }
    [JsonPropertyName("anchor")] public string Anchor { get; set; } = "bottom-right";
    [JsonPropertyName("marginX")] public int MarginX { get; set; } = 24;
    [JsonPropertyName("marginY")] public int MarginY { get; set; } = 28;
    [JsonPropertyName("customX")] public int CustomX { get; set; } = 40;
    [JsonPropertyName("customY")] public int CustomY { get; set; } = 40;
    [JsonPropertyName("opacity")] public double Opacity { get; set; } = 0.90;
    [JsonPropertyName("clickThrough")] public bool ClickThrough { get; set; } = true;
    [JsonPropertyName("pinToDesktop")] public bool PinToDesktop { get; set; }
    [JsonPropertyName("focusMinutes")] public int FocusMinutes { get; set; } = 25;
    [JsonPropertyName("breakMinutes")] public int BreakMinutes { get; set; } = 5;
    [JsonPropertyName("chimeEnabled")] public bool ChimeEnabled { get; set; } = true;
}
