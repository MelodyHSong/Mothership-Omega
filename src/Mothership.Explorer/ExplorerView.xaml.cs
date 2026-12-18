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
    private bool _suppressFilterEvent;

    public string CurrentDirectory => ActiveTab?.CurrentPath ?? MothershipPaths.Root;

    public event EventHandler<string>? CurrentDirectoryChanged;
    public event EventHandler<string>? SyncActiveTerminalRequested;
    public event EventHandler<TerminalActionRequest>? OpenTerminalActionRequested;

    private ExplorerTabState? ActiveTab =>
        (_activeTabIndex >= 0 && _activeTabIndex < _tabs.Count) ? _tabs[_activeTabIndex] : null;

    public ExplorerView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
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
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = f.Label,
                    FontSize = 11.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                if (!string.IsNullOrEmpty(f.SubLabel))
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = f.SubLabel,
                        FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                        FontSize = 9.5,
                        Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    });
                }

                var btn = new Button
                {
                    Content = sp,
                    Style = (Style)Resources["ExBtn"],
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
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

        tab.AllEntries = ExplorerService.ListDirectory(path);
        RenderActiveTab();
        CurrentDirectoryChanged?.Invoke(this, path);
    }

    private void RenderActiveTab()
    {
        RenderTabStrip();
        var tab = ActiveTab;
        if (tab is null) return;

        RenderBreadcrumbs(tab.CurrentPath);
        ApplyFilter();
        ClearPreview(tab.CurrentPath);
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
                MaxWidth = 130,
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
                Padding = new Thickness(10, 4, 6, 4),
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

        var q = tab.FilterText.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? tab.AllEntries
            : tab.AllEntries.Where(e => e.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        FileListView.ItemsSource = filtered;
        int dirs = filtered.Count(e => e.IsDirectory);
        int files = filtered.Count - dirs;
        TxtExplorerStats.Text = $"{filtered.Count} items ({dirs} folders, {files} files)";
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

    private void FileListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_previewVisible) return;
        if (FileListView.SelectedItem is not ExplorerEntry entry)
            return;

        var preview = FilePreviewHelper.BuildPreview(entry);
        TxtPreviewTitle.Text = preview.Title;
        TxtPreviewMeta.Text = preview.Metadata;

        ImgPreview.Visibility = preview.Kind == PreviewKind.Image ? Visibility.Visible : Visibility.Collapsed;
        ImgPreview.Source = preview.ImagePreview;

        TxtPreviewBody.Visibility = preview.Kind == PreviewKind.Text ? Visibility.Visible : Visibility.Collapsed;
        TxtPreviewBody.Text = preview.TextContent ?? "";
    }

    private void FileListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenSelectedEntry();
    }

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
            try
            {
                Process.Start(new ProcessStartInfo(entry.FullPath) { UseShellExecute = true });
            }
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
            AddMenuItem("Refresh Folder", () => NavigateCurrentTab(CurrentDirectory, pushHistory: false));
            return;
        }

        if (primary.IsDirectory)
        {
            AddMenuItem("Open", () => NavigateCurrentTab(primary.FullPath, pushHistory: true));
            AddMenuItem("Open in New Explorer Tab", () => OpenNewTab(primary.FullPath));
            ItemContextMenu.Items.Add(new Separator());
            AddMenuItem("Ω Open PowerShell 7 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, primary.FullPath, null, $"Ω {primary.Name}")));
            AddMenuItem("Open Windows PowerShell 5.1 Here", () => OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, primary.FullPath, null, $"PS5.1 {primary.Name}")));
        }
        else
        {
            AddMenuItem("Open", OpenSelectedEntry);
            ItemContextMenu.Items.Add(new Separator());

            var ext = primary.Extension.ToLowerInvariant();
            if (ext is ".ps1" or ".psm1")
            {
                var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
                AddMenuItem("▶ Run in PowerShell 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"Ω {primary.Name}")));
                AddMenuItem("▶ Run in PowerShell 5.1 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell51, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"PS5.1 {primary.Name}")));
            }
            else if (ext == ".py")
            {
                var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
                AddMenuItem("▶ Run Python Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"python '{primary.FullPath.Replace("'", "''")}'", $"Py {primary.Name}")));
            }
            else if (ext is ".bat" or ".cmd")
            {
                var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
                AddMenuItem("▶ Run Batch Script in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"& '{primary.FullPath.Replace("'", "''")}'", $"BAT {primary.Name}")));
            }
            else
            {
                var dir = Path.GetDirectoryName(primary.FullPath) ?? CurrentDirectory;
                AddMenuItem("Ω Inspect File in PS 7 Tab", () =>
                    OpenTerminalActionRequested?.Invoke(this, new(TerminalProfileKind.PowerShell7, dir, $"Get-Item -LiteralPath '{primary.FullPath.Replace("'", "''")}' | Format-List *", $"Ω {primary.Name}")));
            }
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
            NavigateCurrentTab(CurrentDirectory, pushHistory: false);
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

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PathEditBox.IsFocused || FilterBox.IsFocused)
            return;

        if (e.Key == Key.Enter)
        {
            OpenSelectedEntry();
            e.Handled = true;
        }
        else if (e.Key == Key.Back)
        {
            GoUp();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            NavigateCurrentTab(CurrentDirectory, pushHistory: false);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete)
        {
            var selected = FileListView.SelectedItems.OfType<ExplorerEntry>().ToList();
            if (selected.Count > 0)
                DeleteSelectedToRecycleBin(selected);
            e.Handled = true;
        }
        else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control)
        {
            EnterPathEditMode();
            e.Handled = true;
        }
        else if (e.Key == Key.T && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OpenNewTab(CurrentDirectory);
            e.Handled = true;
        }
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
    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => NavigateCurrentTab(CurrentDirectory, pushHistory: false);
    private void BtnEditPath_Click(object sender, RoutedEventArgs e) => EnterPathEditMode();
    private void BtnSyncTerminal_Click(object sender, RoutedEventArgs e) => SyncActiveTerminalRequested?.Invoke(this, CurrentDirectory);

    private void BtnTogglePreview_Click(object sender, RoutedEventArgs e)
    {
        _previewVisible = !_previewVisible;
        PreviewPane.Visibility = _previewVisible ? Visibility.Visible : Visibility.Collapsed;
        PreviewSplitter.Visibility = _previewVisible ? Visibility.Visible : Visibility.Collapsed;
        PreviewCol.Width = _previewVisible ? new GridLength(260) : new GridLength(0);
        PreviewSplitterCol.Width = _previewVisible ? new GridLength(6) : new GridLength(0);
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
