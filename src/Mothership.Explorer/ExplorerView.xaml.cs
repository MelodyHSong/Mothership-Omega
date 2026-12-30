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
    private readonly List<ExplorerTabState> _tabs = [];
    private int _activeTabIndex = -1;
    private bool _previewVisible = true;
    private bool _sidebarVisible = true;
    private bool _millerMode;
    private bool _suppressFilterEvent;
    private MothershipDatabase? _db;
    private Point _dragStartPoint;
    private bool _isDragging;
    private ListViewItem? _highlightedDropRow;
    private readonly HashSet<string> _cutPaths = new(StringComparer.OrdinalIgnoreCase);
    private static bool _lastOpenNewInForge;
    private FileSystemWatcher? _watcher;
    private readonly DispatcherTimer _watcherDebounce;
    private int _suppressWatcherCount;

    private string? _defaultDirectory;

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

        var selectedPaths = FileListView.SelectedItems.OfType<ExplorerEntry>()
            .Select(x => x.FullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        tab.AllEntries = ExplorerService.ListDirectory(tab.CurrentPath, _db);
        ApplyCutVisuals(tab.AllEntries);
        ApplyFilter();

        if (selectedPaths.Count > 0)
            SelectPathsInView(selectedPaths);

        if (_millerMode)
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

        FileListView.SelectedItems.Clear();
        ExplorerEntry? first = null;
        if (FileListView.ItemsSource is IEnumerable<ExplorerEntry> visible)
        {
            foreach (var entry in visible)
            {
                if (set.Contains(entry.FullPath))
                {
                    FileListView.SelectedItems.Add(entry);
                    first ??= entry;
                }
            }
        }
        if (first is not null)
            FileListView.ScrollIntoView(first);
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
        var items = ExplorerService.LoadFavorites();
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
                    ToolTip = f.Path,
                };
                btn.Click += (_, _) => NavigateCurrentTab(f.Path, pushHistory: true);
                AttachFolderDropTarget(btn, f.Path);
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

        tab.AllEntries = ExplorerService.ListDirectory(path, _db);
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
        ApplyFilter();
        LoadFolderNote(tab.CurrentPath);
        ClearPreview(tab.CurrentPath);

        if (_millerMode)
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
            var entries = ExplorerService.ListDirectory(part.FullPath, _db);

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
            if (i > 0)
            {
                BreadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "›",
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 2, 0),
                });
            }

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
            AttachFolderDropTarget(btn, part.FullPath);
            BreadcrumbPanel.Children.Add(btn);
        }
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

        var filtered = seq.ToList();
        FileListView.ItemsSource = filtered;
        int dirs = filtered.Count(e => e.IsDirectory);
        int files = filtered.Count - dirs;
        int tagged = tab.AllEntries.Count(e => !string.IsNullOrEmpty(e.TagName));
        TxtExplorerStats.Text = tagged > 0
            ? $"{filtered.Count} items ({dirs} folders, {files} files • {tagged} tagged)"
            : $"{filtered.Count} items ({dirs} folders, {files} files)";
    }

    private void UpdateTagFilterButton(bool taggedOnly)
    {
        BtnTagFilter.Style = (Style)Resources[taggedOnly ? "SyncBtn" : "ExBtn"];
    }

    private void ClearPreview(string folderPath)
    {
        TxtPreviewTitle.Text = Path.GetFileName(folderPath.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf : folderPath;
        TxtPreviewMeta.Text = folderPath;
        ImgPreview.Visibility = Visibility.Collapsed;
        ImgPreview.Source = null;
        TxtPreviewBody.Visibility = Visibility.Collapsed;
        TxtPreviewBody.Text = "";
    }

    private void ShowPreviewFor(ExplorerEntry entry)
    {
        if (!_previewVisible) return;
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
        if (FileListView.SelectedItem is ExplorerEntry entry)
        {
            ShowPreviewFor(entry);
            if (!entry.IsDirectory && File.Exists(entry.FullPath))
                SelectedFileChanged?.Invoke(this, entry.FullPath);
        }
    }

    private void FileListView_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedEntry();

    private void OpenSelectedEntry()
    {
        if (FileListView.SelectedItem is not ExplorerEntry entry)
            return;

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

    private void FileListView_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        // Clicking empty space in the ListView clears selection so users get the folder/empty-space menu
        var clickedRow = FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject);
        if (clickedRow is null)
            FileListView.SelectedItems.Clear();

        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
        var primary = selected.FirstOrDefault();
        ItemContextMenu.Items.Clear();

        bool hasClipFiles = ExplorerFileOps.HasWindowsClipboardFiles();
        var topUndo = ActiveTab?.UndoStack.Count > 0 ? ActiveTab.UndoStack.Peek() : null;

        if (primary is null)
        {
            var newMenu = new MenuItem { Header = "✨ New" };
            foreach (var item in BuildNewMenuItems())
                newMenu.Items.Add(item);
            ItemContextMenu.Items.Add(newMenu);

            if (hasClipFiles)
                AddMenuItem("📋 Paste  (Ctrl+V)", () => PasteFromClipboard(CurrentDirectory));

            if (topUndo is not null)
                AddMenuItem($"↶ Undo {topUndo.Description}  (Ctrl+Z)", UndoLastAction);

            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, CurrentDirectory, null, $"Ω {ActiveTab?.TabTitle}")));
            AddMenuItem("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, CurrentDirectory, null, $"PS5.1 {ActiveTab?.TabTitle}")));
            AddMenuItem("Open in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{CurrentDirectory}\"") { UseShellExecute = true }));
            AddMenuItem("Refresh Folder  (F5)", RefreshCurrentFolder);
            return;
        }

        if (primary.IsDirectory)
        {
            AddMenuItem("Open", () => NavigateCurrentTab(primary.FullPath, pushHistory: true));
            AddMenuItem("Open in New Explorer Tab", () => OpenNewTab(primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("⚒ Open Folder in Forge", () => OpenFolderInForgeRequested?.Invoke(this, primary.FullPath));
            var pipelineMenu = new MenuItem { Header = "✦ Asset Pipeline" };
            var pLex = new MenuItem { Header = "🌐 Translate Names in Lexicon" };
            pLex.Click += (_, _) => TranslateFolderRequested?.Invoke(this, primary.FullPath);
            var pIns = new MenuItem { Header = "🧊 Browse Assets in Inspector" };
            pIns.Click += (_, _) => BrowseFolderInInspectorRequested?.Invoke(this, primary.FullPath);
            var pSnp = new MenuItem { Header = "🔍 Audit Heavy Files in Snooper" };
            pSnp.Click += (_, _) => SnoopFolderRequested?.Invoke(this, primary.FullPath);
            pipelineMenu.Items.Add(pLex);
            pipelineMenu.Items.Add(pIns);
            pipelineMenu.Items.Add(pSnp);
            ItemContextMenu.Items.Add(pipelineMenu);
            AddMenuItem("🔍 Snoop Storage Here", () => SnoopFolderRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("🗺 Map ASCII Tree Here", () => MapTreeRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("🌐 Bulk Translate Names Here...", () => TranslateFolderRequested?.Invoke(this, primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, primary.FullPath, null, $"Ω {primary.Name}")));
            AddMenuItem("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, primary.FullPath, null, $"PS5.1 {primary.Name}")));
        }
        else
        {
            var ext = primary.Extension.ToLowerInvariant();
            AddMenuItem("Open", OpenSelectedEntry);
            AddMenuItem("👁 Quick Peek (Space)", () => QuickPeekRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("🧊 Preview in Inspector", () => PreviewInViewerRequested?.Invoke(this, primary.FullPath));
            if (ext is ".md" or ".markdown" or ".txt" or ".note")
                AddMenuItem("☆ Open in Journal", () => OpenInNotesRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("⚒ Open in Forge", () => OpenInEditorRequested?.Invoke(this, primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());

            var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
            if (ext is ".ps1" or ".psm1")
            {
                AddMenuItem("▶ Run in PowerShell 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"Ω {primary.Name}")));
                AddMenuItem("▶ Run in PowerShell 5.1 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"PS5.1 {primary.Name}")));
            }
            else if (ext == ".py")
            {
                AddMenuItem("▶ Run Python Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"python '{primary.FullPath.Replace("'", "''")}'", $"Py {primary.Name}")));
            }
            else if (ext is ".bat" or ".cmd")
            {
                AddMenuItem("▶ Run Batch Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"BAT {primary.Name}")));
            }
        }

        // Standard Windows Explorer Clipboard & File Ops
        ItemContextMenu.Items.Add(new Separator());
        AddMenuItem("✂ Cut  (Ctrl+X)", () => CopySelectedToClipboard(isCut: true));
        AddMenuItem("📄 Copy  (Ctrl+C)", () => CopySelectedToClipboard(isCut: false));
        if (primary.IsDirectory && selected.Count == 1 && hasClipFiles)
            AddMenuItem($"📋 Paste into '{primary.Name}'", () => PasteFromClipboard(primary.FullPath));
        AddMenuItem("📑 Duplicate  (Ctrl+D)", DuplicateSelected);
        if (selected.Count == 1)
            AddMenuItem("✎ Rename  (F2)", PromptRenameSelected);
        if (topUndo is not null)
            AddMenuItem($"↶ Undo {topUndo.Description}  (Ctrl+Z)", UndoLastAction);

        // SQLite Color Tag submenu (XYplorer-inspired)
        if (_db is not null)
        {
            ItemContextMenu.Items.Add(new Separator());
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
            ItemContextMenu.Items.Add(tagMenu);
        }

        // Dual-Pane Copy / Move actions
        var otherDir = GetOtherPaneDirectory?.Invoke();
        if (!string.IsNullOrWhiteSpace(otherDir) &&
            Directory.Exists(otherDir) &&
            !otherDir.Equals(CurrentDirectory, StringComparison.OrdinalIgnoreCase))
        {
            ItemContextMenu.Items.Add(new Separator());
            var otherLeaf = Path.GetFileName(otherDir.TrimEnd('\\')) is { Length: > 0 } l ? l : otherDir;
            AddMenuItem($"→ Copy to Other Pane ({otherLeaf})", () => TransferToFolder(selected, otherDir, move: false));
            AddMenuItem($"⇒ Move to Other Pane ({otherLeaf})", () => TransferToFolder(selected, otherDir, move: true));
        }

        ItemContextMenu.Items.Add(new Separator());
        AddMenuItem("Copy as Path  (Ctrl+Shift+C)", CopySelectedAsQuotedPath);
        AddMenuItem("Copy Full Path", () => Clipboard.SetText(string.Join(Environment.NewLine, selected.Select(s => s.FullPath))));
        AddMenuItem("Open in VS Code", () => OpenInVsCode(primary.FullPath));
        AddMenuItem("🔥 Force Unlock & Delete...", () => ForceDeleteRequested?.Invoke(this, primary.FullPath));
        AddMenuItem("Reveal in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{primary.FullPath}\"") { UseShellExecute = true }));
        ItemContextMenu.Items.Add(new Separator());
        AddMenuItem($"Send to Recycle Bin ({selected.Count})", () => DeleteSelectedToRecycleBin(selected));
        AddMenuItem($"⚠ Permanent Delete ({selected.Count})  (Shift+Del)", () => PermanentDeleteSelected(selected));
        AddMenuItem("Windows Properties...", () => ShellInteropService.ShowPropertiesDialog(primary.FullPath, GetOwnerHwnd()));
        AddMenuItem("Native Windows Shell Menu...", () =>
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
    private void FileListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);

        // Preserve multi-selection when pressing down on an already-selected item to start dragging all selected items
        if (FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) is { IsSelected: true } &&
            FileListView.SelectedItems.Count > 1 &&
            Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
        }
    }

    private void FileListView_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _isDragging) return;

        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        // Ignore scrollbar drags
        if (FindAncestor<System.Windows.Controls.Primitives.ScrollBar>(e.OriginalSource as DependencyObject) is not null)
            return;

        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>()
            .Select(x => x.FullPath)
            .Where(p => File.Exists(p) || Directory.Exists(p))
            .ToArray();

        if (selected.Length == 0 &&
            FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject)?.DataContext is ExplorerEntry single &&
            (File.Exists(single.FullPath) || Directory.Exists(single.FullPath)))
        {
            selected = [single.FullPath];
        }

        if (selected.Length > 0)
            StartFileDrag(FileListView, selected);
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

    private void FileListView_DragOver(object sender, DragEventArgs e)
    {
        var (destDir, targetRow) = ResolveListViewDropTarget(e.OriginalSource as DependencyObject);
        SetDropRowHighlight(targetRow);
        HandleFolderDragOver(e, destDir);
    }

    private void FileListView_DragLeave(object sender, DragEventArgs e)
    {
        ClearDropRowHighlight();
    }

    private void FileListView_Drop(object sender, DragEventArgs e)
    {
        var (destDir, _) = ResolveListViewDropTarget(e.OriginalSource as DependencyObject);
        ClearDropRowHighlight();
        HandleFolderDrop(e, destDir);
    }

    private (string DestDir, ListViewItem? FolderRow) ResolveListViewDropTarget(DependencyObject? origin)
    {
        var row = FindAncestor<ListViewItem>(origin);
        if (row?.DataContext is ExplorerEntry { IsDirectory: true } folderEntry && Directory.Exists(folderEntry.FullPath))
            return (folderEntry.FullPath, row);
        return (CurrentDirectory, null);
    }

    private void SetDropRowHighlight(ListViewItem? row)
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
        if (FileListView.SelectedItem is not ExplorerEntry entry) return;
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
        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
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
        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
        if (selected.Count == 0) return;
        ExecuteFileDropTransfer(selected.Select(s => s.FullPath).ToArray(), CurrentDirectory, move: false, selectResults: true);
    }

    private void CopySelectedAsQuotedPath()
    {
        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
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

    private void AddMenuItem(string header, Action action)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => action();
        ItemContextMenu.Items.Add(mi);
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
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PathEditBox.IsFocused || FilterBox.IsFocused || FolderNoteBox.IsFocused)
            return;

        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (FileListView.SelectedItem is ExplorerEntry { IsDirectory: false } peekEntry && File.Exists(peekEntry.FullPath))
            {
                QuickPeekRequested?.Invoke(this, peekEntry.FullPath);
                e.Handled = true;
                return;
            }
        }
        else if (e.Key == Key.F2 && Keyboard.Modifiers == ModifierKeys.None) { PromptRenameSelected(); e.Handled = true; }
        else if (e.Key == Key.N && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { PromptCreateNewFolder(); e.Handled = true; }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) { CopySelectedToClipboard(isCut: false); e.Handled = true; }
        else if (e.Key == Key.X && Keyboard.Modifiers == ModifierKeys.Control) { CopySelectedToClipboard(isCut: true); e.Handled = true; }
        else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) { PasteFromClipboard(); e.Handled = true; }
        else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control) { DuplicateSelected(); e.Handled = true; }
        else if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { CopySelectedAsQuotedPath(); e.Handled = true; }
        else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { UndoLastAction(); e.Handled = true; }
        else if (e.Key == Key.Escape && _cutPaths.Count > 0)
        {
            _cutPaths.Clear();
            if (ActiveTab is not null) ApplyCutVisuals(ActiveTab.AllEntries);
            TxtSyncHint.Text = "Cut cancelled";
            e.Handled = true;
        }
        else if (e.Key == Key.Enter) { OpenSelectedEntry(); e.Handled = true; }
        else if (e.Key == Key.Back) { GoUp(); e.Handled = true; }
        else if (e.Key == Key.F5) { RefreshCurrentFolder(); e.Handled = true; }
        else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.Shift)
        {
            var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
            if (selected.Count > 0) PermanentDeleteSelected(selected);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
            if (selected.Count > 0) DeleteSelectedToRecycleBin(selected);
            e.Handled = true;
        }
        else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) { EnterPathEditMode(); e.Handled = true; }
        else if (e.Key == Key.T && Keyboard.Modifiers == ModifierKeys.Control) { OpenNewTab(CurrentDirectory); e.Handled = true; }
        else if (e.Key == Key.T && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            SyncActiveTerminalRequested?.Invoke(this, CurrentDirectory);
            e.Handled = true;
        }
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

    private void BtnViewList_Click(object sender, RoutedEventArgs e)
    {
        _millerMode = false;
        FileListView.Visibility = Visibility.Visible;
        MillerScroller.Visibility = Visibility.Collapsed;
        BtnViewList.Style = (Style)Resources["SyncBtn"];
        BtnViewMiller.Style = (Style)Resources["ExBtn"];
    }

    private void BtnViewMiller_Click(object sender, RoutedEventArgs e)
    {
        _millerMode = true;
        FileListView.Visibility = Visibility.Collapsed;
        MillerScroller.Visibility = Visibility.Visible;
        BtnViewList.Style = (Style)Resources["ExBtn"];
        BtnViewMiller.Style = (Style)Resources["SyncBtn"];
        if (ActiveTab is not null)
            RenderMillerColumns(ActiveTab.CurrentPath);
    }

    private void BtnTagFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveTab is null) return;
        ActiveTab.TaggedOnly = !ActiveTab.TaggedOnly;
        UpdateTagFilterButton(ActiveTab.TaggedOnly);
        ApplyFilter();
    }

    private void BtnNewTab_Click(object sender, RoutedEventArgs e) => OpenNewTab(CurrentDirectory);
    private void BtnBack_Click(object sender, RoutedEventArgs e)
    {
        var tab = ActiveTab;
        if (tab is null || tab.BackStack.Count == 0) return;
        tab.ForwardStack.Push(tab.CurrentPath);
        NavigateCurrentTab(tab.BackStack.Pop(), pushHistory: false);
    }
    private void BtnForward_Click(object sender, RoutedEventArgs e)
    {
        var tab = ActiveTab;
        if (tab is null || tab.ForwardStack.Count == 0) return;
        tab.BackStack.Push(tab.CurrentPath);
        NavigateCurrentTab(tab.ForwardStack.Pop(), pushHistory: false);
    }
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
            var candidate = PathEditBox.Text.Trim().Trim('"');
            ExitPathEditMode();
            if (Directory.Exists(candidate))
                NavigateCurrentTab(candidate, pushHistory: true);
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
        var path = (FileListView.SelectedItem as ExplorerEntry)?.FullPath ?? CurrentDirectory;
        Clipboard.SetText(path);
    }

    private void BtnSelectedProperties_Click(object sender, RoutedEventArgs e)
    {
        var path = (FileListView.SelectedItem as ExplorerEntry)?.FullPath ?? CurrentDirectory;
        ShellInteropService.ShowPropertiesDialog(path, GetOwnerHwnd());
    }
}
