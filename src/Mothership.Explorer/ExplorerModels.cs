using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Mothership.Explorer;

public enum ExplorerViewMode
{
    List,
    Grid,
    Columns,
}

public enum ExplorerSortColumn
{
    Name,
    Type,
    Size,
    Modified,
}

public sealed class ExplorerEntry : INotifyPropertyChanged
{
    private bool _isCut;
    private ImageSource? _thumbnail;
    private ImageSource? _largeIcon;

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
    public bool IsHidden { get; init; }

    public bool IsCut
    {
        get => _isCut;
        set
        {
            if (_isCut == value) return;
            _isCut = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayOpacity));
        }
    }

    public double DisplayOpacity => _isCut ? 0.48 : (IsHidden ? 0.68 : 1.0);

    public ImageSource? LargeIcon
    {
        get => _largeIcon;
        set
        {
            if (ReferenceEquals(_largeIcon, value)) return;
            _largeIcon = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridPreviewSource));
        }
    }

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            if (ReferenceEquals(_thumbnail, value)) return;
            _thumbnail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GridPreviewSource));
            OnPropertyChanged(nameof(HasCustomThumbnail));
        }
    }

    public ImageSource? GridPreviewSource => _thumbnail ?? _largeIcon ?? Icon;
    public bool HasCustomThumbnail => _thumbnail is not null;

    public string TagName { get; set; } = "";
    public string TagColor { get; set; } = "";
    public Brush TagBrush { get; set; } = Brushes.Transparent;
    public Visibility TagVisibility => string.IsNullOrEmpty(TagName) ? Visibility.Collapsed : Visibility.Visible;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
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

public sealed record FavoriteItem(string Group, string Label, string Path, string SubLabel = "", bool IsPinnedCustom = false, bool IsShellCommand = false);

public sealed record BreadcrumbPart(string Label, string FullPath);

public enum ExplorerUndoKind
{
    Create,
    Rename,
    Move,
    Copy,
}

public sealed record ExplorerUndoItem(string SourcePath, string TargetPath, bool IsDirectory);

public sealed record ExplorerUndoRecord(
    ExplorerUndoKind Kind,
    string Description,
    List<ExplorerUndoItem> Items);

public sealed class ExplorerTabState
{
    public string CurrentPath { get; set; } = "";
    public string FilterText { get; set; } = "";
    public bool TaggedOnly { get; set; }
    public Stack<string> BackStack { get; } = new();
    public Stack<string> ForwardStack { get; } = new();
    public Stack<ExplorerUndoRecord> UndoStack { get; } = new();
    public List<ExplorerEntry> AllEntries { get; set; } = [];

    public void PushUndo(ExplorerUndoRecord record)
    {
        if (UndoStack.Count >= 30)
        {
            var keep = UndoStack.Take(29).Reverse().ToList();
            UndoStack.Clear();
            foreach (var r in keep) UndoStack.Push(r);
        }
        UndoStack.Push(record);
    }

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
