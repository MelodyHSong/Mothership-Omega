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
}

public sealed record FavoriteItem(string Group, string Label, string Path, string SubLabel = "");

public sealed record BreadcrumbPart(string Label, string FullPath);

public sealed class ExplorerTabState
{
    public string CurrentPath { get; set; } = "";
    public string FilterText { get; set; } = "";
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
