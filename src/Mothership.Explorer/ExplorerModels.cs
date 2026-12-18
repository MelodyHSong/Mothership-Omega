using System.Windows;
using System.Windows.Media;

namespace Mothership.Explorer;

public sealed class ExplorerEntry
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required bool IsDirectory { get; init; }
    public required string Extension { get; init; }
    public required string TypeLabel { get; init; }
    public required long SizeBytes { get; init; }
    public required string SizeDisplay { get; init; }
    public required DateTime ModifiedLocal { get; init; }
    public required string ModifiedDisplay { get; init; }
    public ImageSource? Icon { get; init; }

    public string TagName { get; set; } = "";
    public string TagColor { get; set; } = "";
    public Brush TagBrush { get; set; } = Brushes.Transparent;
    public Visibility TagVisibility => string.IsNullOrEmpty(TagName) ? Visibility.Collapsed : Visibility.Visible;
}

public static class CozyTagPresets
{
    public static readonly (string Name, string Hex)[] All =
    [
        ("Seafoam",  "#5ED6C6"),
        ("Lavender", "#A79BFF"),
        ("Amber",    "#F2B866"),
        ("Rose",     "#F07F85"),
        ("Mint",     "#7FE09E"),
    ];

    public static Brush ToFrozenBrush(string hex)
    {
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
        catch
        {
            return Brushes.Transparent;
        }
    }
}

public sealed record FavoriteItem(string Group, string Label, string Path, string SubLabel = "");

public sealed record BreadcrumbPart(string Label, string FullPath);

public sealed class ExplorerTabState
{
    public string CurrentPath { get; set; } = "";
    public string FilterText { get; set; } = "";
    public bool TaggedOnly { get; set; }
    public Stack<string> BackStack { get; } = new();
    public Stack<string> ForwardStack { get; } = new();
    public List<ExplorerEntry> AllEntries { get; set; } = [];

    public string TabTitle
    {
        get
        {
            if (string.IsNullOrWhiteSpace(CurrentPath)) return "Explorer";
            var trimmed = CurrentPath.TrimEnd('\\', '/');
            var leaf = System.IO.Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(leaf) ? CurrentPath : leaf;
        }
    }
}

public enum PreviewKind
{
    None,
    Folder,
    Image,
    Text,
    Binary,
}

public sealed record FilePreviewResult(
    PreviewKind Kind,
    string Title,
    string Subtitle,
    string Metadata,
    string? TextContent = null,
    ImageSource? ImagePreview = null);
