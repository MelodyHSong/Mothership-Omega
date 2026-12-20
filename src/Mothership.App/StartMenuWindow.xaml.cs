using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

public sealed class StartAppItemVm : INotifyPropertyChanged
{
    private BitmapSource? _icon;
    private bool _isPinned;

    public InstalledWindowsApp App { get; }
    public string Name => App.Name;
    public string AppUserModelId => App.AppUserModelId;

    public BitmapSource? Icon
    {
        get => _icon;
        set
        {
            if (_icon == value) return;
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinGlyph)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PinBrush)));
        }
    }

    public string PinGlyph => IsPinned ? "★" : "☆";
    public Brush PinBrush => (Brush)Application.Current.Resources[IsPinned ? "BrushWarmAlert" : "BrushTextMuted"];

    public event PropertyChangedEventHandler? PropertyChanged;

    public StartAppItemVm(InstalledWindowsApp app, bool isPinned)
    {
        App = app;
        _isPinned = isPinned;
    }
}

public partial class StartMenuWindow : Window
{
    private static readonly string[] SeedFavoriteNames =
    [
        "Terminal", "Visual Studio Code", "Spotify", "Discord",
        "Steam", "Google Chrome", "Firefox", "Blender", "OBS Studio", "Notepad"
    ];

    private readonly MothershipDatabase _db;
    private readonly Action _openSettings;
    private readonly Action _openHome;
    private readonly Action _openClipboard;
    private readonly Action _openAudio;

    private List<StartAppItemVm> _allApps = [];
    private bool _appsLoaded;
    private bool _iconsLoading;
    private Task? _loadTask;

    public StartMenuWindow(
        MothershipDatabase db,
        Action openSettings,
        Action openHome,
        Action openClipboard,
        Action openAudio)
    {
        InitializeComponent();
        _db = db;
        _openSettings = openSettings;
        _openHome = openHome;
        _openClipboard = openClipboard;
        _openAudio = openAudio;
    }

    public async Task PreloadAsync()
    {
        if (_appsLoaded) return;
        await ReloadAppsAsync();
    }

    public Task ReloadAppsAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _loadTask is not null && !_loadTask.IsCompleted)
            return _loadTask;
        _loadTask = ReloadAppsCoreAsync(forceRefresh);
        return _loadTask;
    }

    private async Task ReloadAppsCoreAsync(bool forceRefresh)
    {
        var raw = await RunOnStaThreadAsync(() => AppsFolderService.GetInstalledAppsCached(forceRefresh));
        var pinned = _db.GetPinnedApps();

        // First-run friendly default pins from apps actually installed on this PC
        if (pinned.Count == 0 && _db.GetSetting("start_pins_seeded", "") != "1")
        {
            foreach (var fav in SeedFavoriteNames)
            {
                var hit = raw.FirstOrDefault(a =>
                    a.Name.Equals(fav, StringComparison.OrdinalIgnoreCase) ||
                    a.Name.Contains(fav, StringComparison.OrdinalIgnoreCase));
                if (hit is not null)
                {
                    _db.PinApp(hit.AppUserModelId, hit.Name);
                    if (_db.GetPinnedApps().Count >= 8) break;
                }
            }
            _db.SetSetting("start_pins_seeded", "1");
            pinned = _db.GetPinnedApps();
        }

        var pinnedSet = new HashSet<string>(pinned.Select(p => p.AppUserModelId), StringComparer.OrdinalIgnoreCase);

        Dispatcher.Invoke(() =>
        {
            _allApps = raw.Select(a => new StartAppItemVm(a, pinnedSet.Contains(a.AppUserModelId))).ToList();
            _appsLoaded = true;
            TxtAppCount.Text = $"{_allApps.Count} programs";
            if (IsVisible)
                RefreshAllViews();
        });

        // Only extract icons lazily once the Start Menu is actually opened (zero startup UI thread work!)
        if (IsVisible)
            _ = LoadIconsInBackgroundAsync();
    }

    private async Task LoadIconsInBackgroundAsync()
    {
        if (_iconsLoading) return;
        _iconsLoading = true;
        try
        {
            var ordered = _allApps
                .OrderByDescending(x => x.IsPinned)
                .ThenBy(x => x.Name)
                .ToList();

            // Extract icons in tiny non-blocking batches on WPF's OLE-initialized STA Dispatcher
            // so IShellItemImageFactory succeeds 100% of the time without freezing UI!
            const int batchSize = 6;
            for (int i = 0; i < ordered.Count; i += batchSize)
            {
                int start = i;
                int end = Math.Min(i + batchSize, ordered.Count);
                bool touchedPinned = false;

                await Dispatcher.InvokeAsync(() =>
                {
                    for (int j = start; j < end; j++)
                    {
                        var vm = ordered[j];
                        if (vm.Icon is not null) continue;
                        var bmp = AppIconCache.GetIcon(vm.AppUserModelId, 36);
                        if (bmp is not null)
                        {
                            vm.Icon = bmp;
                            if (vm.IsPinned) touchedPinned = true;
                        }
                    }
                    if (touchedPinned && IsVisible)
                        RenderPinnedGrid();
                }, System.Windows.Threading.DispatcherPriority.Background);

                await Task.Delay(15);
            }
        }
        finally
        {
            _iconsLoading = false;
        }
    }

    private static Task<T> RunOnStaThreadAsync<T>(Func<T> action)
    {
        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(action()); }
            catch (Exception ex) { tcs.SetException(ex); }
        })
        {
            IsBackground = true,
            Name = "MothershipStartSta",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    public void Summon(Point? screenAnchorPx = null)
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        SearchBox.Text = string.Empty;
        if (!_appsLoaded)
            _ = ReloadAppsAsync();
        else
        {
            RefreshAllViews();
            _ = LoadIconsInBackgroundAsync();
        }

        Show();
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var monitors = MonitorService.GetMonitors();
        MonitorDescriptor? targetMon = null;

        if (screenAnchorPx is { } pt)
        {
            targetMon = monitors.FirstOrDefault(m =>
                pt.X >= m.BoundsX && pt.X <= m.BoundsX + m.BoundsWidth &&
                pt.Y >= m.BoundsY && pt.Y <= m.BoundsY + m.BoundsHeight);
        }
        targetMon ??= monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();

        if (targetMon is not null)
        {
            if (screenAnchorPx is { } anchor)
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                int wPx = (int)Math.Round(Width * scaleX);
                int hPx = (int)Math.Round(Height * scaleY);

                int workRight = targetMon.WorkX + targetMon.WorkWidth;
                int workBottom = targetMon.WorkY + targetMon.WorkHeight;

                int x = (int)Math.Round(anchor.X) - 24;
                // Open below anchor if in top half of monitor, otherwise above anchor
                bool inTopHalf = anchor.Y < (targetMon.WorkY + workBottom) / 2.0;
                int y = inTopHalf ? (int)Math.Round(anchor.Y) + 12 : (int)Math.Round(anchor.Y) - hPx - 12;

                x = Math.Clamp(x, targetMon.WorkX + 8, Math.Max(targetMon.WorkX + 8, workRight - wPx - 8));
                y = Math.Clamp(y, targetMon.WorkY + 8, Math.Max(targetMon.WorkY + 8, workBottom - hPx - 8));

                Left = x / scaleX;
                Top = y / scaleY;
            }
            else
            {
                MonitorService.CenterWindowOnMonitor(hwnd, targetMon, (int)Width, (int)Height);
            }
            MonitorService.BringToFront(hwnd);
        }

        Activate();
        SearchBox.Focus();
    }

    private void RefreshAllViews()
    {
        var query = SearchBox.Text?.Trim() ?? "";
        bool searching = !string.IsNullOrWhiteSpace(query);

        PinnedSection.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
        if (!searching)
        {
            RenderPinnedGrid();
            RenderRecents();
        }
        else
        {
            RecentSection.Visibility = Visibility.Collapsed;
        }

        List<StartAppItemVm> filtered;
        if (searching)
        {
            TxtAllAppsHeader.Text = "MATCHING PROGRAMS";
            filtered = _allApps
                .Select(vm => (Vm: vm, Score: FuzzyMatcher.Score(query, vm.Name, vm.AppUserModelId)))
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score + (x.Vm.IsPinned ? 15 : 0))
                .ThenBy(x => x.Vm.Name, StringComparer.OrdinalIgnoreCase)
                .Take(60)
                .Select(x => x.Vm)
                .ToList();
        }
        else
        {
            TxtAllAppsHeader.Text = "ALL INSTALLED PROGRAMS (A–Z)";
            filtered = _allApps;
        }

        AllAppsList.ItemsSource = filtered;
        TxtFilteredCount.Text = $"{filtered.Count} shown";
        if (filtered.Count > 0)
            AllAppsList.SelectedIndex = 0;
    }

    private void RenderPinnedGrid()
    {
        PinnedGrid.Children.Clear();
        var pinnedIds = _db.GetPinnedApps();
        var byId = _allApps.ToDictionary(a => a.AppUserModelId, StringComparer.OrdinalIgnoreCase);

        var tiles = new List<StartAppItemVm>();
        foreach (var rec in pinnedIds)
        {
            if (byId.TryGetValue(rec.AppUserModelId, out var vm))
                tiles.Add(vm);
        }

        if (tiles.Count == 0)
        {
            PinnedGrid.Columns = 1;
            PinnedGrid.Children.Add(new TextBlock
            {
                Text = "No pinned apps yet — click ☆ beside any program below to pin it here.",
                FontSize = 11.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                Margin = new Thickness(4, 6, 4, 6),
            });
            return;
        }

        PinnedGrid.Columns = 4;
        var tileStyle = (Style)Resources["StartBtn"];

        foreach (var vm in tiles)
        {
            var item = vm;
            item.Icon ??= AppIconCache.GetIcon(item.AppUserModelId, 36);
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var iconBorder = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(8),
                Background = (Brush)Application.Current.Resources["BrushCanvas"],
                Margin = new Thickness(0, 0, 0, 5),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            if (item.Icon is not null)
            {
                iconBorder.Child = new Image { Source = item.Icon, Width = 28, Height = 28, Stretch = Stretch.Uniform };
            }
            else
            {
                iconBorder.Child = new TextBlock
                {
                    Text = item.Name.Length > 0 ? item.Name[..1].ToUpperInvariant() : "❖",
                    FontWeight = FontWeights.Bold,
                    FontSize = 14,
                    Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
            }
            stack.Children.Add(iconBorder);
            stack.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 126,
            });

            var btn = new Button
            {
                Style = tileStyle,
                Content = stack,
                Margin = new Thickness(3),
                Padding = new Thickness(6, 8, 6, 8),
                ToolTip = $"{item.Name} (Right-click to unpin)",
            };
            btn.Click += (_, _) => LaunchVm(item);

            var cm = new ContextMenu();
            var miLaunch = new MenuItem { Header = $"▶ Launch {item.Name}" };
            miLaunch.Click += (_, _) => LaunchVm(item);
            var miUnpin = new MenuItem { Header = "★ Unpin from Cosmic Start" };
            miUnpin.Click += (_, _) => TogglePin(item);
            cm.Items.Add(miLaunch);
            cm.Items.Add(miUnpin);
            btn.ContextMenu = cm;

            PinnedGrid.Children.Add(btn);
        }
    }

    private void RenderRecents()
    {
        RecentWrap.Children.Clear();
        var recentKeys = _db.GetRecentLaunchedAppKeys(6);
        if (recentKeys.Count == 0)
        {
            RecentSection.Visibility = Visibility.Collapsed;
            return;
        }

        var byId = _allApps.ToDictionary(a => a.AppUserModelId, StringComparer.OrdinalIgnoreCase);
        var btnStyle = (Style)Resources["StartBtn"];
        int added = 0;

        foreach (var key in recentKeys)
        {
            var aumid = key.StartsWith("app:", StringComparison.OrdinalIgnoreCase) ? key[4..] : key;
            if (!byId.TryGetValue(aumid, out var vm)) continue;
            var item = vm;
            var chip = new Button
            {
                Style = btnStyle,
                Padding = new Thickness(9, 4, 9, 4),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 5, 5),
                Content = item.Name,
            };
            chip.Click += (_, _) => LaunchVm(item);
            RecentWrap.Children.Add(chip);
            added++;
        }

        RecentSection.Visibility = added > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LaunchVm(StartAppItemVm vm)
    {
        Hide();
        try
        {
            _db.RecordLaunch($"app:{vm.AppUserModelId}", "App", vm.Name);
            AppsFolderService.LaunchApp(vm.App);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not launch '{vm.Name}':\n{ex.Message}", "Møthership Ω", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void TogglePin(StartAppItemVm vm)
    {
        if (vm.IsPinned)
        {
            _db.UnpinApp(vm.AppUserModelId);
            vm.IsPinned = false;
        }
        else
        {
            _db.PinApp(vm.AppUserModelId, vm.Name);
            vm.IsPinned = true;
        }
        RenderPinnedGrid();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && AllAppsList.Items.Count > 0)
        {
            AllAppsList.SelectedIndex = (AllAppsList.SelectedIndex + 1) % AllAppsList.Items.Count;
            AllAppsList.ScrollIntoView(AllAppsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && AllAppsList.Items.Count > 0)
        {
            AllAppsList.SelectedIndex = AllAppsList.SelectedIndex <= 0
                ? AllAppsList.Items.Count - 1
                : AllAppsList.SelectedIndex - 1;
            AllAppsList.ScrollIntoView(AllAppsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && AllAppsList.SelectedItem is StartAppItemVm vm)
        {
            LaunchVm(vm);
            e.Handled = true;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void MainScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;
        // Intercept wheel events before the inner ListBox's disabled ScrollViewer swallows them
        double target = MainScrollViewer.VerticalOffset - (e.Delta * 0.65);
        MainScrollViewer.ScrollToVerticalOffset(Math.Clamp(target, 0, MainScrollViewer.ScrollableHeight));
        e.Handled = true;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshAllViews();
    private void AllAppsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) { if (AllAppsList.SelectedItem is StartAppItemVm vm) LaunchVm(vm); }
    private void AppRow_Click(object sender, MouseButtonEventArgs e) { if (sender is FrameworkElement { Tag: StartAppItemVm vm }) LaunchVm(vm); }
    private void BtnLaunchRowApp_Click(object sender, RoutedEventArgs e) { if (sender is Button { Tag: StartAppItemVm vm }) LaunchVm(vm); }
    private void BtnTogglePinApp_Click(object sender, RoutedEventArgs e) { if (sender is Button { Tag: StartAppItemVm vm }) TogglePin(vm); }
    private void BtnRefreshApps_Click(object sender, RoutedEventArgs e) => _ = ReloadAppsAsync(forceRefresh: true);
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

    private void BtnSysSettings_Click(object sender, RoutedEventArgs e) { Hide(); _openSettings(); }
    private void BtnSysHome_Click(object sender, RoutedEventArgs e) { Hide(); _openHome(); }
    private void BtnSysClipboard_Click(object sender, RoutedEventArgs e) { Hide(); _openClipboard(); }
    private void BtnSysAudio_Click(object sender, RoutedEventArgs e) { Hide(); _openAudio(); }
    private void BtnLockPc_Click(object sender, RoutedEventArgs e) { Hide(); AppIconExtractor.LockWorkStation(); }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (IsVisible)
            Hide();
    }
}
