using System.IO;
using System.Text.Json.Serialization;

namespace Mothership.Widgets;

/// <summary>
/// Manifest for any sideloaded custom widget in widgets/custom/&lt;slug&gt;/widget.json.
/// Supports both "web" (transparent WebView2 HTML/CSS/JS) and "script" (ultra-lightweight native WPF card).
/// </summary>
public sealed class CustomWidgetConfig
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "Custom Widget";
    [JsonPropertyName("author")] public string Author { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "web"; // "web" | "script"
    [JsonPropertyName("entry")] public string Entry { get; set; } = "index.html";
    [JsonPropertyName("runtime")] public string Runtime { get; set; } = "powershell"; // "powershell" | "python"
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = false;
    [JsonPropertyName("monitor")] public int Monitor { get; set; } = 0;
    [JsonPropertyName("x")] public int X { get; set; } = 60;
    [JsonPropertyName("y")] public int Y { get; set; } = 60;
    [JsonPropertyName("width")] public int Width { get; set; } = 260;
    [JsonPropertyName("height")] public int Height { get; set; } = 155;
    [JsonPropertyName("opacity")] public double Opacity { get; set; } = 0.94;
    [JsonPropertyName("clickThrough")] public bool ClickThrough { get; set; } = false;
    [JsonPropertyName("pinToDesktop")] public bool PinToDesktop { get; set; } = true;
    [JsonPropertyName("refreshMs")] public int RefreshMs { get; set; } = 3000;
    [JsonPropertyName("showFrame")] public bool ShowFrame { get; set; } = true;

    [JsonIgnore] public string DirectoryPath { get; set; } = "";
    [JsonIgnore] public string ManifestPath => Path.Combine(DirectoryPath, "widget.json");
    [JsonIgnore] public string EntryFullPath => Path.IsPathRooted(Entry) ? Entry : Path.Combine(DirectoryPath, Entry);
    [JsonIgnore] public bool IsWeb => !string.Equals(Kind, "script", StringComparison.OrdinalIgnoreCase);
}

public sealed class ScriptWidgetPayload
{
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("subtitle")] public string? Subtitle { get; set; }
    [JsonPropertyName("rows")] public List<ScriptWidgetRow>? Rows { get; set; }
}

public sealed class ScriptWidgetRow
{
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("value")] public string Value { get; set; } = "";
    [JsonPropertyName("percent")] public double? Percent { get; set; }
}
