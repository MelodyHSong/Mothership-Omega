using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Mothership.Capture;
using Mothership.Core;
using Mothership.PowerShell;
using Mothership.Widgets;
using Mothership.Win32;

namespace Mothership.App;

public partial class SettingsView : UserControl
{
    private readonly ThemeService _themes;
    private readonly MothershipDatabase _db;
    private readonly PowerShellRouter _psRouter;
    private readonly WidgetHostService _widgets;
    private readonly AppearanceSettings _appearance;
    private readonly SidebarConfig _sidebar;

    private bool _loading = true;

    public event EventHandler<AppearanceSettings>? AppearanceChanged;
    public event EventHandler<SidebarConfig>? SidebarChanged;
    public event EventHandler? DockProjectsChanged;
    public event EventHandler<int>? DeckMonitorSelected;
    public event EventHandler<string>? OpenFileInEditorRequested;
    public event EventHandler? ResampleWallpaperRequested;
    public event EventHandler<(string Layout, int Gap)>? PreviewSnapZonesRequested;
    public event EventHandler? ProfileImported;
    public event EventHandler? ShowOnboardingRequested;
    public event EventHandler<UpdateCheckResult>? DownloadUpdateRequested;
    public event EventHandler<bool>? HolodeckCrtChanged;
    private string _latestReleaseUrl = $"https://github.com/{UpdateCheckService.DefaultRepoSlug}/releases";
    private UpdateCheckResult? _latestUpdateResult;

    public SettingsView(
        ThemeService themes,
        MothershipDatabase db,
        PowerShellRouter psRouter,
        WidgetHostService widgets,
        AppearanceSettings appearance,
        SidebarConfig sidebar)
    {
        InitializeComponent();
        _themes = themes;
        _db = db;
        _psRouter = psRouter;
        _widgets = widgets;
        _appearance = appearance;
        _sidebar = sidebar;

        LoadAllFields();
    }

    public void LoadAllFields()
    {
        _loading = true;

        // 1. Glass & Theme
        SelectComboByText(ComboBackdrop, _appearance.Backdrop);
        SliderGlassOpacity.Value = _appearance.GlassOpacity;
        SliderWindowOpacity.Value = _appearance.WindowOpacity;
        TxtGlassPct.Text = $"{_appearance.GlassOpacity * 100:0}%";
        TxtWinPct.Text = $"{_appearance.WindowOpacity * 100:0}%";
        ChkAmbientStarfield.IsChecked = _appearance.AmbientStarfield;
        ChkShowMediaPill.IsChecked = _appearance.ShowMediaPill;
        ChkWallpaperAdaptive.IsChecked = _appearance.WallpaperAdaptiveTint;
        ChkSnapZones.IsChecked = _appearance.SnapZonesEnabled;
        SelectComboByText(ComboSnapLayout, _appearance.SnapZonesLayout);
        SliderSnapGap.Value = _appearance.SnapZonesGap;
        TxtSnapGap.Text = $"{_appearance.SnapZonesGap}px";
        RenderThemeCards();

        // 2. Watermark
        ChkWatermark.IsChecked = _appearance.WatermarkEnabled;
        ChkWmExplorer.IsChecked = _appearance.WatermarkOnExplorer;
        ChkWmTerminal.IsChecked = _appearance.WatermarkOnTerminal;
        SliderWmOpacity.Value = _appearance.WatermarkOpacity;
        SliderWmSize.Value = _appearance.WatermarkSize;
        TxtWmOp.Text = $"{_appearance.WatermarkOpacity * 100:0}%";
        TxtWmSz.Text = $"{_appearance.WatermarkSize:0}px";
        SelectComboByText(ComboWmAlign, _appearance.WatermarkAlignment);
        RefreshWatermarkPreview();

        // 3. CRT & Terminal
        ChkRetroCrt.IsChecked = _appearance.TerminalRetroCrt;
        ChkHolodeckCrt.IsChecked = _db.GetSetting("holodeck_crt_enabled", "true").Equals("true", StringComparison.OrdinalIgnoreCase);
        SliderScanlines.Value = _appearance.TerminalScanlineOpacity;
        SliderPhosphor.Value = _appearance.TerminalPhosphorGlow;
        SliderFontSize.Value = _appearance.TerminalFontSize;
        TxtScanPct.Text = $"{_appearance.TerminalScanlineOpacity * 100:0}%";
        TxtGlowPct.Text = $"{_appearance.TerminalPhosphorGlow * 100:0}%";
        TxtFontSz.Text = $"{_appearance.TerminalFontSize}pt";
        ChkStatusClock24h.IsChecked = _appearance.StatusClock24h;
        SelectComboByText(ComboStartupFolder, _appearance.StartupFolderMode);
        RefreshStartupFolderPreview();
        LoadShellGreetingConfig();

        // 4. Sidebar
        ChkSbShells.IsChecked = _sidebar.ShowShellConsoles;
        ChkSbDock.IsChecked = _sidebar.ShowDockedWorkspaces;
        ChkSbShortcuts.IsChecked = _sidebar.ShowCustomShortcuts;
        ChkSbWidget.IsChecked = _sidebar.ShowWidgetControls;
        RenderDockEditor();
        RenderShortcutEditor();

        // 5. Displays, Widget & Startup
        var monitors = MonitorService.GetMonitors();
        var monLabels = monitors.Select(m => m.Label).ToList();
        ComboDeckMon.ItemsSource = monLabels;
        var savedDeckMonStr = _db.GetSetting("dock_monitor", "0");
        if (!int.TryParse(savedDeckMonStr, out var deckMonIdx) || deckMonIdx < 0 || deckMonIdx >= monitors.Count)
            deckMonIdx = 0;
        ComboDeckMon.SelectedIndex = deckMonIdx;

        ComboWidgetMon.ItemsSource = monLabels;
        var w = _widgets.CurrentHudConfig;
        ComboWidgetMon.SelectedIndex = Math.Clamp(w.Monitor, 0, Math.Max(0, monitors.Count - 1));
        SelectComboByText(ComboWidgetAnchor, w.Anchor);
        SliderWidgetWidth.Value = w.Width;
        SliderWidgetOpacity.Value = w.Opacity;
        ChkWClick.IsChecked = w.ClickThrough;
        ChkWPin.IsChecked = w.PinToDesktop;
        ChkW24h.IsChecked = w.Time24h;
        ChkWSec.IsChecked = w.ShowSeconds;
        ChkWCpu.IsChecked = w.ShowCpu;
        ChkWRam.IsChecked = w.ShowRam;
        ChkWDisk.IsChecked = w.ShowDisk;
        ChkWNet.IsChecked = w.ShowNetwork;
        ChkWUp.IsChecked = w.ShowUptime;

        // Focus Terrarium Widget
        ComboFocusMon.ItemsSource = monLabels;
        var f = _widgets.CurrentFocusConfig;
        ComboFocusMon.SelectedIndex = Math.Clamp(f.Monitor, 0, Math.Max(0, monitors.Count - 1));
        SelectComboByText(ComboFocusPreset, $"{f.FocusMinutes}m / {f.BreakMinutes}m");
        ChkFClick.IsChecked = f.ClickThrough;
        ChkFPin.IsChecked = f.PinToDesktop;
        ChkFChime.IsChecked = f.ChimeEnabled;

        ChkDeckStartup.IsChecked = StartupRegistryService.IsDeckStartupEnabled();
        ChkCheckUpdatesOnLaunch.IsChecked = _db.GetSetting("updates_check_on_launch", "true").Equals("true", StringComparison.OrdinalIgnoreCase);
        TxtAppVersionBadge.Text = $"v{UpdateCheckService.GetCurrentVersionString()}  •  .NET 10 LTS";
        RenderCustomWidgetsList();

        _loading = false;
    }

    private static void SelectComboByText(ComboBox cb, string value)
    {
        for (int i = 0; i < cb.Items.Count; i++)
        {
            var text = (cb.Items[i] as ComboBoxItem)?.Content?.ToString() ?? cb.Items[i]?.ToString();
            if (string.Equals(text, value, StringComparison.OrdinalIgnoreCase))
            {
                cb.SelectedIndex = i;
                return;
            }
        }
        if (cb.Items.Count > 0) cb.SelectedIndex = 0;
    }

    private static string GetComboText(ComboBox cb, string fallback) =>
        (cb.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? cb.SelectedItem?.ToString() ?? fallback;

    private void RenderThemeCards()
    {
        ThemeSwatchesPanel.Children.Clear();
        foreach (var theme in _themes.AvailableThemes)
        {
            var th = theme;
            bool active = th.Id.Equals(_themes.ActiveTheme.Id, StringComparison.OrdinalIgnoreCase);

            var card = new Border
            {
                Width = 175,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(ThemeResourceManager.ParseColor(th.Surfaces.Panel, "#151F26")),
                BorderBrush = new SolidColorBrush(ThemeResourceManager.ParseColor(active ? th.Accents.Primary : th.Surfaces.BorderSubtle, "#5ED6C6")),
                BorderThickness = new Thickness(active ? 2 : 1),
                Cursor = System.Windows.Input.Cursors.Hand,
            };

            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = active ? $"☆ {th.Name}" : th.Name,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(ThemeResourceManager.ParseColor(th.Text.Primary, "#E2F1EF")),
                Margin = new Thickness(0, 0, 0, 6),
            });

            var dots = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var hex in new[] { th.Surfaces.Canvas, th.Accents.Primary, th.Accents.Secondary, th.Accents.WarmAlert, th.Accents.Success })
            {
                dots.Children.Add(new Border
                {
                    Width = 16,
                    Height = 10,
                    CornerRadius = new CornerRadius(3),
                    Margin = new Thickness(0, 0, 4, 0),
                    Background = new SolidColorBrush(ThemeResourceManager.ParseColor(hex, "#5ED6C6")),
                });
            }
            sp.Children.Add(dots);

            card.Child = sp;
            card.MouseLeftButtonDown += (_, _) =>
            {
                _themes.SelectTheme(th.Id);
                _db.SetSetting("theme", th.Id);
                RenderThemeCards();
                FlashStatus($"Switched theme -> {th.Name}");
            };
            ThemeSwatchesPanel.Children.Add(card);
        }
    }

    private void RefreshWatermarkPreview()
    {
        var path = _appearance.ResolveWatermarkPath();
        TxtWatermarkFile.Text = string.IsNullOrWhiteSpace(_appearance.WatermarkImagePath)
            ? "app_icon.png (default Ω >_)"
            : Path.GetFileName(path);

        if (File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 140;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                ImgWmPreview.Source = bmp;
                return;
            }
            catch { }
        }
        ImgWmPreview.Source = null;
    }

    private void CommitAppearance()
    {
        if (_loading) return;

        _appearance.Backdrop = GetComboText(ComboBackdrop, "ClearGlass");
        _appearance.GlassOpacity = Math.Round(SliderGlassOpacity.Value, 2);
        _appearance.WindowOpacity = Math.Round(SliderWindowOpacity.Value, 2);
        _appearance.AmbientStarfield = ChkAmbientStarfield.IsChecked == true;
        _appearance.ShowMediaPill = ChkShowMediaPill.IsChecked == true;
        _appearance.WallpaperAdaptiveTint = ChkWallpaperAdaptive.IsChecked == true;
        _appearance.SnapZonesEnabled = ChkSnapZones.IsChecked == true;
        _appearance.SnapZonesLayout = GetComboText(ComboSnapLayout, "priority");
        _appearance.SnapZonesGap = (int)Math.Round(SliderSnapGap.Value);
        _appearance.TerminalEngine = "CozyGlass";

        _appearance.WatermarkEnabled = ChkWatermark.IsChecked == true;
        _appearance.WatermarkOnExplorer = ChkWmExplorer.IsChecked == true;
        _appearance.WatermarkOnTerminal = ChkWmTerminal.IsChecked == true;
        _appearance.WatermarkOpacity = Math.Round(SliderWmOpacity.Value, 2);
        _appearance.WatermarkSize = Math.Round(SliderWmSize.Value);
        _appearance.WatermarkAlignment = GetComboText(ComboWmAlign, "BottomRight");

        _appearance.TerminalRetroCrt = ChkRetroCrt.IsChecked == true;
        _appearance.TerminalScanlineOpacity = Math.Round(SliderScanlines.Value, 2);
        _appearance.TerminalPhosphorGlow = Math.Round(SliderPhosphor.Value, 2);
        _appearance.TerminalFontSize = (int)Math.Round(SliderFontSize.Value);
        _appearance.StatusClock24h = ChkStatusClock24h.IsChecked == true;
        _appearance.StartupFolderMode = GetComboText(ComboStartupFolder, "Desktop");

        TxtGlassPct.Text = $"{_appearance.GlassOpacity * 100:0}%";
        TxtWinPct.Text = $"{_appearance.WindowOpacity * 100:0}%";
        TxtWmOp.Text = $"{_appearance.WatermarkOpacity * 100:0}%";
        TxtWmSz.Text = $"{_appearance.WatermarkSize:0}px";
        TxtScanPct.Text = $"{_appearance.TerminalScanlineOpacity * 100:0}%";
        TxtGlowPct.Text = $"{_appearance.TerminalPhosphorGlow * 100:0}%";
        TxtFontSz.Text = $"{_appearance.TerminalFontSize}pt";
        TxtSnapGap.Text = $"{_appearance.SnapZonesGap}px";
        RefreshStartupFolderPreview();

        DeckCustomizationStore.SaveAppearance(_db, _appearance);
        AppearanceChanged?.Invoke(this, _appearance);
        FlashStatus("☆ Appearance updated live");
    }

    private void RefreshStartupFolderPreview()
    {
        var mode = _appearance.StartupFolderMode ?? "Desktop";
        BtnBrowseStartupFolder.Visibility = mode.Equals("Custom", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
        TxtStartupFolderPreview.Text = mode.Equals("LastSession", StringComparison.OrdinalIgnoreCase)
            ? "Restores your last active folder"
            : _appearance.ResolveStartupFolder();
    }

    private void BtnBrowseStartupFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Choose Startup Landing Pad Folder",
            InitialDirectory = _appearance.ResolveStartupFolder(),
        };
        if (dlg.ShowDialog() == true && Directory.Exists(dlg.FolderName))
        {
            _appearance.StartupCustomFolder = dlg.FolderName;
            _appearance.StartupFolderMode = "Custom";
            _loading = true;
            SelectComboByText(ComboStartupFolder, "Custom");
            _loading = false;
            CommitAppearance();
            FlashStatus($"☆ Startup landing pad -> {dlg.FolderName}");
        }
    }

    private void BtnResampleWallpaper_Click(object sender, RoutedEventArgs e)
    {
        if (!_appearance.WallpaperAdaptiveTint)
        {
            _appearance.WallpaperAdaptiveTint = true;
            ChkWallpaperAdaptive.IsChecked = true;
            DeckCustomizationStore.SaveAppearance(_db, _appearance);
        }
        ResampleWallpaperRequested?.Invoke(this, EventArgs.Empty);
        FlashStatus("🌌 Re-sampled Windows wallpaper palette");
    }

    private void BtnSaveAdaptedTheme_Click(object sender, RoutedEventArgs e)
    {
        var adapted = WallpaperThemeHarmonizer.BuildHarmonizedTheme(_themes.ActiveTheme);
        if (adapted is null)
        {
            FlashStatus("! Could not read active Windows wallpaper");
            return;
        }
        adapted.Id = $"wallpaper-{DateTime.Now:HHmmss}";
        adapted.Name = $"Wallpaper {DateTime.Now:MMM dd}";
        PaletteAnalyzer.SaveThemeToDisk(adapted);
        _themes.ReloadAll(adapted.Id, notify: true);
        _db.SetSetting("theme", adapted.Id);
        RenderThemeCards();
        FlashStatus($"✨ Saved & applied '{adapted.Name}'");
    }

    private void BtnPreviewSnapZones_Click(object sender, RoutedEventArgs e)
    {
        PreviewSnapZonesRequested?.Invoke(this, (_appearance.SnapZonesLayout, _appearance.SnapZonesGap));
        FlashStatus($"⊞ Previewing '{_appearance.SnapZonesLayout}' snap zones (3s)");
    }

    private void LoadShellGreetingConfig()
    {
        string style = "saucer";
        string pilot = "";
        try
        {
            if (File.Exists(MothershipPaths.ConfigJson))
            {
                var node = JsonNode.Parse(File.ReadAllText(MothershipPaths.ConfigJson));
                var shell = node?["shell"] as JsonObject;
                if (shell is not null)
                {
                    bool show = shell["show_greeting"]?.GetValue<bool>() ?? true;
                    var rawStyle = shell["greeting_style"]?.GetValue<string>() ?? "saucer";
                    style = !show ? "off" : (rawStyle.Equals("hud", StringComparison.OrdinalIgnoreCase) ? "saucer" : rawStyle);
                    pilot = shell["pilot_name"]?.GetValue<string>() ?? "";
                }
            }
        }
        catch { }

        SelectComboByText(ComboGreetingStyle, style);
        TxtPilotName.Text = pilot;
    }

    private void SaveShellGreetingConfig()
    {
        if (_loading) return;
        try
        {
            JsonObject root;
            if (File.Exists(MothershipPaths.ConfigJson))
            {
                root = JsonNode.Parse(File.ReadAllText(MothershipPaths.ConfigJson)) as JsonObject ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            if (root["shell"] is not JsonObject shell)
            {
                shell = new JsonObject();
                root["shell"] = shell;
            }

            var chosen = GetComboText(ComboGreetingStyle, "saucer").ToLowerInvariant();
            if (chosen == "off")
            {
                shell["show_greeting"] = false;
            }
            else
            {
                shell["show_greeting"] = true;
                shell["greeting_style"] = chosen;
            }
            shell["pilot_name"] = (TxtPilotName.Text ?? "").Trim();

            var opts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(MothershipPaths.ConfigJson, root.ToJsonString(opts) + Environment.NewLine, new System.Text.UTF8Encoding(false));
            FlashStatus($"☆ Greeting set to '{chosen}' (applies to new tabs or 'mship status')");
        }
        catch (Exception ex)
        {
            FlashStatus($"! Could not save config.json: {ex.Message}");
        }
    }

    private void ShellGreeting_Changed(object sender, SelectionChangedEventArgs e) => SaveShellGreetingConfig();
    private void TxtPilotName_LostFocus(object sender, RoutedEventArgs e) => SaveShellGreetingConfig();

    private void AppearanceControl_Changed(object sender, SelectionChangedEventArgs e) => CommitAppearance();
    private void AppearanceSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => CommitAppearance();
    private void AppearanceCheck_Changed(object sender, RoutedEventArgs e) => CommitAppearance();

    private void BtnBrowseWatermark_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose Watermark PNG Image",
            Filter = "PNG & Images|*.png;*.jpg;*.jpeg;*.webp|All Files|*.*",
            InitialDirectory = MothershipPaths.AssetsDir,
        };
        if (dlg.ShowDialog() == true)
        {
            _appearance.WatermarkImagePath = dlg.FileName;
            _appearance.WatermarkEnabled = true;
            ChkWatermark.IsChecked = true;
            RefreshWatermarkPreview();
            CommitAppearance();
        }
    }

    private void BtnResetWatermark_Click(object sender, RoutedEventArgs e)
    {
        _appearance.WatermarkImagePath = "";
        _appearance.WatermarkEnabled = true;
        ChkWatermark.IsChecked = true;
        RefreshWatermarkPreview();
        CommitAppearance();
        FlashStatus("☆ Watermark -> Ω >_ Logo");
    }

    private void BtnWatermarkSakura_Click(object sender, RoutedEventArgs e) =>
        ApplyBuiltInWatermarkAsset("gold-sakura.png", "✿ Gold Sakura");

    private void BtnWatermarkSaucer_Click(object sender, RoutedEventArgs e) =>
        ApplyBuiltInWatermarkAsset("paper-saucer-logo.png", "🛸 Paper Saucer");

    private void ApplyBuiltInWatermarkAsset(string fileName, string label)
    {
        var candidates = new[]
        {
            Path.Combine(MothershipPaths.AssetsDir, fileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", fileName),
            Path.Combine(AppContext.BaseDirectory, "assets", fileName),
        };
        var path = candidates.FirstOrDefault(File.Exists);
        if (string.IsNullOrWhiteSpace(path))
        {
            FlashStatus($"! Watermark asset '{fileName}' not found");
            return;
        }
        _appearance.WatermarkImagePath = path;
        _appearance.WatermarkEnabled = true;
        ChkWatermark.IsChecked = true;
        RefreshWatermarkPreview();
        CommitAppearance();
        FlashStatus($"☆ Watermark -> {label}");
    }

    private void BtnOpenPaperSaucer_Click(object sender, RoutedEventArgs e) => OpenExternalUrl("https://papersaucer.com");
    private void BtnOpenMelodySite_Click(object sender, RoutedEventArgs e) => OpenExternalUrl("https://melodyhsong.com");
    private void BtnOpenMelodyGithub_Click(object sender, RoutedEventArgs e) => OpenExternalUrl("https://github.com/melodyhsong");

    private static void OpenExternalUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }

    private void BtnEditTheme_Click(object sender, RoutedEventArgs e)
    {
        var path = Path.Combine(MothershipPaths.ThemesDir, $"{_themes.ActiveTheme.Id}.json");
        if (File.Exists(path))
            OpenFileInEditorRequested?.Invoke(this, path);
    }

    private void BtnSyncWtCrt_Click(object sender, RoutedEventArgs e)
    {
        var (ok, msg) = WindowsTerminalSyncService.SyncRetroAndGlassToWindowsTerminal(_appearance);
        FlashStatus(ok ? $"✓ {msg}" : $"! {msg}");
    }

    // ------------------------------------------------------------------
    // LEFT SIDEBAR & DOCKED WORKSPACES EDITOR
    // ------------------------------------------------------------------
    private void SidebarSection_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _sidebar.ShowShellConsoles = ChkSbShells.IsChecked == true;
        _sidebar.ShowDockedWorkspaces = ChkSbDock.IsChecked == true;
        _sidebar.ShowCustomShortcuts = ChkSbShortcuts.IsChecked == true;
        _sidebar.ShowWidgetControls = ChkSbWidget.IsChecked == true;
        DeckCustomizationStore.SaveSidebar(_db, _sidebar);
        SidebarChanged?.Invoke(this, _sidebar);
        FlashStatus("☆ Sidebar sections updated");
    }

    private void RenderDockEditor()
    {
        DockEditorList.Children.Clear();
        var projects = WorkspaceDataLoader.LoadDockedProjects();

        for (int i = 0; i < projects.Count; i++)
        {
            int idx = i;
            var p = projects[i];
            var row = new Border
            {
                Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 5),
            };

            var dp = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Right);

            var up = MakeMiniBtn("↑", () => MoveDockProject(idx, -1));
            var dn = MakeMiniBtn("↓", () => MoveDockProject(idx, +1));
            var rm = MakeMiniBtn("✕", () => RemoveDockProject(idx));
            btns.Children.Add(up);
            btns.Children.Add(dn);
            btns.Children.Add(rm);
            dp.Children.Add(btns);

            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold, FontSize = 11.5 });
            info.Children.Add(new TextBlock
            {
                Text = p.Path,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            dp.Children.Add(info);

            row.Child = dp;
            DockEditorList.Children.Add(row);
        }
    }

    private void BtnAddDockProject_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose Workspace Folder to Pin to Sidebar" };
        if (dlg.ShowDialog() != true) return;

        var path = dlg.FolderName;
        var name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf.ToLowerInvariant() : "workspace";
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        projects.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        projects.Add(new DockProject { Name = name, Path = path, Description = "" });
        WorkspaceDataLoader.SaveDockedProjects(projects);
        RenderDockEditor();
        DockProjectsChanged?.Invoke(this, EventArgs.Empty);
        FlashStatus($"☆ Pinned '{name}' to sidebar");
    }

    private void MoveDockProject(int idx, int delta)
    {
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        int target = idx + delta;
        if (target < 0 || target >= projects.Count) return;
        (projects[idx], projects[target]) = (projects[target], projects[idx]);
        WorkspaceDataLoader.SaveDockedProjects(projects);
        RenderDockEditor();
        DockProjectsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RemoveDockProject(int idx)
    {
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        if (idx < 0 || idx >= projects.Count) return;
        projects.RemoveAt(idx);
        WorkspaceDataLoader.SaveDockedProjects(projects);
        RenderDockEditor();
        DockProjectsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RenderShortcutEditor()
    {
        ShortcutEditorList.Children.Clear();
        for (int i = 0; i < _sidebar.CustomShortcuts.Count; i++)
        {
            int idx = i;
            var sc = _sidebar.CustomShortcuts[i];
            var row = new Border
            {
                Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 5, 6, 5),
                Margin = new Thickness(0, 0, 0, 5),
            };

            var dp = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Right);
            btns.Children.Add(MakeMiniBtn("↑", () => MoveShortcut(idx, -1)));
            btns.Children.Add(MakeMiniBtn("↓", () => MoveShortcut(idx, +1)));
            btns.Children.Add(MakeMiniBtn("✕", () => RemoveShortcut(idx)));
            dp.Children.Add(btns);

            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = $"{sc.Icon} {sc.Label}  [{sc.Kind}]", FontWeight = FontWeights.SemiBold, FontSize = 11.5 });
            info.Children.Add(new TextBlock
            {
                Text = sc.Target,
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            dp.Children.Add(info);

            row.Child = dp;
            ShortcutEditorList.Children.Add(row);
        }
    }

    private void BtnAddShortcut_Click(object sender, RoutedEventArgs e)
    {
        var label = TxtNewScLabel.Text.Trim();
        var target = TxtNewScTarget.Text.Trim();
        if (string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(target))
        {
            FlashStatus("! Enter a label and target command/path");
            return;
        }

        _sidebar.CustomShortcuts.Add(new SidebarShortcut
        {
            Icon = string.IsNullOrWhiteSpace(TxtNewScIcon.Text) ? "☆" : TxtNewScIcon.Text.Trim(),
            Label = label,
            Kind = GetComboText(ComboNewScKind, "ps7"),
            Target = target,
        });
        TxtNewScLabel.Text = "";
        TxtNewScTarget.Text = "";
        DeckCustomizationStore.SaveSidebar(_db, _sidebar);
        RenderShortcutEditor();
        SidebarChanged?.Invoke(this, _sidebar);
        FlashStatus($"☆ Added '{label}' to sidebar");
    }

    private void MoveShortcut(int idx, int delta)
    {
        int target = idx + delta;
        if (target < 0 || target >= _sidebar.CustomShortcuts.Count) return;
        (_sidebar.CustomShortcuts[idx], _sidebar.CustomShortcuts[target]) = (_sidebar.CustomShortcuts[target], _sidebar.CustomShortcuts[idx]);
        DeckCustomizationStore.SaveSidebar(_db, _sidebar);
        RenderShortcutEditor();
        SidebarChanged?.Invoke(this, _sidebar);
    }

    private void RemoveShortcut(int idx)
    {
        if (idx < 0 || idx >= _sidebar.CustomShortcuts.Count) return;
        _sidebar.CustomShortcuts.RemoveAt(idx);
        DeckCustomizationStore.SaveSidebar(_db, _sidebar);
        RenderShortcutEditor();
        SidebarChanged?.Invoke(this, _sidebar);
    }

    private Button MakeMiniBtn(string text, Action onClick)
    {
        var b = new Button
        {
            Content = text,
            Style = (Style)Resources["SetBtn"],
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(2, 0, 0, 0),
            FontSize = 10,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    // ------------------------------------------------------------------
    // WIDGET & STARTUP SETTINGS
    // ------------------------------------------------------------------
    private void CommitWidgetSettings()
    {
        if (_loading) return;
        var w = _widgets.CurrentHudConfig;
        if (ComboWidgetMon.SelectedIndex >= 0) w.Monitor = ComboWidgetMon.SelectedIndex;
        w.Anchor = GetComboText(ComboWidgetAnchor, "top-right");
        w.Width = (int)Math.Round(SliderWidgetWidth.Value);
        w.Opacity = Math.Round(SliderWidgetOpacity.Value, 2);
        w.ClickThrough = ChkWClick.IsChecked == true;
        w.PinToDesktop = ChkWPin.IsChecked == true;
        w.Time24h = ChkW24h.IsChecked == true;
        w.ShowSeconds = ChkWSec.IsChecked == true;
        w.ShowCpu = ChkWCpu.IsChecked == true;
        w.ShowRam = ChkWRam.IsChecked == true;
        w.ShowDisk = ChkWDisk.IsChecked == true;
        w.ShowNetwork = ChkWNet.IsChecked == true;
        w.ShowUptime = ChkWUp.IsChecked == true;
        _widgets.SaveHudConfig(w, applyLive: true);
        FlashStatus("☆ Widget updated live");
    }

    private void ComboDeckMon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ComboDeckMon.SelectedIndex < 0) return;
        DeckMonitorSelected?.Invoke(this, ComboDeckMon.SelectedIndex);
        FlashStatus($"☆ Command Deck docked to screen {ComboDeckMon.SelectedIndex + 1}");
    }

    private void BtnSnapDeckNow_Click(object sender, RoutedEventArgs e)
    {
        if (ComboDeckMon.SelectedIndex < 0) return;
        DeckMonitorSelected?.Invoke(this, ComboDeckMon.SelectedIndex);
        FlashStatus($"☆ Snapped Command Deck to screen {ComboDeckMon.SelectedIndex + 1}");
    }

    private void WidgetSetting_Changed(object sender, SelectionChangedEventArgs e) => CommitWidgetSettings();
    private void WidgetSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => CommitWidgetSettings();
    private void WidgetCheck_Changed(object sender, RoutedEventArgs e) => CommitWidgetSettings();

    private void BtnSettingsToggleWidget_Click(object sender, RoutedEventArgs e)
    {
        _widgets.ToggleHud();
        FlashStatus(_widgets.CurrentHudConfig.Enabled ? "☆ Desktop Widget shown" : "☆ Desktop Widget hidden");
    }

    private void CommitFocusSettings()
    {
        if (_loading) return;
        var f = _widgets.CurrentFocusConfig;
        if (ComboFocusMon.SelectedIndex >= 0) f.Monitor = ComboFocusMon.SelectedIndex;
        var preset = GetComboText(ComboFocusPreset, "25m / 5m");
        (f.FocusMinutes, f.BreakMinutes) = preset switch
        {
            "50m / 10m" => (50, 10),
            "15m / 3m" => (15, 3),
            "45m / 15m" => (45, 15),
            _ => (25, 5),
        };
        f.ClickThrough = ChkFClick.IsChecked == true;
        f.PinToDesktop = ChkFPin.IsChecked == true;
        f.ChimeEnabled = ChkFChime.IsChecked == true;
        _widgets.SaveFocusConfig(f, applyLive: true);
        FlashStatus("🌱 Focus Terrarium updated live");
    }

    private void FocusSetting_Changed(object sender, SelectionChangedEventArgs e) => CommitFocusSettings();
    private void FocusCheck_Changed(object sender, RoutedEventArgs e) => CommitFocusSettings();

    private void RenderCustomWidgetsList()
    {
        CustomWidgetsPanel.Children.Clear();
        var list = _widgets.GetCustomWidgets();
        if (list.Count == 0)
        {
            CustomWidgetsPanel.Children.Add(new TextBlock
            {
                Text = "No sideloaded widgets in widgets/custom/ yet. Click '+ Web Widget' or '+ Script Widget' to create one!",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                Margin = new Thickness(2, 2, 0, 4),
            });
            return;
        }

        foreach (var cw in list)
        {
            var w = cw;
            bool running = _widgets.IsCustomWidgetRunning(w.Id) || w.Enabled;

            var row = new Border
            {
                Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources[running ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 6),
            };

            var dp = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actions, Dock.Right);

            var btnShow = new Button
            {
                Content = running ? "■ Hide" : "▶ Show",
                Style = (Style)Resources[running ? "SetAccentBtn" : "SetBtn"],
                Padding = new Thickness(9, 2, 9, 2),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 4, 0),
            };
            btnShow.Click += (_, _) => { _widgets.ToggleCustomWidget(w.Id); RenderCustomWidgetsList(); };

            var btnLock = new Button
            {
                Content = w.ClickThrough ? "🔒 Locked" : "✥ Drag",
                Style = (Style)Resources["SetBtn"],
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 4, 0),
            };
            btnLock.Click += (_, _) => { _widgets.ToggleCustomWidgetClickThrough(w.Id); RenderCustomWidgetsList(); };

            var btnPin = new Button
            {
                Content = w.PinToDesktop ? "📌 Desk" : "Top",
                Style = (Style)Resources["SetBtn"],
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 4, 0),
            };
            btnPin.Click += (_, _) => { _widgets.ToggleCustomWidgetPin(w.Id); RenderCustomWidgetsList(); };

            var btnEdit = new Button
            {
                Content = "⚒ Forge",
                Style = (Style)Resources["SetBtn"],
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 10.5,
                ToolTip = $"Edit {w.Entry} live in Forge IDE",
            };
            btnEdit.Click += (_, _) =>
            {
                if (File.Exists(w.EntryFullPath))
                    OpenFileInEditorRequested?.Invoke(this, w.EntryFullPath);
            };

            actions.Children.Add(btnShow);
            actions.Children.Add(btnLock);
            actions.Children.Add(btnPin);
            actions.Children.Add(btnEdit);
            dp.Children.Add(actions);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var kindTag = w.IsWeb ? "[WEB]" : "[SCRIPT]";
            info.Children.Add(new TextBlock
            {
                Text = $"{kindTag}  {w.Name}",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
            });
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(w.Description) ? w.Entry : $"{w.Description}  •  {w.Entry}",
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 9.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            dp.Children.Add(info);

            row.Child = dp;
            CustomWidgetsPanel.Children.Add(row);
        }
    }

    private void BtnNewWebWidget_Click(object sender, RoutedEventArgs e)
    {
        var created = _widgets.ScaffoldCustomWidget($"Web Widget {DateTime.Now:HHmm}", isWeb: true);
        RenderCustomWidgetsList();
        FlashStatus($"🧩 Created Web Widget '{created.Name}' — editing in Forge!");
        if (File.Exists(created.EntryFullPath))
            OpenFileInEditorRequested?.Invoke(this, created.EntryFullPath);
    }

    private void BtnNewScriptWidget_Click(object sender, RoutedEventArgs e)
    {
        var created = _widgets.ScaffoldCustomWidget($"Script Widget {DateTime.Now:HHmm}", isWeb: false);
        RenderCustomWidgetsList();
        FlashStatus($"🧩 Created Script Widget '{created.Name}' — editing in Forge!");
        if (File.Exists(created.EntryFullPath))
            OpenFileInEditorRequested?.Invoke(this, created.EntryFullPath);
    }

    private void BtnOpenCustomWidgetsFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_widgets.CustomWidgetsDir);
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{_widgets.CustomWidgetsDir}\"") { UseShellExecute = true }); } catch { }
    }

    private void BtnRescanCustomWidgets_Click(object sender, RoutedEventArgs e)
    {
        _widgets.ReloadCustomWidgetConfigs();
        RenderCustomWidgetsList();
        FlashStatus($"↻ Rescanned {_widgets.GetCustomWidgets().Count} sideloaded custom widget(s)");
    }

    private void BtnSettingsToggleFocus_Click(object sender, RoutedEventArgs e)
    {
        _widgets.ToggleFocusWidget();
        FlashStatus(_widgets.CurrentFocusConfig.Enabled ? "🌱 Focus Terrarium shown" : "🌱 Focus Terrarium hidden");
    }

    private void ChkDeckStartup_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var exe = Environment.ProcessPath ?? "";
        bool enable = ChkDeckStartup.IsChecked == true;
        bool ok = StartupRegistryService.SetDeckStartup(enable, exe);
        FlashStatus(ok ? (enable ? "✓ Command Deck added to Windows Startup" : "✓ Removed from Windows Startup") : "! Startup update failed");
    }

    private async void BtnSettingsProbePs_Click(object sender, RoutedEventArgs e)
    {
        BtnSettingsProbePs.IsEnabled = false;
        TxtSettingsProbeOutput.Text = "Probing PowerShell 7.6 (in-proc) + Windows PowerShell 5.1 (out-of-proc worker)...";
        try
        {
            var r7 = await _psRouter.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.PowerShell7);
            var r5 = await _psRouter.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.WindowsPowerShell51);

            var s7 = r7.Success ? $"✓ PS 7 (in-proc):   {r7.Output}  ({r7.Duration.TotalMilliseconds:0}ms)" : $"✕ PS 7 err: {r7.Errors}";
            var s5 = r5.Success ? $"✓ PS 5.1 (worker):  {r5.Output}  ({r5.Duration.TotalMilliseconds:0}ms)" : $"✕ PS 5.1 err: {r5.Errors}";
            TxtSettingsProbeOutput.Text = $"{s7}\n{s5}";
            FlashStatus(r7.Success && r5.Success ? "✓ Dual PowerShell Router healthy" : "! Dual PS probe reported an error");
        }
        finally
        {
            BtnSettingsProbePs.IsEnabled = true;
        }
    }

    private void BtnExportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export Møthership Ω Ship Profile",
            Filter = "Møthership Ship Profile (*.mship-profile.zip)|*.mship-profile.zip|ZIP Archive (*.zip)|*.zip",
            FileName = $"Mothership_Profile_{DateTime.Now:yyyyMMdd}.mship-profile.zip",
        };
        if (dlg.ShowDialog() != true) return;

        var res = ShipProfileService.ExportProfile(_db, dlg.FileName, includeDockedWorkspaces: ChkProfileIncludeDock.IsChecked == true);
        FlashStatus(res.Success ? $"📦 {res.Message}" : $"! {res.Message}");
    }

    private void BtnImportProfile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Import Møthership Ω Ship Profile",
            Filter = "Møthership Ship Profile (*.mship-profile.zip;*.zip)|*.mship-profile.zip;*.zip|All Files|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        var res = ShipProfileService.ImportProfile(_db, dlg.FileName);
        if (res.Success)
        {
            ProfileImported?.Invoke(this, EventArgs.Empty);
            LoadAllFields();
            FlashStatus($"📥 {res.Message}");
        }
        else
        {
            FlashStatus($"! {res.Message}");
        }
    }

    private void BtnOpenUserDataFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = MothershipPaths.AppDataDir;
        Directory.CreateDirectory(dir);
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true }); } catch { }
    }

    private void BtnRerunOnboarding_Click(object sender, RoutedEventArgs e)
    {
        ShowOnboardingRequested?.Invoke(this, EventArgs.Empty);
    }

    private void ChkHolodeckCrt_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = ChkHolodeckCrt.IsChecked == true;
        _db.SetSetting("holodeck_crt_enabled", on ? "true" : "false");
        HolodeckCrtChanged?.Invoke(this, on);
        FlashStatus(on ? "📡 Holodeck CRT screen effect enabled" : "📡 Holodeck CRT screen effect disabled");
    }

    private void ChkCheckUpdatesOnLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool enabled = ChkCheckUpdatesOnLaunch.IsChecked == true;
        _db.SetSetting("updates_check_on_launch", enabled ? "true" : "false");
        if (enabled)
            _db.SetSetting("updates_skipped_version", "");
        FlashStatus(enabled ? "🛸 Launch update toast notifications enabled" : "Launch update notifications disabled");
    }

    private async void BtnCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckUpdates.IsEnabled = false;
        BtnDownloadUpdate.Visibility = Visibility.Collapsed;
        BtnOpenRelease.Visibility = Visibility.Collapsed;
        TxtUpdateStatus.Text = "Checking GitHub Releases...";
        try
        {
            var res = await UpdateCheckService.CheckLatestAsync();
            _latestUpdateResult = res;
            _latestReleaseUrl = res.ReleaseUrl;
            TxtUpdateStatus.Text = res.Message;
            BtnOpenRelease.Visibility = res.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
            BtnDownloadUpdate.Visibility = (res.UpdateAvailable && !string.IsNullOrWhiteSpace(res.InstallerDownloadUrl))
                ? Visibility.Visible
                : Visibility.Collapsed;
            FlashStatus(res.Message);
        }
        finally
        {
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    private void BtnDownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_latestUpdateResult is not null)
            DownloadUpdateRequested?.Invoke(this, _latestUpdateResult);
    }

    private void BtnOpenRelease_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_latestReleaseUrl) { UseShellExecute = true }); } catch { }
    }

    private void FlashStatus(string msg) => TxtSaveFeedback.Text = msg;
}
