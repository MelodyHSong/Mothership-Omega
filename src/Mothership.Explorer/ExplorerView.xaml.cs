using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Core;
using Mothership.PowerShell;
using Mothership.Win32;

namespace Mothership.Explorer;

public sealed record TerminalActionRequest(
    TerminalProfileKind Runtime,
    string WorkingDirectory,
    string? CommandToRun = null,
    string? TabTitle = null);

public partial class ExplorerView : UserControl
{
    public static readonly DependencyProperty ListIconSizeProperty =
        DependencyProperty.Register(nameof(ListIconSize), typeof(double), typeof(ExplorerView), new PropertyMetadata(16.0));
    public static readonly DependencyProperty ListFontSizeProperty =
        DependencyProperty.Register(nameof(ListFontSize), typeof(double), typeof(ExplorerView), new PropertyMetadata(12.0));
    public static readonly DependencyProperty GridTileWidthProperty =
        DependencyProperty.Register(nameof(GridTileWidth), typeof(double), typeof(ExplorerView), new PropertyMetadata(124.0));
    public static readonly DependencyProperty GridThumbSizeProperty =
        DependencyProperty.Register(nameof(GridThumbSize), typeof(double), typeof(ExplorerView), new PropertyMetadata(78.0));
    public static readonly DependencyProperty GridFontSizeProperty =
        DependencyProperty.Register(nameof(GridFontSize), typeof(double), typeof(ExplorerView), new PropertyMetadata(11.5));

    public double ListIconSize { get => (double)GetValue(ListIconSizeProperty); set => SetValue(ListIconSizeProperty, value); }
    public double ListFontSize { get => (double)GetValue(ListFontSizeProperty); set => SetValue(ListFontSizeProperty, value); }
    public double GridTileWidth { get => (double)GetValue(GridTileWidthProperty); set => SetValue(GridTileWidthProperty, value); }
    public double GridThumbSize { get => (double)GetValue(GridThumbSizeProperty); set => SetValue(GridThumbSizeProperty, value); }
    public double GridFontSize { get => (double)GetValue(GridFontSizeProperty); set => SetValue(GridFontSizeProperty, value); }

    private static readonly double[] ListZoomSteps = [0.85, 1.0, 1.15, 1.30, 1.50];
    private static readonly double[] GridTileSteps = [82, 102, 124, 152, 184, 224];

    private readonly List<ExplorerTabState> _tabs = [];
    private int _activeTabIndex = -1;
    private bool _previewVisible = true;
    private bool _sidebarVisible = true;
    private ExplorerViewMode _viewMode = ExplorerViewMode.List;
    private int _listZoomIndex = 1;  // 100%
    private int _gridZoomIndex = 2;  // 124px Medium
    private ExplorerSortColumn _sortColumn = ExplorerSortColumn.Name;
    private bool _sortAscending = true;
    private bool _showHidden;
    private bool _suppressFilterEvent;
    private MothershipDatabase? _db;
    private Point _dragStartPoint;
    private bool _isDragging;
    private ListBoxItem? _highlightedDropRow;
    private readonly HashSet<string> _cutPaths = new(StringComparer.OrdinalIgnoreCase);
    private static bool _lastOpenNewInForge;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _watcherDebounce;
    private int _suppressWatcherCount;
    private CancellationTokenSource? _thumbCts;
    private CancellationTokenSource? _folderSizeCts;
    private CancellationTokenSource? _hashCts;
    private string? _previewedFolderPath;
    private string? _previewedFilePath;
    private ExplorerFileOps.FileChecksumResult? _lastChecksum;
    private string _typeAheadBuffer = "";
    private DateTime _typeAheadLastUtc = DateTime.MinValue;

    private string? _defaultDirectory;

    private ListBox ActiveFileControl => _viewMode == ExplorerViewMode.Grid ? FileGridView : FileListView;

    private List<ExplorerEntry> GetSelectedEntries() =>
        ActiveFileControl.SelectedItems.OfType<ExplorerEntry>().ToList();

    private ExplorerEntry? GetPrimarySelectedEntry() =>
        ActiveFileControl.SelectedItem as ExplorerEntry;

    public string CurrentDirectory => ActiveTab?.CurrentPath ?? _defaultDirectory ?? MothershipPaths.Root;

    public void SetDefaultDirectory(string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            _defaultDirectory = path;
    }

    public Func<string?>? GetOtherPaneDirectory { get; set; }
    public Action? RefreshOtherPane { get; set; }

    public event EventHandler? PaneActivated;
    public event EventHandler<string>? CurrentDirectoryChanged;
    public event EventHandler<string>? SyncActiveTerminalRequested;
    public event EventHandler<TerminalActionRequest>? OpenTerminalActionRequested;
    public event EventHandler<string>? OpenInEditorRequested;
    public event EventHandler<string>? OpenFolderInForgeRequested;
    public event EventHandler<string>? OpenInNotesRequested;
    public event EventHandler<string>? SnoopFolderRequested;
    public event EventHandler<string>? MapTreeRequested;
    public event EventHandler<string>? ForceDeleteRequested;
    public event EventHandler<string>? TranslateFolderRequested;
    public event EventHandler<string>? PreviewInViewerRequested;
    public event EventHandler<string>? QuickPeekRequested;
    public event EventHandler<string>? SelectedFileChanged;
    public event EventHandler<string>? BrowseFolderInInspectorRequested;
    public event EventHandler<(string Path, bool EnqueueOnly)>? PlayInHolodeckRequested;
    public event EventHandler<IReadOnlyList<string>>? SendToAlchemyRequested;

    private ExplorerTabState? ActiveTab =>
        (_activeTabIndex >= 0 && _activeTabIndex < _tabs.Count) ? _tabs[_activeTabIndex] : null;

    public ExplorerView()
    {
        InitializeComponent();
        _watcherDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _watcherDebounce.Tick += (_, _) =>
        {
            _watcherDebounce.Stop();
            if (_suppressWatcherCount == 0 && ActiveTab is not null && Directory.Exists(ActiveTab.CurrentPath))
                RefreshCurrentFolderPreservingSelection();
        };
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public void AttachDatabase(MothershipDatabase db)
    {
        _db = db;
        _showHidden = db.GetSetting("explorer_show_hidden", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
        UpdateHiddenToggleButton();

        if (int.TryParse(db.GetSetting("explorer_list_zoom_idx", "1"), out var lIdx))
            _listZoomIndex = Math.Clamp(lIdx, 0, ListZoomSteps.Length - 1);
        if (int.TryParse(db.GetSetting("explorer_grid_zoom_idx", "2"), out var gIdx))
            _gridZoomIndex = Math.Clamp(gIdx, 0, GridTileSteps.Length - 1);
        if (Enum.TryParse<ExplorerViewMode>(db.GetSetting("explorer_view_mode", "List"), true, out var savedMode))
            SetViewMode(savedMode, persist: false);
        else
            ApplyZoomProperties();

        RefreshFavorites();
        if (ActiveTab is not null)
            NavigateCurrentTab(ActiveTab.CurrentPath, pushHistory: false);
    }

    public void ApplyWatermark(AppearanceSettings appearance)
    {
        bool show = appearance.WatermarkEnabled && appearance.WatermarkOnExplorer;
        var path = appearance.ResolveWatermarkPath();
        if (show && File.Exists(path))
        {
            try
            {
                var bmp = new System.Windows.Media.Imaging.BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                ExplorerWatermark.Source = bmp;
                ExplorerWatermark.Opacity = Math.Clamp(appearance.WatermarkOpacity, 0.02, 0.35);
                ExplorerWatermark.Width = Math.Clamp(appearance.WatermarkSize, 100, 480);
                ExplorerWatermark.Height = ExplorerWatermark.Width;
                switch (appearance.WatermarkAlignment)
                {
                    case "Center":
                        ExplorerWatermark.HorizontalAlignment = HorizontalAlignment.Center;
                        ExplorerWatermark.VerticalAlignment = VerticalAlignment.Center;
                        break;
                    case "TopRight":
                        ExplorerWatermark.HorizontalAlignment = HorizontalAlignment.Right;
                        ExplorerWatermark.VerticalAlignment = VerticalAlignment.Top;
                        break;
                    default:
                        ExplorerWatermark.HorizontalAlignment = HorizontalAlignment.Right;
                        ExplorerWatermark.VerticalAlignment = VerticalAlignment.Bottom;
                        break;
                }
                ExplorerWatermark.Visibility = Visibility.Visible;
                return;
            }
            catch { }
        }
        ExplorerWatermark.Visibility = Visibility.Collapsed;
    }

    public void SetChromeVisibility(bool showSidebar, bool showPreview)
    {
        _sidebarVisible = showSidebar;
        SidebarPane.Visibility = showSidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarSplitter.Visibility = showSidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarCol.Width = showSidebar ? new GridLength(168) : new GridLength(0);
        SidebarSplitterCol.Width = showSidebar ? new GridLength(6) : new GridLength(0);

        _previewVisible = showPreview;
        PreviewPane.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewSplitter.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewCol.Width = showPreview ? new GridLength(255) : new GridLength(0);
        PreviewSplitterCol.Width = showPreview ? new GridLength(6) : new GridLength(0);
    }

    public void SetActiveHighlight(bool isActive)
    {
        RootBorder.BorderBrush = (Brush)Application.Current.Resources[isActive ? "BrushAccentPrimary" : "BrushBorderSubtle"];
    }

    public void RefreshCurrentFolder()
    {
        if (ActiveTab is not null)
            NavigateCurrentTab(ActiveTab.CurrentPath, pushHistory: false);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_tabs.Count == 0)
        {
            RefreshFavorites();
            var startDir = (!string.IsNullOrWhiteSpace(_defaultDirectory) && Directory.Exists(_defaultDirectory))
                ? _defaultDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            OpenNewTab(Directory.Exists(startDir) ? startDir : MothershipPaths.Root);
        }
        else if (ActiveTab is not null)
        {
            RestartWatcher(ActiveTab.CurrentPath);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DisposeWatcher();
        CancelThumbLoader();
        CancelFolderSizeCalc();
        CancelHashCalc();
    }

    private void CancelHashCalc()
    {
        try { _hashCts?.Cancel(); _hashCts?.Dispose(); } catch { }
        _hashCts = null;
    }

    private void CancelThumbLoader()
    {
        try { _thumbCts?.Cancel(); _thumbCts?.Dispose(); } catch { }
        _thumbCts = null;
    }

    private void CancelFolderSizeCalc()
    {
        try { _folderSizeCts?.Cancel(); _folderSizeCts?.Dispose(); } catch { }
        _folderSizeCts = null;
    }

    private void DisposeWatcher()
    {
        _watcherDebounce.Stop();
        if (_watcher is not null)
        {
            try
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
            }
            catch { }
            _watcher = null;
        }
    }

    private void RestartWatcher(string path)
    {
        DisposeWatcher();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return;

        try
        {
            var w = new FileSystemWatcher(path)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            FileSystemEventHandler onFs = (_, _) => ScheduleWatcherRefresh();
            RenamedEventHandler onRen = (_, _) => ScheduleWatcherRefresh();
            w.Created += onFs;
            w.Deleted += onFs;
            w.Changed += onFs;
            w.Renamed += onRen;
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch
        {
            // Network shares or restricted folders may reject FileSystemWatcher; fall back cleanly to manual refresh
        }
    }

    private void ScheduleWatcherRefresh()
    {
        if (_suppressWatcherCount > 0) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_suppressWatcherCount > 0) return;
            _watcherDebounce.Stop();
            _watcherDebounce.Start();
        });
    }

    private IDisposable SuppressWatcher()
    {
        _suppressWatcherCount++;
        return new ActionDisposable(() => _suppressWatcherCount = Math.Max(0, _suppressWatcherCount - 1));
    }

    private sealed class ActionDisposable(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    private void RefreshCurrentFolderPreservingSelection()
    {
        var tab = ActiveTab;
        if (tab is null || !Directory.Exists(tab.CurrentPath)) return;

        var selectedPaths = GetSelectedEntries()
            .Select(x => x.FullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        tab.AllEntries = ExplorerService.ListDirectory(tab.CurrentPath, _db, _showHidden);
        ApplyCutVisuals(tab.AllEntries);
        ApplyFilter();

        if (selectedPaths.Count > 0)
            SelectPathsInView(selectedPaths);

        if (_viewMode == ExplorerViewMode.Columns)
            RenderMillerColumns(tab.CurrentPath);
    }

    private void ApplyCutVisuals(IEnumerable<ExplorerEntry> entries)
    {
        foreach (var e in entries)
            e.IsCut = _cutPaths.Contains(e.FullPath);
    }

    private void SelectPathsInView(IEnumerable<string> paths)
    {
        var set = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (set.Count == 0) return;

        var target = ActiveFileControl;
        target.SelectedItems.Clear();
        ExplorerEntry? first = null;
        if (target.ItemsSource is IEnumerable<ExplorerEntry> visible)
        {
            foreach (var entry in visible)
            {
                if (set.Contains(entry.FullPath))
                {
                    target.SelectedItems.Add(entry);
                    first ??= entry;
                }
            }
        }
        if (first is not null)
            target.ScrollIntoView(first);
    }

    public void OpenNewTab(string path)
    {
        var resolved = Directory.Exists(path) ? path : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var state = new ExplorerTabState { CurrentPath = resolved };
        _tabs.Add(state);
        _activeTabIndex = _tabs.Count - 1;
        NavigateCurrentTab(resolved, pushHistory: false);
    }

    public (List<string> Paths, int ActiveIndex) ExportTabs()
    {
        var paths = _tabs
            .Where(t => !string.IsNullOrWhiteSpace(t.CurrentPath) && Directory.Exists(t.CurrentPath))
            .Select(t => t.CurrentPath)
            .ToList();
        return (paths, Math.Clamp(_activeTabIndex, 0, Math.Max(0, paths.Count - 1)));
    }

    public void RestoreTabs(IEnumerable<string>? paths, int activeIndex)
    {
        var valid = (paths ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
            .Take(12)
            .ToList();
        if (valid.Count == 0) return;

        _tabs.Clear();
        foreach (var p in valid)
            _tabs.Add(new ExplorerTabState { CurrentPath = p });

        _activeTabIndex = Math.Clamp(activeIndex, 0, _tabs.Count - 1);
        RefreshFavorites();
        NavigateCurrentTab(_tabs[_activeTabIndex].CurrentPath, pushHistory: false);
    }

    public void NavigateTo(string path)
    {
        if (ActiveTab is null)
            OpenNewTab(path);
        else
            NavigateCurrentTab(path, pushHistory: true);
    }

    public void RefreshFavorites()
    {
        FavoritesPanel.Children.Clear();
        var items = ExplorerService.LoadFavorites(_db);
        foreach (var group in items.GroupBy(i => i.Group))
        {
            FavoritesPanel.Children.Add(new TextBlock
            {
                Text = group.Key.ToUpperInvariant(),
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentSecondary"],
                Margin = new Thickness(4, 8, 4, 4),
            });

            foreach (var fav in group)
            {
                var f = fav;
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
                sp.Children.Add(new TextBlock
                {
                    Text = f.Label,
                    FontSize = 11.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Left,
                });
                if (!string.IsNullOrEmpty(f.SubLabel))
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = f.SubLabel,
                        FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                        FontSize = 9.5,
                        Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                        HorizontalAlignment = HorizontalAlignment.Left,
                    });
                }

                var btn = new Button
                {
                    Content = sp,
                    Style = (Style)Resources["ExBtn"],
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(6, 4, 6, 4),
                    Margin = new Thickness(0, 1, 0, 1),
                    ToolTip = f.IsShellCommand ? "Open Windows Recycle Bin" : f.Path,
                };
                if (f.IsShellCommand)
                {
                    btn.Click += (_, _) =>
                    {
                        try { Process.Start(new ProcessStartInfo("explorer.exe", f.Path) { UseShellExecute = true }); } catch { }
                    };
                }
                else
                {
                    btn.Click += (_, _) => NavigateCurrentTab(f.Path, pushHistory: true);
                    btn.PreviewMouseDown += (_, me) =>
                    {
                        if (me.ChangedButton == MouseButton.Middle)
                        {
                            OpenNewTab(f.Path);
                            me.Handled = true;
                        }
                    };
                    AttachFolderDropTarget(btn, f.Path);
                }

                if (f.IsPinnedCustom && _db is not null)
                {
                    var cm = new ContextMenu();
                    var unpin = new MenuItem { Header = "✕ Unpin from Quick Access" };
                    unpin.Click += (_, _) =>
                    {
                        _db.UnpinFolder(f.Path);
                        RefreshFavorites();
                    };
                    var openNew = new MenuItem { Header = "Open in New Explorer Tab" };
                    openNew.Click += (_, _) => OpenNewTab(f.Path);
                    cm.Items.Add(openNew);
                    cm.Items.Add(new Separator());
                    cm.Items.Add(unpin);
                    btn.ContextMenu = cm;
                }

                FavoritesPanel.Children.Add(btn);
            }
        }
    }

    private void NavigateCurrentTab(string path, bool pushHistory)
    {
        var tab = ActiveTab;
        if (tab is null || string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return;

        if (pushHistory && !string.IsNullOrWhiteSpace(tab.CurrentPath) &&
            !tab.CurrentPath.Equals(path, StringComparison.OrdinalIgnoreCase))
        {
            tab.BackStack.Push(tab.CurrentPath);
            tab.ForwardStack.Clear();
        }

        tab.CurrentPath = path;
        tab.FilterText = "";
        _suppressFilterEvent = true;
        FilterBox.Text = "";
        _suppressFilterEvent = false;

        tab.AllEntries = ExplorerService.ListDirectory(path, _db, _showHidden);
        ApplyCutVisuals(tab.AllEntries);
        RenderActiveTab();
        RestartWatcher(path);
        CurrentDirectoryChanged?.Invoke(this, path);
    }

    private void RenderActiveTab()
    {
        RenderTabStrip();
        var tab = ActiveTab;
        if (tab is null) return;

        RenderBreadcrumbs(tab.CurrentPath);
        UpdateTagFilterButton(tab.TaggedOnly);
        UpdateHiddenToggleButton();
        ApplyFilter();
        LoadFolderNote(tab.CurrentPath);
        ClearPreview(tab.CurrentPath);

        if (_viewMode == ExplorerViewMode.Columns)
            RenderMillerColumns(tab.CurrentPath);
    }

    private void LoadFolderNote(string folderPath)
    {
        TxtNoteSaved.Visibility = Visibility.Collapsed;
        FolderNoteBox.Text = _db?.GetFolderNote(folderPath) ?? "";
    }

    private void FolderNoteBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_db is null || ActiveTab is null) return;
        _db.SetFolderNote(ActiveTab.CurrentPath, FolderNoteBox.Text);
        TxtNoteSaved.Visibility = Visibility.Visible;
    }

    private void RenderMillerColumns(string currentPath)
    {
        MillerColumnsPanel.Children.Clear();
        var parts = ExplorerService.BuildBreadcrumbs(currentPath);
        // Show up to the last 4 directory levels horizontally for clean Miller column browsing
        var displayParts = parts.Skip(Math.Max(0, parts.Count - 4)).ToList();

        for (int colIdx = 0; colIdx < displayParts.Count; colIdx++)
        {
            var part = displayParts[colIdx];
            var nextPartPath = colIdx + 1 < displayParts.Count ? displayParts[colIdx + 1].FullPath : null;
            var entries = ExplorerService.ListDirectory(part.FullPath, _db, _showHidden);

            var colBorder = new Border
            {
                Width = 215,
                Background = (Brush)Application.Current.Resources["BrushPanel"],
                BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(4),
            };

            var colGrid = new Grid();
            colGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            colGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            colGrid.Children.Add(new TextBlock
            {
                Text = part.Label,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
                Margin = new Thickness(6, 4, 6, 6),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var lb = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                ItemsSource = entries,
                ItemTemplate = BuildMillerItemTemplate(),
            };
            Grid.SetRow(lb, 1);

            if (nextPartPath is not null)
            {
                var match = entries.FirstOrDefault(e => e.FullPath.Equals(nextPartPath, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    lb.SelectedItem = match;
            }

            lb.SelectionChanged += (_, _) =>
            {
                if (lb.SelectedItem is not ExplorerEntry entry) return;
                ShowPreviewFor(entry);
                if (entry.IsDirectory && !entry.FullPath.Equals(CurrentDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    NavigateCurrentTab(entry.FullPath, pushHistory: true);
                }
            };

            lb.MouseDoubleClick += (_, _) =>
            {
                if (lb.SelectedItem is ExplorerEntry entry && !entry.IsDirectory)
                {
                    try { Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true }); } catch { }
                }
            };

            // Drag OUT & Drop INTO Miller Column folder
            var colPath = part.FullPath;
            lb.AllowDrop = true;
            lb.PreviewMouseLeftButtonDown += (_, me) => _dragStartPoint = me.GetPosition(null);
            lb.PreviewMouseMove += (_, me) =>
            {
                if (me.LeftButton != MouseButtonState.Pressed || _isDragging) return;
                var delta = me.GetPosition(null) - _dragStartPoint;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                if (lb.SelectedItem is ExplorerEntry entry && (File.Exists(entry.FullPath) || Directory.Exists(entry.FullPath)))
                    StartFileDrag(lb, [entry.FullPath]);
            };
            lb.DragOver += (_, de) => HandleFolderDragOver(de, colPath);
            lb.Drop += (_, de) => HandleFolderDrop(de, colPath);

            colGrid.Children.Add(lb);
            colBorder.Child = colGrid;
            MillerColumnsPanel.Children.Add(colBorder);
        }

        MillerScroller.ScrollToRightEnd();
    }

    private static DataTemplate BuildMillerItemTemplate()
    {
        var xaml = """
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                <DockPanel Margin="2,1">
                    <Border DockPanel.Dock="Right"
                            Visibility="{Binding TagVisibility}"
                            Background="{Binding TagBrush}"
                            Width="8" Height="8"
                            CornerRadius="4"
                            Margin="6,0,2,0"
                            VerticalAlignment="Center" />
                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                        <Image Source="{Binding Icon}" Width="14" Height="14" Margin="0,0,6,0" />
                        <TextBlock Text="{Binding Name}" FontSize="11.5" TextTrimming="CharacterEllipsis" MaxWidth="150" />
                    </StackPanel>
                </DockPanel>
            </DataTemplate>
            """;
        return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    }

    private void RenderTabStrip()
    {
        TabStripPanel.Children.Clear();
        for (int i = 0; i < _tabs.Count; i++)
        {
            int idx = i;
            var tab = _tabs[i];
            bool active = idx == _activeTabIndex;

            var inner = new StackPanel { Orientation = Orientation.Horizontal };
            inner.Children.Add(new TextBlock
            {
                Text = tab.TabTitle,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(0, 0, 6, 0),
                MaxWidth = 120,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            if (_tabs.Count > 1)
            {
                var close = new Button
                {
                    Content = "×",
                    Width = 16,
                    Height = 16,
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    Cursor = Cursors.Hand,
                };
                close.Click += (_, e) =>
                {
                    e.Handled = true;
                    CloseTab(idx);
                };
                inner.Children.Add(close);
            }

            var btn = new Button
            {
                Content = inner,
                Style = (Style)Resources["ExBtn"],
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(9, 3, 6, 3),
                BorderBrush = (Brush)Application.Current.Resources[active ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                Background = (Brush)Application.Current.Resources[active ? "BrushHover" : "BrushPanelElevated"],
            };
            btn.Click += (_, _) =>
            {
                _activeTabIndex = idx;
                _suppressFilterEvent = true;
                FilterBox.Text = _tabs[idx].FilterText;
                _suppressFilterEvent = false;
                RenderActiveTab();
                RestartWatcher(_tabs[idx].CurrentPath);
                CurrentDirectoryChanged?.Invoke(this, _tabs[idx].CurrentPath);
            };
            btn.PreviewMouseDown += (_, me) =>
            {
                if (me.ChangedButton == MouseButton.Middle && _tabs.Count > 1)
                {
                    CloseTab(idx);
                    me.Handled = true;
                }
            };
            TabStripPanel.Children.Add(btn);
        }
    }

    private void CloseTab(int idx)
    {
        if (_tabs.Count <= 1 || idx < 0 || idx >= _tabs.Count) return;
        _tabs.RemoveAt(idx);
        if (_activeTabIndex >= _tabs.Count)
            _activeTabIndex = _tabs.Count - 1;
        RenderActiveTab();
        if (ActiveTab is not null)
            RestartWatcher(ActiveTab.CurrentPath);
    }

    private void RenderBreadcrumbs(string path)
    {
        BreadcrumbPanel.Children.Clear();
        var parts = ExplorerService.BuildBreadcrumbs(path);
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var nextPath = i + 1 < parts.Count ? parts[i + 1].FullPath : null;

            var btn = new Button
            {
                Content = part.Label,
                Style = (Style)Resources["ExBtn"],
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(5, 2, 5, 2),
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources[i == parts.Count - 1 ? "BrushAccentPrimary" : "BrushTextPrimary"],
            };
            btn.Click += (_, _) => NavigateCurrentTab(part.FullPath, pushHistory: true);
            btn.PreviewMouseDown += (_, me) =>
            {
                if (me.ChangedButton == MouseButton.Middle)
                {
                    OpenNewTab(part.FullPath);
                    me.Handled = true;
                }
            };
            AttachFolderDropTarget(btn, part.FullPath);
            BreadcrumbPanel.Children.Add(btn);

            // Clickable '>' sibling/subfolder dropdown button (Windows Explorer parity)
            var chevron = new Button
            {
                Content = "›",
                Style = (Style)Resources["ExBtn"],
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(0, 0, 1, 0),
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                ToolTip = $"Browse subfolders of {part.Label}",
            };
            var parentForDropdown = part.FullPath;
            var activeChild = nextPath;
            chevron.Click += (_, _) => OpenBreadcrumbSubfolderMenu(chevron, parentForDropdown, activeChild);
            BreadcrumbPanel.Children.Add(chevron);
        }
    }

    private void OpenBreadcrumbSubfolderMenu(Button anchor, string parentFolder, string? activeChildPath)
    {
        var subs = ExplorerService.ListSubfolders(parentFolder, _showHidden, maxCount: 48);
        var menu = new ContextMenu
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
        };

        if (subs.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "(No subfolders)", IsEnabled = false });
        }
        else
        {
            foreach (var sub in subs)
            {
                var target = sub.FullPath;
                bool isCurrent = activeChildPath is not null &&
                    target.TrimEnd('\\').Equals(activeChildPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                var mi = new MenuItem
                {
                    Header = isCurrent ? $"● {sub.Label}" : sub.Label,
                    FontWeight = isCurrent ? FontWeights.Bold : FontWeights.Normal,
                };
                mi.Click += (_, _) => NavigateCurrentTab(target, pushHistory: true);
                menu.Items.Add(mi);
            }
        }

        menu.IsOpen = true;
    }

    private void ApplyFilter()
    {
        var tab = ActiveTab;
        if (tab is null) return;

        IEnumerable<ExplorerEntry> seq = tab.AllEntries;
        if (tab.TaggedOnly)
            seq = seq.Where(e => !string.IsNullOrEmpty(e.TagName));

        var q = tab.FilterText.Trim();
        if (!string.IsNullOrEmpty(q))
            seq = seq.Where(e => e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || e.TagName.Contains(q, StringComparison.OrdinalIgnoreCase));

        var filtered = ExplorerService.SortEntries(seq, _sortColumn, _sortAscending);
        FileListView.ItemsSource = filtered;
        FileGridView.ItemsSource = filtered;

        if (_viewMode == ExplorerViewMode.Grid)
            PopulateGridVisualsAsync(filtered);

        UpdateStatusFooter(filtered);
    }

    private void UpdateStatusFooter(IReadOnlyList<ExplorerEntry>? visibleOverride = null)
    {
        var tab = ActiveTab;
        if (tab is null) return;
        var visible = visibleOverride ?? (ActiveFileControl.ItemsSource as IReadOnlyList<ExplorerEntry>) ?? tab.AllEntries;

        int dirs = visible.Count(e => e.IsDirectory);
        int files = visible.Count - dirs;
        int tagged = tab.AllEntries.Count(e => !string.IsNullOrEmpty(e.TagName));
        var selected = GetSelectedEntries();

        string baseText = tagged > 0
            ? $"{visible.Count} items ({dirs} folders, {files} files • {tagged} tagged)"
            : $"{visible.Count} items ({dirs} folders, {files} files)";

        if (selected.Count > 0)
        {
            long selBytes = selected.Where(s => !s.IsDirectory && s.SizeBytes > 0).Sum(s => s.SizeBytes);
            string sizePart = selBytes > 0 ? $" ({ExplorerService.FormatSize(selBytes)})" : "";
            TxtExplorerStats.Text = $"{visible.Count} items  •  {selected.Count} selected{sizePart}";
        }
        else
        {
            TxtExplorerStats.Text = baseText;
        }
    }

    private void PopulateGridVisualsAsync(List<ExplorerEntry> entries)
    {
        CancelThumbLoader();
        var cts = new CancellationTokenSource();
        _thumbCts = cts;
        var ct = cts.Token;

        // Populate instant 32x32 large shell icons immediately, then upgrade every tile in background
        // to razor-sharp 192px HD shell icons / thumbnails (images, .url, .lnk, folders, .afdesign, videos, etc.)
        var imageEntries = new List<ExplorerEntry>();
        var shellHdEntries = new List<ExplorerEntry>();
        foreach (var entry in entries)
        {
            entry.LargeIcon ??= ShellIconCache.GetLargeIcon(entry.FullPath, entry.IsDirectory);
            if (entry.Thumbnail is not null) continue;

            if (!entry.IsDirectory && ShellIconCache.IsThumbnailImage(entry.Extension))
                imageEntries.Add(entry);
            else
                shellHdEntries.Add(entry);
        }

        if (imageEntries.Count > 0)
        {
            _ = Task.Run(async () =>
            {
                using var sem = new SemaphoreSlim(4);
                var tasks = imageEntries.Select(async entry =>
                {
                    try
                    {
                        await sem.WaitAsync(ct);
                        try
                        {
                            if (ct.IsCancellationRequested) return;
                            var thumb = await ShellIconCache.LoadThumbnailAsync(entry.FullPath, entry.ModifiedLocal, 220, ct);
                            if (thumb is not null && !ct.IsCancellationRequested)
                                _ = Dispatcher.BeginInvoke(() => entry.Thumbnail = thumb, DispatcherPriority.Background);
                        }
                        finally
                        {
                            sem.Release();
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch { }
                });
                await Task.WhenAll(tasks);
            }, ct);
        }

        if (shellHdEntries.Count > 0)
        {
            _ = Task.Run(async () =>
            {
                foreach (var entry in shellHdEntries)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        var hd = await ShellIconCache.LoadHighResShellImageAsync(entry.FullPath, entry.IsDirectory, entry.ModifiedLocal, 192, ct);
                        if (hd is not null && !ct.IsCancellationRequested)
                            _ = Dispatcher.BeginInvoke(() => entry.Thumbnail = hd, DispatcherPriority.Background);
                    }
                    catch (OperationCanceledException) { break; }
                    catch { }
                }
            }, ct);
        }
    }

    private void UpdateTagFilterButton(bool taggedOnly)
    {
        BtnTagFilter.Style = (Style)Resources[taggedOnly ? "SyncBtn" : "ExBtn"];
    }

    private void UpdateHiddenToggleButton()
    {
        BtnHiddenToggle.Style = (Style)Resources[_showHidden ? "SyncBtn" : "ExBtn"];
    }

    private void ClearPreview(string folderPath)
    {
        CancelFolderSizeCalc();
        CancelHashCalc();
        _previewedFolderPath = folderPath;
        _previewedFilePath = null;
        _lastChecksum = null;
        HashVerifierBox.Visibility = Visibility.Collapsed;
        BtnCalcHash.Visibility = Visibility.Collapsed;
        TxtPreviewTitle.Text = Path.GetFileName(folderPath.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf : folderPath;
        TxtPreviewMeta.Text = folderPath;
        ImgPreview.Visibility = Visibility.Collapsed;
        ImgPreview.Source = null;
        TxtPreviewBody.Visibility = Visibility.Collapsed;
        TxtPreviewBody.Text = "";
        BtnCalcFolderSize.Visibility = Directory.Exists(folderPath) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowPreviewFor(ExplorerEntry entry)
    {
        if (!_previewVisible) return;
        CancelFolderSizeCalc();
        CancelHashCalc();
        _previewedFolderPath = entry.IsDirectory ? entry.FullPath : null;
        _previewedFilePath = !entry.IsDirectory ? entry.FullPath : null;
        _lastChecksum = null;
        HashVerifierBox.Visibility = Visibility.Collapsed;
        TxtExpectedHash.Text = "";
        TxtHashMatchStatus.Visibility = Visibility.Collapsed;
        BtnCalcFolderSize.Visibility = entry.IsDirectory ? Visibility.Visible : Visibility.Collapsed;
        BtnCalcHash.Visibility = !entry.IsDirectory ? Visibility.Visible : Visibility.Collapsed;

        var preview = FilePreviewHelper.BuildPreview(entry);
        TxtPreviewTitle.Text = preview.Title;
        TxtPreviewMeta.Text = preview.Metadata;

        ImgPreview.Visibility = preview.Kind == PreviewKind.Image ? Visibility.Visible : Visibility.Collapsed;
        ImgPreview.Source = preview.ImagePreview;

        TxtPreviewBody.Visibility = preview.Kind == PreviewKind.Text ? Visibility.Visible : Visibility.Collapsed;
        TxtPreviewBody.Text = preview.TextContent ?? "";
    }

    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewMode != ExplorerViewMode.List) return;
        HandleSelectionChanged(FileListView.SelectedItem as ExplorerEntry);
    }

    private void FileGridView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewMode != ExplorerViewMode.Grid) return;
        HandleSelectionChanged(FileGridView.SelectedItem as ExplorerEntry);
    }

    private void HandleSelectionChanged(ExplorerEntry? entry)
    {
        UpdateStatusFooter();
        if (entry is not null)
        {
            ShowPreviewFor(entry);
            if (!entry.IsDirectory && File.Exists(entry.FullPath))
                SelectedFileChanged?.Invoke(this, entry.FullPath);
        }
        else if (ActiveTab is not null)
        {
            ClearPreview(ActiveTab.CurrentPath);
        }
    }

    private void FileListView_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedEntry();

    private void OpenSelectedEntry()
    {
        var entry = GetPrimarySelectedEntry();
        if (entry is null) return;

        if (entry.IsDirectory)
        {
            NavigateCurrentTab(entry.FullPath, pushHistory: true);
        }
        else
        {
            try { Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true }); }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not open '{entry.Name}':\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void FileListView_ContextMenuOpening(object sender, ContextMenuEventArgs e) =>
        PopulateContextMenu(ItemContextMenu, FileListView, e.OriginalSource as DependencyObject);

    private void FileGridView_ContextMenuOpening(object sender, ContextMenuEventArgs e) =>
        PopulateContextMenu(GridContextMenu, FileGridView, e.OriginalSource as DependencyObject);

    private void PopulateContextMenu(ContextMenu menu, ListBox hostList, DependencyObject? origin)
    {
        // Clicking empty space clears selection so users get the folder/empty-space menu
        var clickedItem = FindAncestor<ListBoxItem>(origin);
        if (clickedItem is null)
            hostList.SelectedItems.Clear();

        var selected = hostList.SelectedItems.OfType<ExplorerEntry>().ToList();
        var primary = selected.FirstOrDefault();
        menu.Items.Clear();

        void Add(string header, Action action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => action();
            menu.Items.Add(mi);
        }

        bool hasClipFiles = ExplorerFileOps.HasWindowsClipboardFiles();
        var topUndo = ActiveTab?.UndoStack.Count > 0 ? ActiveTab.UndoStack.Peek() : null;

        if (primary is null)
        {
            var newMenu = new MenuItem { Header = "✨ New" };
            foreach (var item in BuildNewMenuItems())
                newMenu.Items.Add(item);
            menu.Items.Add(newMenu);

            if (hasClipFiles)
                Add("📋 Paste  (Ctrl+V)", () => PasteFromClipboard(CurrentDirectory));

            if (topUndo is not null)
                Add($"↶ Undo {topUndo.Description}  (Ctrl+Z)", UndoLastAction);

            menu.Items.Add(new Separator());
            var sortMenu = new MenuItem { Header = "⇅ Sort By" };
            foreach (var (col, label) in new[] { (ExplorerSortColumn.Name, "Name"), (ExplorerSortColumn.Type, "Type"), (ExplorerSortColumn.Size, "Size"), (ExplorerSortColumn.Modified, "Modified") })
            {
                var c = col;
                var sm = new MenuItem
                {
                    Header = _sortColumn == c ? $"{label} {(_sortAscending ? "▲" : "▼")}" : label,
                };
                sm.Click += (_, _) => SetSortColumn(c);
                sortMenu.Items.Add(sm);
            }
            menu.Items.Add(sortMenu);
            Add(_showHidden ? "👁 Hide Hidden Files  (Ctrl+H)" : "👁 Show Hidden Files  (Ctrl+H)", ToggleShowHidden);

            menu.Items.Add(new Separator());
            Add("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, CurrentDirectory, null, $"Ω {ActiveTab?.TabTitle}")));
            Add("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, CurrentDirectory, null, $"PS5.1 {ActiveTab?.TabTitle}")));
            Add("Open in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{CurrentDirectory}\"") { UseShellExecute = true }));
            Add("Refresh Folder  (F5)", RefreshCurrentFolder);
            return;
        }

        if (primary.IsDirectory)
        {
            Add("Open", () => NavigateCurrentTab(primary.FullPath, pushHistory: true));
            Add("Open in New Explorer Tab", () => OpenNewTab(primary.FullPath));
            if (_db is not null)
            {
                bool isPinned = _db.GetPinnedFolders().Any(p => p.FolderPath.Equals(primary.FullPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
                Add(isPinned ? "✕ Unpin from Quick Access" : "📌 Pin to Quick Access", () =>
                {
                    if (isPinned) _db.UnpinFolder(primary.FullPath);
                    else _db.PinFolder(primary.FullPath, primary.Name);
                    RefreshFavorites();
                    TxtSyncHint.Text = isPinned ? $"Unpinned '{primary.Name}'" : $"📌 Pinned '{primary.Name}' to Quick Access";
                });
            }
            menu.Items.Add(new Separator());
            Add("⚒ Open Folder in Forge", () => OpenFolderInForgeRequested?.Invoke(this, primary.FullPath));
            var pipelineMenu = new MenuItem { Header = "✦ Asset Pipeline" };
            var pLex = new MenuItem { Header = "🌐 Translate Names in Lexicon" };
            pLex.Click += (_, _) => TranslateFolderRequested?.Invoke(this, primary.FullPath);
            var pIns = new MenuItem { Header = "🧊 Browse Assets in Inspector" };
            pIns.Click += (_, _) => BrowseFolderInInspectorRequested?.Invoke(this, primary.FullPath);
            var pSnp = new MenuItem { Header = "🔍 Audit Heavy Files in Snooper" };
            pSnp.Click += (_, _) => SnoopFolderRequested?.Invoke(this, primary.FullPath);
            var pAlc = new MenuItem { Header = "🧪 Batch Textures in Alchemy" };
            pAlc.Click += (_, _) => SendToAlchemyRequested?.Invoke(this, [primary.FullPath]);
            pipelineMenu.Items.Add(pLex);
            pipelineMenu.Items.Add(pIns);
            pipelineMenu.Items.Add(pAlc);
            pipelineMenu.Items.Add(pSnp);
            menu.Items.Add(pipelineMenu);
            Add("🔍 Snoop Storage Here", () => SnoopFolderRequested?.Invoke(this, primary.FullPath));
            Add("🗺 Map ASCII Tree Here", () => MapTreeRequested?.Invoke(this, primary.FullPath));
            Add("🌐 Bulk Translate Names Here...", () => TranslateFolderRequested?.Invoke(this, primary.FullPath));
            menu.Items.Add(new Separator());
            Add("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, primary.FullPath, null, $"Ω {primary.Name}")));
            Add("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, primary.FullPath, null, $"PS5.1 {primary.Name}")));
        }
        else
        {
            var ext = primary.Extension.ToLowerInvariant();
            Add("Open", OpenSelectedEntry);
            Add("Open With...", () => ExplorerFileOps.ShowOpenWithDialog(primary.FullPath));
            Add("👁 Quick Peek (Space)", () => QuickPeekRequested?.Invoke(this, primary.FullPath));
            Add("🧊 Preview in Inspector", () => PreviewInViewerRequested?.Invoke(this, primary.FullPath));
            if (ext is ".mp4" or ".webm" or ".mkv" or ".mov" or ".m4v" or ".ogv" or ".mp3" or ".wav" or ".ogg" or ".flac" or ".m4a" or ".aac")
            {
                Add("📡 Play in Holodeck", () => PlayInHolodeckRequested?.Invoke(this, (primary.FullPath, false)));
                Add("📡 + Queue in Holodeck", () => PlayInHolodeckRequested?.Invoke(this, (primary.FullPath, true)));
            }
            if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".webp" or ".ico")
            {
                var imgPaths = selected
                    .Where(s => !s.IsDirectory && s.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".tif" or ".tiff" or ".webp" or ".ico")
                    .Select(s => s.FullPath)
                    .ToList();
                Add(imgPaths.Count > 1 ? $"🧪 Send {imgPaths.Count} Images to Alchemy" : "🧪 Send to Alchemy Image Lab",
                    () => SendToAlchemyRequested?.Invoke(this, imgPaths));
            }
            if (ext is ".md" or ".markdown" or ".txt" or ".note")
                Add("☆ Open in Journal", () => OpenInNotesRequested?.Invoke(this, primary.FullPath));
            Add("⚒ Open in Forge", () => OpenInEditorRequested?.Invoke(this, primary.FullPath));
            menu.Items.Add(new Separator());

            var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
            if (ext is ".ps1" or ".psm1")
            {
                Add("▶ Run in PowerShell 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"Ω {primary.Name}")));
                Add("▶ Run in PowerShell 5.1 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"PS5.1 {primary.Name}")));
            }
            else if (ext == ".py")
            {
                Add("▶ Run Python Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"python '{primary.FullPath.Replace("'", "''")}'", $"Py {primary.Name}")));
            }
            else if (ext is ".bat" or ".cmd")
            {
                Add("▶ Run Batch Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"BAT {primary.Name}")));
            }
        }

        // Built-in ZIP Archive Operations
        menu.Items.Add(new Separator());
        if (!primary.IsDirectory && selected.Count == 1 && primary.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var zipStem = Path.GetFileNameWithoutExtension(primary.Name);
            Add($"📂 Extract to '{zipStem}\\'", () => _ = ExtractZipEntryAsync(primary.FullPath, createSubfolder: true));
            Add("📂 Extract Here", () => _ = ExtractZipEntryAsync(primary.FullPath, createSubfolder: false));
        }
        Add(selected.Count == 1 ? $"📦 Compress '{primary.Name}' to ZIP" : $"📦 Compress {selected.Count} items to ZIP",
            () => _ = CompressSelectedToZipAsync(selected));

        // Standard Windows Explorer Clipboard & File Ops
        menu.Items.Add(new Separator());
        Add("✂ Cut  (Ctrl+X)", () => CopySelectedToClipboard(isCut: true));
        Add("📄 Copy  (Ctrl+C)", () => CopySelectedToClipboard(isCut: false));
        if (primary.IsDirectory && selected.Count == 1 && hasClipFiles)
            Add($"📋 Paste into '{primary.Name}'", () => PasteFromClipboard(primary.FullPath));
        Add("📑 Duplicate  (Ctrl+D)", DuplicateSelected);
        if (selected.Count == 1)
            Add("✎ Rename  (F2)", PromptRenameSelected);
        Add(selected.Count > 1 ? $"✎ Batch Rename ({selected.Count})  (Ctrl+Shift+R)" : "✎ Batch Rename...  (Ctrl+Shift+R)",
            PromptBatchRenameSelected);
        if (topUndo is not null)
            Add($"↶ Undo {topUndo.Description}  (Ctrl+Z)", UndoLastAction);

        // SQLite Color Tag submenu (XYplorer-inspired)
        if (_db is not null)
        {
            menu.Items.Add(new Separator());
            var tagMenu = new MenuItem { Header = "● Color Tag" };
            foreach (var (name, hex) in CozyTagPresets.All)
            {
                var n = name;
                var h = hex;
                var sub = new MenuItem { Header = $"● {n}" };
                sub.Click += (_, _) =>
                {
                    foreach (var s in selected)
                        _db.SetItemTag(s.FullPath, n, h);
                    RefreshCurrentFolder();
                };
                tagMenu.Items.Add(sub);
            }
            tagMenu.Items.Add(new Separator());
            var clearSub = new MenuItem { Header = "✕ Clear Tag" };
            clearSub.Click += (_, _) =>
            {
                foreach (var s in selected)
                    _db.ClearItemTag(s.FullPath);
                RefreshCurrentFolder();
            };
            tagMenu.Items.Add(clearSub);
            menu.Items.Add(tagMenu);
        }

        // Dual-Pane Copy / Move actions
        var otherDir = GetOtherPaneDirectory?.Invoke();
        if (!string.IsNullOrWhiteSpace(otherDir) &&
            Directory.Exists(otherDir) &&
            !otherDir.Equals(CurrentDirectory, StringComparison.OrdinalIgnoreCase))
        {
            menu.Items.Add(new Separator());
            var otherLeaf = Path.GetFileName(otherDir.TrimEnd('\\')) is { Length: > 0 } l ? l : otherDir;
            Add($"→ Copy to Other Pane ({otherLeaf})", () => TransferToFolder(selected, otherDir, move: false));
            Add($"⇒ Move to Other Pane ({otherLeaf})", () => TransferToFolder(selected, otherDir, move: true));
        }

        menu.Items.Add(new Separator());
        Add("Copy as Path  (Ctrl+Shift+C)", CopySelectedAsQuotedPath);
        Add("Copy Full Path", () => Clipboard.SetText(string.Join(Environment.NewLine, selected.Select(s => s.FullPath))));
        if (!primary.IsDirectory && selected.Count == 1)
        {
            var hashMenu = new MenuItem { Header = "# Checksum (SHA-256 / MD5)" };
            var cpSha = new MenuItem { Header = "Copy SHA-256" };
            cpSha.Click += (_, _) => _ = CopyFileHashAsync(primary.FullPath, sha256: true);
            var cpMd5 = new MenuItem { Header = "Copy MD5" };
            cpMd5.Click += (_, _) => _ = CopyFileHashAsync(primary.FullPath, sha256: false);
            var verHash = new MenuItem { Header = "Verify Hash in Preview Pane" };
            verHash.Click += (_, _) => _ = RunPreviewHashAsync(primary.FullPath);
            hashMenu.Items.Add(cpSha);
            hashMenu.Items.Add(cpMd5);
            hashMenu.Items.Add(new Separator());
            hashMenu.Items.Add(verHash);
            menu.Items.Add(hashMenu);
        }
        Add("Open in VS Code", () => OpenInVsCode(primary.FullPath));
        Add("🔥 Force Unlock & Delete...", () => ForceDeleteRequested?.Invoke(this, primary.FullPath));
        Add("Reveal in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{primary.FullPath}\"") { UseShellExecute = true }));
        menu.Items.Add(new Separator());
        Add($"Send to Recycle Bin ({selected.Count})", () => DeleteSelectedToRecycleBin(selected));
        Add($"⚠ Permanent Delete ({selected.Count})  (Shift+Del)", () => PermanentDeleteSelected(selected));
        Add("Windows Properties...", () => ShellInteropService.ShowPropertiesDialog(primary.FullPath, GetOwnerHwnd()));
        Add("Native Windows Shell Menu...", () =>
        {
            Dispatcher.BeginInvoke(() => ShellInteropService.ShowNativeContextMenu(primary.FullPath, GetOwnerHwnd()));
        });
    }

    private void TransferToFolder(List<ExplorerEntry> entries, string destDir, bool move)
    {
        ExecuteFileDropTransfer(entries.Select(e => e.FullPath).ToArray(), destDir, move);
    }

    // ------------------------------------------------------------------
    // DRAG & DROP (Internal, Subfolder, Breadcrumb, Favorites, Dual-Pane, External)
    // ------------------------------------------------------------------
    private void FileListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        HandleListMouseLeftButtonDown(FileListView, e);

    private void FileGridView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        HandleListMouseLeftButtonDown(FileGridView, e);

    private void HandleListMouseLeftButtonDown(ListBox host, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);

        // Preserve multi-selection when pressing down on an already-selected item to start dragging all selected items
        if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject) is { IsSelected: true } &&
            host.SelectedItems.Count > 1 &&
            Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
        }
    }

    private void FileListView_PreviewMouseMove(object sender, MouseEventArgs e) =>
        HandleListMouseMove(FileListView, e);

    private void FileGridView_PreviewMouseMove(object sender, MouseEventArgs e) =>
        HandleListMouseMove(FileGridView, e);

    private void HandleListMouseMove(ListBox host, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _isDragging) return;

        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        // Ignore scrollbar drags
        if (FindAncestor<System.Windows.Controls.Primitives.ScrollBar>(e.OriginalSource as DependencyObject) is not null)
            return;

        var selected = host.SelectedItems.OfType<ExplorerEntry>()
            .Select(x => x.FullPath)
            .Where(p => File.Exists(p) || Directory.Exists(p))
            .ToArray();

        if (selected.Length == 0 &&
            FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is ExplorerEntry single &&
            (File.Exists(single.FullPath) || Directory.Exists(single.FullPath)))
        {
            selected = [single.FullPath];
        }

        if (selected.Length > 0)
            StartFileDrag(host, selected);
    }

    private void StartFileDrag(DependencyObject dragSource, string[] paths)
    {
        _isDragging = true;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, paths);
            DragDrop.DoDragDrop(dragSource, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
        finally
        {
            _isDragging = false;
            ClearDropRowHighlight();
        }
    }

    private void FileListView_DragOver(object sender, DragEventArgs e) => HandleFileViewDragOver(e);
    private void FileListView_DragLeave(object sender, DragEventArgs e) => ClearDropRowHighlight();
    private void FileListView_Drop(object sender, DragEventArgs e) => HandleFileViewDrop(e);

    private void FileGridView_DragOver(object sender, DragEventArgs e) => HandleFileViewDragOver(e);
    private void FileGridView_DragLeave(object sender, DragEventArgs e) => ClearDropRowHighlight();
    private void FileGridView_Drop(object sender, DragEventArgs e) => HandleFileViewDrop(e);

    private void HandleFileViewDragOver(DragEventArgs e)
    {
        var (destDir, targetRow) = ResolveItemDropTarget(e.OriginalSource as DependencyObject);
        SetDropRowHighlight(targetRow);
        HandleFolderDragOver(e, destDir);
    }

    private void HandleFileViewDrop(DragEventArgs e)
    {
        var (destDir, _) = ResolveItemDropTarget(e.OriginalSource as DependencyObject);
        ClearDropRowHighlight();
        HandleFolderDrop(e, destDir);
    }

    private (string DestDir, ListBoxItem? FolderItem) ResolveItemDropTarget(DependencyObject? origin)
    {
        var row = FindAncestor<ListBoxItem>(origin);
        if (row?.DataContext is ExplorerEntry { IsDirectory: true } folderEntry && Directory.Exists(folderEntry.FullPath))
            return (folderEntry.FullPath, row);
        return (CurrentDirectory, null);
    }

    private void SetDropRowHighlight(ListBoxItem? row)
    {
        if (ReferenceEquals(_highlightedDropRow, row)) return;
        ClearDropRowHighlight();
        if (row is not null)
        {
            row.BorderBrush = (Brush)Application.Current.Resources["BrushAccentPrimary"];
            row.BorderThickness = new Thickness(1);
            _highlightedDropRow = row;
        }
    }

    private void ClearDropRowHighlight()
    {
        if (_highlightedDropRow is not null)
        {
            _highlightedDropRow.ClearValue(BorderBrushProperty);
            _highlightedDropRow.ClearValue(BorderThicknessProperty);
            _highlightedDropRow = null;
        }
    }

    private void AttachFolderDropTarget(Button btn, string targetFolder)
    {
        btn.AllowDrop = true;
        btn.DragOver += (_, e) =>
        {
            HandleFolderDragOver(e, targetFolder);
            if (e.Effects != DragDropEffects.None)
            {
                btn.BorderBrush = (Brush)Application.Current.Resources["BrushAccentPrimary"];
                btn.BorderThickness = new Thickness(1);
            }
        };
        btn.DragLeave += (_, _) =>
        {
            btn.BorderThickness = new Thickness(0);
        };
        btn.Drop += (_, e) =>
        {
            btn.BorderThickness = new Thickness(0);
            HandleFolderDrop(e, targetFolder);
        };
    }

    private static (bool IsCopy, DragDropEffects Effect) ResolveDropOperation(DragEventArgs e, string[] paths, string destDir)
    {
        if (paths.Length == 0 || !Directory.Exists(destDir))
            return (false, DragDropEffects.None);

        bool ctrl = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;
        bool shift = (e.KeyStates & DragDropKeyStates.ShiftKey) != 0;
        bool isCopy = ctrl || (!shift && !ExplorerTransferHelper.IsSameVolume(paths[0], destDir));

        if (!ExplorerTransferHelper.CanDropPathsIntoFolder(paths, destDir, isCopy))
            return (isCopy, DragDropEffects.None);

        var effect = isCopy ? DragDropEffects.Copy : DragDropEffects.Move;
        if ((e.AllowedEffects & effect) == 0)
            effect = (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;

        return (effect == DragDropEffects.Copy, effect);
    }

    private void HandleFolderDragOver(DragEventArgs e, string destDir)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        var (_, effect) = ResolveDropOperation(e, paths, destDir);
        e.Effects = effect;
        e.Handled = true;
    }

    private void HandleFolderDrop(DragEventArgs e, string destDir)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;

        var (isCopy, effect) = ResolveDropOperation(e, paths, destDir);
        e.Effects = effect;
        e.Handled = true;
        if (effect == DragDropEffects.None) return;

        ExecuteFileDropTransfer(paths, destDir, move: !isCopy);
    }

    private TransferSummary ExecuteFileDropTransfer(string[] sourcePaths, string destDir, bool move, bool selectResults = false)
    {
        TransferSummary summary;
        using (SuppressWatcher())
        {
            summary = ExplorerTransferHelper.TransferPaths(sourcePaths, destDir, move);
            if (move && _db is not null)
            {
                foreach (var item in summary.Transferred)
                    _db.MigrateItemTagPath(item.SourcePath, item.TargetPath);
            }
        }

        if (summary.Transferred.Count > 0 && ActiveTab is not null)
        {
            var verbLower = move ? "Move" : "Copy";
            var label = summary.Transferred.Count == 1
                ? $"{verbLower} '{Path.GetFileName(summary.Transferred[0].TargetPath)}'"
                : $"{verbLower} {summary.Transferred.Count} items";
            ActiveTab.PushUndo(new ExplorerUndoRecord(
                move ? ExplorerUndoKind.Move : ExplorerUndoKind.Copy,
                label,
                summary.Transferred));
        }

        RefreshCurrentFolder();
        RefreshOtherPane?.Invoke();

        if (selectResults && summary.Transferred.Count > 0 &&
            destDir.TrimEnd('\\').Equals(CurrentDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            SelectPathsInView(summary.Transferred.Select(t => t.TargetPath));
        }

        var verb = move ? "Moved" : "Copied";
        var destLeaf = Path.GetFileName(destDir.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf : destDir;
        if (summary.Succeeded > 0)
            TxtSyncHint.Text = $"☆ {verb} {summary.Succeeded} item(s) → {destLeaf}  (Ctrl+Z to undo)";

        if (summary.Errors.Count > 0)
        {
            MessageBox.Show(
                string.Join("\n", summary.Errors.Take(8)),
                $"Møthership Ω Explorer — {verb} Notice",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        return summary;
    }

    // ------------------------------------------------------------------
    // PHASE 1: NEW FOLDER / FILES, RENAME, NATIVE CLIPBOARD, UNDO & DELETE
    // ------------------------------------------------------------------
    private void BtnNewMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = BtnNewMenu,
            Placement = PlacementMode.Bottom,
        };
        foreach (var item in BuildNewMenuItems())
            menu.Items.Add(item);
        menu.IsOpen = true;
    }

    private List<Control> BuildNewMenuItems()
    {
        var list = new List<Control>();

        void Add(string header, Action action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => action();
            list.Add(mi);
        }

        Add("📁 New Folder  (Ctrl+Shift+N)", PromptCreateNewFolder);
        list.Add(new Separator());
        Add("📄 Text Document (.txt)", () => PromptCreateNewFile("New Document.txt", "Text Document"));
        Add("📝 Markdown Note (.md)", () => PromptCreateNewFile("New Note.md", "Markdown Note"));
        Add("{} JSON File (.json)", () => PromptCreateNewFile("data.json", "JSON File"));
        Add("⚡ PowerShell Script (.ps1)", () => PromptCreateNewFile("script.ps1", "PowerShell Script"));
        Add("🐍 Python Script (.py)", () => PromptCreateNewFile("script.py", "Python Script"));
        Add("🌐 HTML File (.html)", () => PromptCreateNewFile("index.html", "HTML File"));
        list.Add(new Separator());
        Add("✨ Custom File...", () => PromptCreateNewFile("untitled.txt", "Custom File"));
        return list;
    }

    private void PromptCreateNewFolder()
    {
        if (!Directory.Exists(CurrentDirectory)) return;
        var suggested = Path.GetFileName(ExplorerFileOps.MakeUniquePath(CurrentDirectory, "New Folder", isDirectory: true));
        var dlg = new ExplorerPromptDialog(
            title: "📁 New Folder",
            subtitle: Path.GetFileName(CurrentDirectory.TrimEnd('\\')),
            initialValue: suggested,
            directory: CurrentDirectory,
            confirmLabel: "Create",
            isDirectory: true)
        {
            Owner = Window.GetWindow(this),
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            string created;
            using (SuppressWatcher())
                created = ExplorerFileOps.CreateNewFolder(CurrentDirectory, dlg.EnteredName);

            ActiveTab?.PushUndo(new ExplorerUndoRecord(
                ExplorerUndoKind.Create,
                $"Create '{Path.GetFileName(created)}'",
                [new ExplorerUndoItem("", created, IsDirectory: true)]));

            RefreshCurrentFolder();
            SelectPathsInView([created]);
            TxtSyncHint.Text = $"☆ Created folder '{Path.GetFileName(created)}'  (Ctrl+Z to undo)";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not create folder:\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PromptCreateNewFile(string defaultName, string kindLabel)
    {
        if (!Directory.Exists(CurrentDirectory)) return;
        var suggested = Path.GetFileName(ExplorerFileOps.MakeUniquePath(CurrentDirectory, defaultName, isDirectory: false));
        var dlg = new ExplorerPromptDialog(
            title: $"✨ New {kindLabel}",
            subtitle: Path.GetFileName(CurrentDirectory.TrimEnd('\\')),
            initialValue: suggested,
            directory: CurrentDirectory,
            confirmLabel: "Create",
            isDirectory: false,
            showOpenInForge: true,
            defaultOpenInForge: _lastOpenNewInForge)
        {
            Owner = Window.GetWindow(this),
        };

        if (dlg.ShowDialog() != true) return;
        _lastOpenNewInForge = dlg.OpenInForgeAfterCreate;

        try
        {
            string created;
            using (SuppressWatcher())
                created = ExplorerFileOps.CreateNewFile(CurrentDirectory, dlg.EnteredName);

            ActiveTab?.PushUndo(new ExplorerUndoRecord(
                ExplorerUndoKind.Create,
                $"Create '{Path.GetFileName(created)}'",
                [new ExplorerUndoItem("", created, IsDirectory: false)]));

            RefreshCurrentFolder();
            SelectPathsInView([created]);
            TxtSyncHint.Text = $"☆ Created '{Path.GetFileName(created)}'  (Ctrl+Z to undo)";

            if (dlg.OpenInForgeAfterCreate)
                OpenInEditorRequested?.Invoke(this, created);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not create file:\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PromptRenameSelected()
    {
        var entry = GetPrimarySelectedEntry();
        if (entry is null) return;
        var parent = Path.GetDirectoryName(entry.FullPath) ?? CurrentDirectory;

        var dlg = new ExplorerPromptDialog(
            title: entry.IsDirectory ? "✎ Rename Folder" : "✎ Rename File",
            subtitle: "F2",
            initialValue: entry.Name,
            directory: parent,
            confirmLabel: "Rename",
            originalName: entry.Name,
            isDirectory: entry.IsDirectory)
        {
            Owner = Window.GetWindow(this),
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            string renamed;
            using (SuppressWatcher())
                renamed = ExplorerFileOps.RenameEntry(entry.FullPath, dlg.EnteredName, _db);

            if (!string.Equals(entry.FullPath, renamed, StringComparison.Ordinal))
            {
                ActiveTab?.PushUndo(new ExplorerUndoRecord(
                    ExplorerUndoKind.Rename,
                    $"Rename '{Path.GetFileName(renamed)}'",
                    [new ExplorerUndoItem(entry.FullPath, renamed, entry.IsDirectory)]));
            }

            RefreshCurrentFolder();
            SelectPathsInView([renamed]);
            TxtSyncHint.Text = $"☆ Renamed → '{Path.GetFileName(renamed)}'  (Ctrl+Z to undo)";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not rename '{entry.Name}':\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CopySelectedToClipboard(bool isCut)
    {
        var selected = GetSelectedEntries();
        if (selected.Count == 0) return;

        var paths = selected.Select(s => s.FullPath).ToArray();
        if (!ExplorerFileOps.SetWindowsClipboardFiles(paths, isCut)) return;

        _cutPaths.Clear();
        if (isCut)
        {
            foreach (var p in paths) _cutPaths.Add(p);
        }
        if (ActiveTab is not null)
            ApplyCutVisuals(ActiveTab.AllEntries);

        TxtSyncHint.Text = isCut
            ? $"✂ Cut {paths.Length} item(s) — Ctrl+V to move (Esc to cancel)"
            : $"📄 Copied {paths.Length} item(s) to Windows clipboard";
    }

    private void PasteFromClipboard(string? targetDir = null)
    {
        var dest = targetDir ?? CurrentDirectory;
        if (string.IsNullOrWhiteSpace(dest) || !Directory.Exists(dest)) return;

        var (paths, isCut) = ExplorerFileOps.GetWindowsClipboardFiles();
        if (paths.Length == 0) return;

        var summary = ExecuteFileDropTransfer(paths, dest, move: isCut, selectResults: true);
        if (isCut && summary.Succeeded > 0)
        {
            _cutPaths.Clear();
            ExplorerFileOps.ClearWindowsClipboard();
            if (ActiveTab is not null)
                ApplyCutVisuals(ActiveTab.AllEntries);
        }
    }

    private void DuplicateSelected()
    {
        var selected = GetSelectedEntries();
        if (selected.Count == 0) return;
        ExecuteFileDropTransfer(selected.Select(s => s.FullPath).ToArray(), CurrentDirectory, move: false, selectResults: true);
    }

    private void CopySelectedAsQuotedPath()
    {
        var selected = GetSelectedEntries();
        var paths = selected.Count > 0
            ? selected.Select(s => $"\"{s.FullPath}\"")
            : [$"\"{CurrentDirectory}\""];
        Clipboard.SetText(string.Join(Environment.NewLine, paths));
        TxtSyncHint.Text = $"☆ Copied {(selected.Count > 0 ? selected.Count : 1)} quoted path(s)";
    }

    private void PermanentDeleteSelected(List<ExplorerEntry> entries)
    {
        if (entries.Count == 0) return;
        var label = entries.Count == 1 ? $"'{entries[0].Name}'" : $"{entries.Count} items";
        var ans = MessageBox.Show(
            $"PERMANENTLY delete {label}?\n\nThis bypasses the Windows Recycle Bin and cannot be undone.",
            "Møthership Ω Explorer — Permanent Delete",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (ans != MessageBoxResult.Yes) return;

        (int deleted, List<string> errors) result;
        using (SuppressWatcher())
            result = ExplorerFileOps.PermanentDelete(entries.Select(x => x.FullPath));

        RefreshCurrentFolder();
        RefreshOtherPane?.Invoke();

        if (result.deleted > 0)
            TxtSyncHint.Text = $"⚠ Permanently deleted {result.deleted} item(s)";
        if (result.errors.Count > 0)
            MessageBox.Show(string.Join("\n", result.errors.Take(8)), "Permanent Delete Notice", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void UndoLastAction()
    {
        var tab = ActiveTab;
        if (tab is null || tab.UndoStack.Count == 0) return;

        var rec = tab.UndoStack.Pop();
        (bool ok, string msg, List<string> selectPaths) res;
        using (SuppressWatcher())
            res = ExplorerFileOps.ExecuteUndo(rec, _db);

        RefreshCurrentFolder();
        RefreshOtherPane?.Invoke();
        if (res.selectPaths.Count > 0)
            SelectPathsInView(res.selectPaths);

        TxtSyncHint.Text = res.ok ? $"↶ {res.msg}" : $"⚠ {res.msg}";
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match) return match;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private nint GetOwnerHwnd()
    {
        var win = Window.GetWindow(this);
        return win is not null ? new WindowInteropHelper(win).Handle : 0;
    }

    private void DeleteSelectedToRecycleBin(List<ExplorerEntry> entries)
    {
        if (entries.Count == 0) return;
        var label = entries.Count == 1 ? $"'{entries[0].Name}'" : $"{entries.Count} items";
        var ans = MessageBox.Show($"Send {label} to the Windows Recycle Bin?", "Møthership Ω Explorer", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ans != MessageBoxResult.Yes) return;

        using (SuppressWatcher())
        {
            if (ShellInteropService.SendToRecycleBin(entries.Select(x => x.FullPath), GetOwnerHwnd(), confirm: false))
                RefreshCurrentFolder();
        }
    }

    private static void OpenInVsCode(string path)
    {
        var codeExe = PowerShellRouter.FindExecutable("code.cmd", "code.exe", "code");
        if (codeExe is null)
        {
            MessageBox.Show("VS Code CLI ('code') was not found in PATH.", "Møthership Ω", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Process.Start(new ProcessStartInfo(codeExe, $"\"{path}\"") { UseShellExecute = true });
    }

    private void UserControl_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        PaneActivated?.Invoke(this, EventArgs.Empty);

        // Mouse Side Buttons (XButton1 = Back, XButton2 = Forward)
        if (e.ChangedButton == MouseButton.XButton1)
        {
            GoBack();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.XButton2)
        {
            GoForward();
            e.Handled = true;
            return;
        }

        // Middle-click a folder row or grid tile -> Open in New Tab
        if (e.ChangedButton == MouseButton.Middle)
        {
            if (FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext is ExplorerEntry { IsDirectory: true } dirEntry &&
                Directory.Exists(dirEntry.FullPath))
            {
                OpenNewTab(dirEntry.FullPath);
                e.Handled = true;
            }
        }
    }

    private void UserControl_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (PathEditBox.IsFocused || FilterBox.IsFocused || FolderNoteBox.IsFocused)
            return;
        if (_viewMode == ExplorerViewMode.Columns)
            return;
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
            return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
            return;

        // Keep bare Spacebar for Quick-Peek unless mid-word
        var now = DateTime.UtcNow;
        bool expired = (now - _typeAheadLastUtc).TotalMilliseconds > 900;
        if (expired) _typeAheadBuffer = "";
        if (e.Text == " " && _typeAheadBuffer.Length == 0)
            return;

        _typeAheadLastUtc = now;

        var items = ActiveFileControl.ItemsSource as IReadOnlyList<ExplorerEntry>;
        if (items is null || items.Count == 0) return;

        // Pressing the same single letter repeatedly cycles through matches (Windows Explorer behavior)
        bool cycleSameLetter = _typeAheadBuffer.Length == 1 &&
                               _typeAheadBuffer.Equals(e.Text, StringComparison.OrdinalIgnoreCase);

        ExplorerEntry? match = null;
        if (cycleSameLetter)
        {
            var matches = items.Where(x => x.Name.StartsWith(_typeAheadBuffer, StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 0)
            {
                var current = GetPrimarySelectedEntry();
                int curIdx = current is not null ? matches.IndexOf(current) : -1;
                match = matches[(curIdx + 1) % matches.Count];
            }
        }
        else
        {
            _typeAheadBuffer += e.Text;
            match = items.FirstOrDefault(x => x.Name.StartsWith(_typeAheadBuffer, StringComparison.OrdinalIgnoreCase));
        }

        if (match is not null)
        {
            ActiveFileControl.SelectedItems.Clear();
            ActiveFileControl.SelectedItem = match;
            ActiveFileControl.ScrollIntoView(match);
            TxtSyncHint.Text = $"🔎 Jump: {_typeAheadBuffer}";
            e.Handled = true;
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PathEditBox.IsFocused || FilterBox.IsFocused || FolderNoteBox.IsFocused)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Space && mods == ModifierKeys.None)
        {
            if (GetPrimarySelectedEntry() is { IsDirectory: false } peekEntry && File.Exists(peekEntry.FullPath))
            {
                QuickPeekRequested?.Invoke(this, peekEntry.FullPath);
                e.Handled = true;
                return;
            }
        }
        else if (key == Key.Left && mods == ModifierKeys.Alt) { GoBack(); e.Handled = true; }
        else if (key == Key.Right && mods == ModifierKeys.Alt) { GoForward(); e.Handled = true; }
        else if (key == Key.Up && mods == ModifierKeys.Alt) { GoUp(); e.Handled = true; }
        else if (key == Key.D && mods == ModifierKeys.Alt) { EnterPathEditMode(); e.Handled = true; }
        else if (key == Key.Enter && mods == ModifierKeys.Alt)
        {
            var path = GetPrimarySelectedEntry()?.FullPath ?? CurrentDirectory;
            ShellInteropService.ShowPropertiesDialog(path, GetOwnerHwnd());
            e.Handled = true;
        }
        else if (key == Key.A && mods == ModifierKeys.Control)
        {
            ActiveFileControl.SelectAll();
            UpdateStatusFooter();
            e.Handled = true;
        }
        else if (key == Key.W && mods == ModifierKeys.Control && _tabs.Count > 1)
        {
            CloseTab(_activeTabIndex);
            e.Handled = true;
        }
        else if (key == Key.Tab && mods == ModifierKeys.Control && _tabs.Count > 1)
        {
            SwitchToTab((_activeTabIndex + 1) % _tabs.Count);
            e.Handled = true;
        }
        else if (key == Key.Tab && mods == (ModifierKeys.Control | ModifierKeys.Shift) && _tabs.Count > 1)
        {
            SwitchToTab((_activeTabIndex - 1 + _tabs.Count) % _tabs.Count);
            e.Handled = true;
        }
        else if (key == Key.F2 && mods == ModifierKeys.None) { PromptRenameSelected(); e.Handled = true; }
        else if (key == Key.R && mods == (ModifierKeys.Control | ModifierKeys.Shift)) { PromptBatchRenameSelected(); e.Handled = true; }
        else if (key == Key.H && mods == ModifierKeys.Control) { ToggleShowHidden(); e.Handled = true; }
        else if ((key == Key.D0 || key == Key.NumPad0) && mods == ModifierKeys.Control) { ResetZoom(); e.Handled = true; }
        else if (key == Key.N && mods == (ModifierKeys.Control | ModifierKeys.Shift)) { PromptCreateNewFolder(); e.Handled = true; }
        else if (key == Key.C && mods == ModifierKeys.Control) { CopySelectedToClipboard(isCut: false); e.Handled = true; }
        else if (key == Key.X && mods == ModifierKeys.Control) { CopySelectedToClipboard(isCut: true); e.Handled = true; }
        else if (key == Key.V && mods == ModifierKeys.Control) { PasteFromClipboard(); e.Handled = true; }
        else if (key == Key.D && mods == ModifierKeys.Control) { DuplicateSelected(); e.Handled = true; }
        else if (key == Key.C && mods == (ModifierKeys.Control | ModifierKeys.Shift)) { CopySelectedAsQuotedPath(); e.Handled = true; }
        else if (key == Key.Z && mods == ModifierKeys.Control) { UndoLastAction(); e.Handled = true; }
        else if (key == Key.Escape && _cutPaths.Count > 0)
        {
            _cutPaths.Clear();
            if (ActiveTab is not null) ApplyCutVisuals(ActiveTab.AllEntries);
            TxtSyncHint.Text = "Cut cancelled";
            e.Handled = true;
        }
        else if (key == Key.Enter && mods == ModifierKeys.None) { OpenSelectedEntry(); e.Handled = true; }
        else if (key == Key.Back && mods == ModifierKeys.None) { GoUp(); e.Handled = true; }
        else if (key == Key.F5) { RefreshCurrentFolder(); e.Handled = true; }
        else if (key == Key.Delete && mods == ModifierKeys.Shift)
        {
            var selected = GetSelectedEntries();
            if (selected.Count > 0) PermanentDeleteSelected(selected);
            e.Handled = true;
        }
        else if (key == Key.Delete && mods == ModifierKeys.None)
        {
            var selected = GetSelectedEntries();
            if (selected.Count > 0) DeleteSelectedToRecycleBin(selected);
            e.Handled = true;
        }
        else if (key == Key.L && mods == ModifierKeys.Control) { EnterPathEditMode(); e.Handled = true; }
        else if (key == Key.T && mods == ModifierKeys.Control) { OpenNewTab(CurrentDirectory); e.Handled = true; }
        else if (key == Key.T && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            SyncActiveTerminalRequested?.Invoke(this, CurrentDirectory);
            e.Handled = true;
        }
    }

    private void SwitchToTab(int idx)
    {
        if (idx < 0 || idx >= _tabs.Count) return;
        _activeTabIndex = idx;
        _suppressFilterEvent = true;
        FilterBox.Text = _tabs[idx].FilterText;
        _suppressFilterEvent = false;
        RenderActiveTab();
        RestartWatcher(_tabs[idx].CurrentPath);
        CurrentDirectoryChanged?.Invoke(this, _tabs[idx].CurrentPath);
    }

    private void GoBack()
    {
        var tab = ActiveTab;
        if (tab is null || tab.BackStack.Count == 0) return;
        tab.ForwardStack.Push(tab.CurrentPath);
        NavigateCurrentTab(tab.BackStack.Pop(), pushHistory: false);
    }

    private void GoForward()
    {
        var tab = ActiveTab;
        if (tab is null || tab.ForwardStack.Count == 0) return;
        tab.BackStack.Push(tab.CurrentPath);
        NavigateCurrentTab(tab.ForwardStack.Pop(), pushHistory: false);
    }

    private void GoUp()
    {
        var parent = Directory.GetParent(CurrentDirectory);
        if (parent is not null)
            NavigateCurrentTab(parent.FullName, pushHistory: true);
    }

    private void EnterPathEditMode()
    {
        BreadcrumbContainer.Visibility = Visibility.Collapsed;
        PathEditBox.Text = CurrentDirectory;
        PathEditBox.Visibility = Visibility.Visible;
        PathEditBox.Focus();
        PathEditBox.SelectAll();
    }

    private void ExitPathEditMode()
    {
        PathEditBox.Visibility = Visibility.Collapsed;
        BreadcrumbContainer.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------
    // PHASE 2: VIEW MODES, CTRL+WHEEL SMOOTH ZOOM, SORT, HIDDEN, ZIP & SIZE
    // ------------------------------------------------------------------
    private void SetViewMode(ExplorerViewMode mode, bool persist = true)
    {
        _viewMode = mode;
        FileListView.Visibility = mode == ExplorerViewMode.List ? Visibility.Visible : Visibility.Collapsed;
        FileGridView.Visibility = mode == ExplorerViewMode.Grid ? Visibility.Visible : Visibility.Collapsed;
        MillerScroller.Visibility = mode == ExplorerViewMode.Columns ? Visibility.Visible : Visibility.Collapsed;

        BtnViewList.Style = (Style)Resources[mode == ExplorerViewMode.List ? "SyncBtn" : "ExBtn"];
        BtnViewGrid.Style = (Style)Resources[mode == ExplorerViewMode.Grid ? "SyncBtn" : "ExBtn"];
        BtnViewMiller.Style = (Style)Resources[mode == ExplorerViewMode.Columns ? "SyncBtn" : "ExBtn"];

        ApplyZoomProperties();

        if (mode == ExplorerViewMode.Grid && FileGridView.ItemsSource is List<ExplorerEntry> list)
            PopulateGridVisualsAsync(list);
        else if (mode == ExplorerViewMode.Columns && ActiveTab is not null)
            RenderMillerColumns(ActiveTab.CurrentPath);

        if (persist)
            _db?.SetSetting("explorer_view_mode", mode.ToString());
    }

    private void ApplyZoomProperties()
    {
        double listScale = ListZoomSteps[_listZoomIndex];
        ListIconSize = Math.Round(16.0 * listScale);
        ListFontSize = Math.Round(12.0 * listScale, 1);

        double tile = GridTileSteps[_gridZoomIndex];
        GridTileWidth = tile;
        GridThumbSize = Math.Round(tile * 0.62);
        GridFontSize = tile <= 90 ? 10.5 : (tile >= 180 ? 12.5 : 11.5);

        TxtZoomBadge.Text = _viewMode switch
        {
            ExplorerViewMode.Grid => $"Grid {(int)tile}px",
            ExplorerViewMode.Columns => "Columns",
            _ => $"List {(int)Math.Round(listScale * 100)}%",
        };
    }

    private void FileWorkspace_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || _viewMode == ExplorerViewMode.Columns)
            return;

        e.Handled = true;
        int dir = e.Delta > 0 ? 1 : -1;

        if (_viewMode == ExplorerViewMode.List)
        {
            int next = _listZoomIndex + dir;
            if (next >= ListZoomSteps.Length)
            {
                // Seamless Windows Explorer transition from max List zoom up into Grid View!
                _gridZoomIndex = 1; // 102px
                SetViewMode(ExplorerViewMode.Grid);
            }
            else if (next >= 0)
            {
                _listZoomIndex = next;
                ApplyZoomProperties();
                _db?.SetSetting("explorer_list_zoom_idx", _listZoomIndex.ToString());
            }
        }
        else if (_viewMode == ExplorerViewMode.Grid)
        {
            int next = _gridZoomIndex + dir;
            if (next < 0)
            {
                // Seamless Windows Explorer transition from smallest Grid down into List View!
                _listZoomIndex = 1; // 100%
                SetViewMode(ExplorerViewMode.List);
            }
            else if (next < GridTileSteps.Length)
            {
                _gridZoomIndex = next;
                ApplyZoomProperties();
                _db?.SetSetting("explorer_grid_zoom_idx", _gridZoomIndex.ToString());
            }
        }
    }

    private void ResetZoom()
    {
        _listZoomIndex = 1;
        _gridZoomIndex = 2;
        ApplyZoomProperties();
        _db?.SetSetting("explorer_list_zoom_idx", "1");
        _db?.SetSetting("explorer_grid_zoom_idx", "2");
        TxtSyncHint.Text = $"Zoom reset ({TxtZoomBadge.Text})";
    }

    private void FileListView_ColumnHeaderClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader header || header.Tag is not string colTag)
            return;
        if (Enum.TryParse<ExplorerSortColumn>(colTag, true, out var col))
            SetSortColumn(col);
    }

    private void SetSortColumn(ExplorerSortColumn col)
    {
        if (_sortColumn == col)
            _sortAscending = !_sortAscending;
        else
        {
            _sortColumn = col;
            _sortAscending = col != ExplorerSortColumn.Modified && col != ExplorerSortColumn.Size;
        }

        UpdateColumnSortHeaders();
        ApplyFilter();
    }

    private void UpdateColumnSortHeaders()
    {
        string arrow = _sortAscending ? " ▲" : " ▼";
        if (ColName.Header is GridViewColumnHeader hName) hName.Content = "Name" + (_sortColumn == ExplorerSortColumn.Name ? arrow : "");
        if (ColType.Header is GridViewColumnHeader hType) hType.Content = "Type" + (_sortColumn == ExplorerSortColumn.Type ? arrow : "");
        if (ColSize.Header is GridViewColumnHeader hSize) hSize.Content = "Size" + (_sortColumn == ExplorerSortColumn.Size ? arrow : "");
        if (ColModified.Header is GridViewColumnHeader hMod) hMod.Content = "Modified" + (_sortColumn == ExplorerSortColumn.Modified ? arrow : "");
    }

    private void BtnHiddenToggle_Click(object sender, RoutedEventArgs e) => ToggleShowHidden();

    private void ToggleShowHidden()
    {
        _showHidden = !_showHidden;
        _db?.SetSetting("explorer_show_hidden", _showHidden ? "true" : "false");
        UpdateHiddenToggleButton();
        RefreshCurrentFolder();
        TxtSyncHint.Text = _showHidden ? "👁 Showing hidden files & folders" : "Hidden files & folders concealed";
    }

    private async Task CompressSelectedToZipAsync(List<ExplorerEntry> entries)
    {
        if (entries.Count == 0 || !Directory.Exists(CurrentDirectory)) return;
        TxtSyncHint.Text = $"📦 Compressing {entries.Count} item(s) to ZIP...";
        try
        {
            string zipPath;
            using (SuppressWatcher())
                zipPath = await ExplorerFileOps.CompressToZipAsync(entries.Select(x => x.FullPath), CurrentDirectory);

            RefreshCurrentFolder();
            SelectPathsInView([zipPath]);
            TxtSyncHint.Text = $"📦 Created '{Path.GetFileName(zipPath)}'";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"ZIP compression failed:\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task ExtractZipEntryAsync(string zipPath, bool createSubfolder)
    {
        if (!File.Exists(zipPath) || !Directory.Exists(CurrentDirectory)) return;
        TxtSyncHint.Text = $"📂 Extracting '{Path.GetFileName(zipPath)}'...";
        try
        {
            (string dest, int count) res;
            using (SuppressWatcher())
                res = await ExplorerFileOps.ExtractZipAsync(zipPath, CurrentDirectory, createSubfolder);

            RefreshCurrentFolder();
            if (createSubfolder)
                SelectPathsInView([res.dest]);
            TxtSyncHint.Text = $"📂 Extracted {res.count} file(s) → {Path.GetFileName(res.dest.TrimEnd('\\'))}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"ZIP extraction failed:\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void BtnCalcFolderSize_Click(object sender, RoutedEventArgs e)
    {
        var folder = _previewedFolderPath;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;

        CancelFolderSizeCalc();
        var cts = new CancellationTokenSource();
        _folderSizeCts = cts;
        BtnCalcFolderSize.IsEnabled = false;
        BtnCalcFolderSize.Content = "Scanning...";
        try
        {
            var (bytes, files, folders) = await ExplorerFileOps.ComputeFolderSizeAsync(folder, cts.Token);
            if (!cts.IsCancellationRequested && _previewedFolderPath == folder)
            {
                TxtPreviewMeta.Text = $"Folder  •  Total Size: {ExplorerService.FormatSize(bytes)}\nContains: {files:N0} file(s), {folders:N0} subfolder(s)\nPath: {folder}";
            }
        }
        catch (OperationCanceledException) { }
        catch { }
        finally
        {
            BtnCalcFolderSize.Content = "Calc Size";
            BtnCalcFolderSize.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------
    // v1.6 PHASE 1: BATCH RENAMER & ASYNC SHA-256 / MD5 VERIFIER
    // ------------------------------------------------------------------
    private void PromptBatchRenameSelected()
    {
        var selected = GetSelectedEntries();
        if (selected.Count == 0 && ActiveFileControl.ItemsSource is IEnumerable<ExplorerEntry> all)
            selected = all.ToList();
        if (selected.Count == 0) return;

        var dlg = new ExplorerBatchRenameDialog(selected) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;

        (List<ExplorerUndoItem> applied, List<string> errors) res;
        using (SuppressWatcher())
            res = ExplorerFileOps.ApplyBatchRename(dlg.CurrentPlan, _db);

        if (res.applied.Count > 0)
        {
            ActiveTab?.PushUndo(new ExplorerUndoRecord(
                ExplorerUndoKind.Rename,
                $"Batch Rename ({res.applied.Count} items)",
                res.applied));
            RefreshCurrentFolder();
            SelectPathsInView(res.applied.Select(a => a.TargetPath));
            TxtSyncHint.Text = $"✎ Batch renamed {res.applied.Count} item(s)  (Ctrl+Z to undo)";
        }

        if (res.errors.Count > 0)
        {
            MessageBox.Show(
                string.Join("\n", res.errors.Take(10)),
                "Batch Rename Notice",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private async Task CopyFileHashAsync(string filePath, bool sha256)
    {
        TxtSyncHint.Text = $"# Computing {(sha256 ? "SHA-256" : "MD5")} for '{Path.GetFileName(filePath)}'...";
        try
        {
            var res = await ExplorerFileOps.ComputeChecksumsAsync(filePath);
            var hex = sha256 ? res.Sha256 : res.Md5;
            Clipboard.SetText(hex);
            TxtSyncHint.Text = $"# Copied {(sha256 ? "SHA-256" : "MD5")}: {hex[..Math.Min(16, hex.Length)]}…";
        }
        catch (Exception ex)
        {
            TxtSyncHint.Text = $"⚠ Hash error: {ex.Message}";
        }
    }

    private void BtnCalcHash_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_previewedFilePath))
            _ = RunPreviewHashAsync(_previewedFilePath);
    }

    private async Task RunPreviewHashAsync(string filePath)
    {
        if (!File.Exists(filePath)) return;
        if (!_previewVisible) SetChromeVisibility(_sidebarVisible, showPreview: true);

        CancelHashCalc();
        var cts = new CancellationTokenSource();
        _hashCts = cts;

        HashVerifierBox.Visibility = Visibility.Visible;
        TxtHashValues.Text = "Computing SHA-256 & MD5...";
        TxtHashMatchStatus.Visibility = Visibility.Collapsed;
        BtnCalcHash.IsEnabled = false;

        try
        {
            var res = await ExplorerFileOps.ComputeChecksumsAsync(filePath, cts.Token);
            if (cts.IsCancellationRequested) return;
            _lastChecksum = res;
            TxtHashValues.Text = $"SHA-256:\n{res.Sha256}\nMD5:\n{res.Md5}";
            EvaluateExpectedHashMatch();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            TxtHashValues.Text = $"Error: {ex.Message}";
        }
        finally
        {
            BtnCalcHash.IsEnabled = true;
        }
    }

    private void TxtExpectedHash_TextChanged(object sender, TextChangedEventArgs e) => EvaluateExpectedHashMatch();

    private void EvaluateExpectedHashMatch()
    {
        var expected = TxtExpectedHash.Text.Trim().Replace(" ", "").Replace("-", "").ToLowerInvariant();
        if (string.IsNullOrEmpty(expected) || _lastChecksum is null)
        {
            TxtHashMatchStatus.Visibility = Visibility.Collapsed;
            return;
        }

        if (expected == _lastChecksum.Sha256)
        {
            TxtHashMatchStatus.Text = "✓ SHA-256 EXACT MATCH";
            TxtHashMatchStatus.Foreground = (Brush)Application.Current.Resources["BrushSuccess"];
        }
        else if (expected == _lastChecksum.Md5)
        {
            TxtHashMatchStatus.Text = "✓ MD5 EXACT MATCH";
            TxtHashMatchStatus.Foreground = (Brush)Application.Current.Resources["BrushSuccess"];
        }
        else
        {
            TxtHashMatchStatus.Text = "✕ HASH MISMATCH";
            TxtHashMatchStatus.Foreground = (Brush)Application.Current.Resources["BrushDanger"];
        }
        TxtHashMatchStatus.Visibility = Visibility.Visible;
    }

    private void BtnViewList_Click(object sender, RoutedEventArgs e) => SetViewMode(ExplorerViewMode.List);
    private void BtnViewGrid_Click(object sender, RoutedEventArgs e) => SetViewMode(ExplorerViewMode.Grid);
    private void BtnViewMiller_Click(object sender, RoutedEventArgs e) => SetViewMode(ExplorerViewMode.Columns);

    private void BtnTagFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is null) return;
        ActiveTab.TaggedOnly = !ActiveTab.TaggedOnly;
        UpdateTagFilterButton(ActiveTab.TaggedOnly);
        ApplyFilter();
    }

    private void BtnNewTab_Click(object sender, RoutedEventArgs e) => OpenNewTab(CurrentDirectory);
    private void BtnBack_Click(object sender, RoutedEventArgs e) => GoBack();
    private void BtnForward_Click(object sender, RoutedEventArgs e) => GoForward();
    private void BtnUp_Click(object sender, RoutedEventArgs e) => GoUp();
    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshCurrentFolder();
    private void BtnEditPath_Click(object sender, RoutedEventArgs e) => EnterPathEditMode();
    private void BtnSyncTerminal_Click(object sender, RoutedEventArgs e) => SyncActiveTerminalRequested?.Invoke(this, CurrentDirectory);

    private void BtnTogglePreview_Click(object sender, RoutedEventArgs e)
    {
        SetChromeVisibility(_sidebarVisible, !_previewVisible);
    }

    private void PathEditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var raw = PathEditBox.Text.Trim();
            ExitPathEditMode();

            if (raw.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) &&
                !raw.Equals("shell:startup", StringComparison.OrdinalIgnoreCase))
            {
                try { Process.Start(new ProcessStartInfo("explorer.exe", raw) { UseShellExecute = true }); } catch { }
                e.Handled = true;
                return;
            }

            var expanded = ExplorerFileOps.ExpandUserPath(raw);
            if (Directory.Exists(expanded))
            {
                NavigateCurrentTab(expanded, pushHistory: true);
            }
            else if (File.Exists(expanded))
            {
                var parent = Path.GetDirectoryName(expanded);
                if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                {
                    NavigateCurrentTab(parent, pushHistory: true);
                    SelectPathsInView([expanded]);
                }
            }
            else if (!string.IsNullOrWhiteSpace(expanded))
            {
                TxtSyncHint.Text = $"⚠ Path not found: {expanded}";
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            ExitPathEditMode();
            e.Handled = true;
        }
    }

    private void PathEditBox_LostFocus(object sender, RoutedEventArgs e) => ExitPathEditMode();

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFilterEvent || ActiveTab is null) return;
        ActiveTab.FilterText = FilterBox.Text;
        ApplyFilter();
    }

    private void BtnCopySelectedPath_Click(object sender, RoutedEventArgs e)
    {
        var path = GetPrimarySelectedEntry()?.FullPath ?? CurrentDirectory;
        Clipboard.SetText(path);
    }

    private void BtnSelectedProperties_Click(object sender, RoutedEventArgs e)
    {
        var path = GetPrimarySelectedEntry()?.FullPath ?? CurrentDirectory;
        ShellInteropService.ShowPropertiesDialog(path, GetOwnerHwnd());
    }
}
