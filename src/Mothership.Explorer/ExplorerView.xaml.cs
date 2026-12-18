using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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

    public string CurrentDirectory => ActiveTab?.CurrentPath ?? MothershipPaths.Root;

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

    private ExplorerTabState? ActiveTab =>
        (_activeTabIndex >= 0 && _activeTabIndex < _tabs.Count) ? _tabs[_activeTabIndex] : null;

    public ExplorerView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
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
            OpenNewTab(MothershipPaths.Root);
        }
    }

    public void OpenNewTab(string path)
    {
        var resolved = Directory.Exists(path) ? path : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var state = new ExplorerTabState { CurrentPath = resolved };
        _tabs.Add(state);
        _activeTabIndex = _tabs.Count - 1;
        NavigateCurrentTab(resolved, pushHistory: false);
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
        RenderActiveTab();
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
            ShowPreviewFor(entry);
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
        var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
        var primary = selected.FirstOrDefault();
        ItemContextMenu.Items.Clear();

        if (primary is null)
        {
            AddMenuItem("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, CurrentDirectory, null, $"Ω {ActiveTab?.TabTitle}")));
            AddMenuItem("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, CurrentDirectory, null, $"PS5.1 {ActiveTab?.TabTitle}")));
            AddMenuItem("Open in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{CurrentDirectory}\"") { UseShellExecute = true }));
            AddMenuItem("Refresh Folder", RefreshCurrentFolder);
            return;
        }

        if (primary.IsDirectory)
        {
            AddMenuItem("Open", () => NavigateCurrentTab(primary.FullPath, pushHistory: true));
            AddMenuItem("Open in New Explorer Tab", () => OpenNewTab(primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("⚒ Open Folder in Forge", () => OpenFolderInForgeRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("🔍 Snoop Storage Here", () => SnoopFolderRequested?.Invoke(this, primary.FullPath));
            AddMenuItem("🗺 Map ASCII Tree Here", () => MapTreeRequested?.Invoke(this, primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, primary.FullPath, null, $"Ω {primary.Name}")));
            AddMenuItem("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, primary.FullPath, null, $"PS5.1 {primary.Name}")));
        }
        else
        {
            var ext = primary.Extension.ToLowerInvariant();
            AddMenuItem("Open", OpenSelectedEntry);
            if (ext is ".md" or ".markdown" or ".txt" or ".note")
                AddMenuItem("☆ Open in Stellar Notes", () => OpenInNotesRequested?.Invoke(this, primary.FullPath));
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
        AddMenuItem("Copy Full Path", () => Clipboard.SetText(string.Join(Environment.NewLine, selected.Select(s => s.FullPath))));
        AddMenuItem("Open in VS Code", () => OpenInVsCode(primary.FullPath));
        AddMenuItem("Reveal in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{primary.FullPath}\"") { UseShellExecute = true }));
        ItemContextMenu.Items.Add(new Separator());
        AddMenuItem($"Send to Recycle Bin ({selected.Count})", () => DeleteSelectedToRecycleBin(selected));
        AddMenuItem("Windows Properties...", () => ShellInteropService.ShowPropertiesDialog(primary.FullPath, GetOwnerHwnd()));
        AddMenuItem("Native Windows Shell Menu...", () =>
        {
            Dispatcher.BeginInvoke(() => ShellInteropService.ShowNativeContextMenu(primary.FullPath, GetOwnerHwnd()));
        });
    }

    private void TransferToFolder(List<ExplorerEntry> entries, string destDir, bool move)
    {
        try
        {
            foreach (var entry in entries)
            {
                var destPath = Path.Combine(destDir, entry.Name);
                if (entry.IsDirectory)
                {
                    if (move) Directory.Move(entry.FullPath, destPath);
                    else CopyDirectoryRecursive(entry.FullPath, destPath);
                }
                else
                {
                    if (move) File.Move(entry.FullPath, destPath, overwrite: false);
                    else File.Copy(entry.FullPath, destPath, overwrite: false);
                }
            }
            RefreshCurrentFolder();
            RefreshOtherPane?.Invoke();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Transfer error:\n{ex.Message}", "Møthership Ω Explorer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
        foreach (var sub in Directory.GetDirectories(sourceDir))
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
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

        if (ShellInteropService.SendToRecycleBin(entries.Select(x => x.FullPath), GetOwnerHwnd(), confirm: false))
            RefreshCurrentFolder();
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

        if (e.Key == Key.Enter) { OpenSelectedEntry(); e.Handled = true; }
        else if (e.Key == Key.Back) { GoUp(); e.Handled = true; }
        else if (e.Key == Key.F5) { RefreshCurrentFolder(); e.Handled = true; }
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
