using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using EasyWindowsTerminalControl;
using Microsoft.Win32;
using Mothership.Core;
using Mothership.Explorer;
using Mothership.PowerShell;
using Mothership.Telemetry;
using Mothership.Widgets;
using Mothership.Win32;

namespace Mothership.App;

public partial class MainWindow : Window
{
    private readonly ThemeService _themes;
    private readonly MothershipDatabase _db;
    private readonly PowerShellRouter _psRouter;
    private readonly SystemTelemetryService _telemetry;
    private readonly WidgetHostService _widgets;
    private readonly Action _summonLauncher;

    private AppearanceSettings _appearance;
    private SidebarConfig _sidebar;
    private ImpactMapView? _impactMapView;
    private SettingsView? _settingsView;
    private TerminalCrtOverlay? _crtOverlay;

    private List<MonitorDescriptor> _monitors = [];
    private GlobalHotkeyRegistration? _hotkey;
    private bool _isInitializing = true;
    private bool _allowClose;
    private string _layoutMode = "split";

    public MainWindow(
        ThemeService themes,
        MothershipDatabase db,
        PowerShellRouter psRouter,
        SystemTelemetryService telemetry,
        WidgetHostService widgets,
        AppearanceSettings appearance,
        Action summonLauncher)
    {
        InitializeComponent();
        _themes = themes;
        _db = db;
        _psRouter = psRouter;
        _telemetry = telemetry;
        _widgets = widgets;
        _appearance = appearance;
        _sidebar = DeckCustomizationStore.LoadSidebar(_db);
        _summonLauncher = summonLauncher;

        _themes.ThemeChanged += OnThemeChanged;
        _widgets.HudConfigChanged += (_, _) => Dispatcher.Invoke(RefreshWidgetControls);

        LocationChanged += (_, _) => SyncCrtOverlay();
        SizeChanged += (_, _) => SyncCrtOverlay();
        StateChanged += (_, _) => SyncCrtOverlay();
        IsVisibleChanged += (_, _) => SyncCrtOverlay();

        DeckExplorer.AttachDatabase(_db);
        DeckExplorer.SyncActiveTerminalRequested += (_, dir) => SyncActiveTerminalToDirectory(dir);
        DeckExplorer.OpenTerminalActionRequested += (_, req) =>
        {
            if (_layoutMode is "explorer" or "settings")
                ApplyLayoutMode("split");
            OpenTerminalTab(req.Runtime, req.WorkingDirectory, req.TabTitle, req.CommandToRun);
        };
        DeckExplorer.OpenInEditorRequested += (_, file) => OpenFileInEditor(file);
        DeckExplorer.CurrentDirectoryChanged += (_, _) => UpdateStatusBar();

        DeckEditor.GetActiveThemePath = () => Path.Combine(MothershipPaths.ThemesDir, $"{_themes.ActiveTheme.Id}.json");
        DeckEditor.GetWidgetConfigPath = () => _widgets.HudConfigPath;
        DeckEditor.RunScriptRequested += (_, req) => OpenTerminalTab(req.Runtime, req.Directory, req.TabTitle, req.Command);
        DeckEditor.FileSaved += (_, savedPath) => UpdateStatusBar($"Saved {Path.GetFileName(savedPath)} (live hot-reload active)");
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    public void ShowAndFocus()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        MonitorService.BringToFront(hwnd);
        Activate();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    public void OpenFileInEditor(string filePath)
    {
        ShowAndFocus();
        DeckEditor.OpenFile(filePath);
        ApplyLayoutMode("editor");
    }

    public void OpenDirectoryInExplorer(string path)
    {
        ShowAndFocus();
        if (_layoutMode is "terminal" or "impact" or "editor" or "settings")
            ApplyLayoutMode("split");
        DeckExplorer.NavigateTo(path);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadMonitorsAndDock();
        LoadThemeSelector();
        LoadDockedProjects();
        ApplySidebarConfig();
        RegisterGlobalHotkey();
        RefreshWidgetControls();

        // Create owned click-through CRT scanline / phosphor glow / watermark overlay
        _crtOverlay = new TerminalCrtOverlay { Owner = this };

        ApplyAppearanceLive(_appearance);

        var savedLayout = _db.GetSetting("deck_layout", "split");
        ApplyLayoutMode(savedLayout);

        var savedDual = _db.GetSetting("dual_pane", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
        ApplyDualPane(savedDual);

        OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, "Ω PS7");
        _isInitializing = false;
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void ApplyAppearanceLive(AppearanceSettings appearance)
    {
        _appearance = appearance;
        ThemeResourceManager.Apply(_themes.ActiveTheme, _appearance);

        // Windows 11 DWM Acrylic / Mica frosted glass backdrop
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            var kind = _appearance.Backdrop switch
            {
                "Mica" => BackdropKind.Mica,
                "MicaAlt" => BackdropKind.MicaAlt,
                "Solid" => BackdropKind.Solid,
                _ => BackdropKind.Acrylic,
            };
            DwmBackdropService.ApplyBackdrop(hwnd, kind);
        }

        Opacity = Math.Clamp(_appearance.WindowOpacity, 0.70, 1.0);
        DeckExplorer.ApplyWatermark(_appearance);

        foreach (var item in TerminalTabs.Items)
        {
            if (item is TabItem tab && tab.Tag is EasyTerminalControl ctrl)
                TerminalTabHost.ApplyTheme(ctrl, _themes.ActiveTheme, _appearance);
        }

        _crtOverlay?.ApplySettings(_appearance, _themes.ActiveTheme);
        SyncCrtOverlay();
        UpdateStatusBar();
    }

    private void SyncCrtOverlay()
    {
        if (_crtOverlay is null) return;
        bool wantOverlay = (_appearance.TerminalRetroCrt || (_appearance.WatermarkEnabled && _appearance.WatermarkOnTerminal)) &&
                           TerminalPanel.Visibility == Visibility.Visible &&
                           TerminalTabs.Items.Count > 0;
        _crtOverlay.SyncBoundsToElement(TerminalPanel, wantOverlay);
    }

    private void ApplySidebarConfig()
    {
        SecShellConsoles.Visibility = _sidebar.ShowShellConsoles ? Visibility.Visible : Visibility.Collapsed;
        SecDockedWorkspaces.Visibility = _sidebar.ShowDockedWorkspaces ? Visibility.Visible : Visibility.Collapsed;
        SecCustomShortcuts.Visibility = _sidebar.ShowCustomShortcuts ? Visibility.Visible : Visibility.Collapsed;
        SecWidgetControls.Visibility = _sidebar.ShowWidgetControls ? Visibility.Visible : Visibility.Collapsed;
        SecPsRouter.Visibility = _sidebar.ShowPsRouter ? Visibility.Visible : Visibility.Collapsed;

        CustomShortcutsList.ItemsSource = null;
        CustomShortcutsList.ItemsSource = _sidebar.CustomShortcuts;
    }

    private ImpactMapView EnsureImpactMap()
    {
        if (_impactMapView is null)
        {
            _impactMapView = new ImpactMapView(_telemetry);
            _impactMapView.OpenFolderRequested += (_, dir) => OpenDirectoryInExplorer(dir);
            _impactMapView.InspectInPowerShellRequested += (_, req) =>
                OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, req.Title, req.PsCommand);
            ImpactMapHost.Content = _impactMapView;
        }
        return _impactMapView;
    }

    private SettingsView EnsureSettingsView()
    {
        if (_settingsView is null)
        {
            _settingsView = new SettingsView(_themes, _db, _widgets, _appearance, _sidebar);
            _settingsView.AppearanceChanged += (_, app) => ApplyAppearanceLive(app);
            _settingsView.SidebarChanged += (_, sb) =>
            {
                _sidebar = sb;
                ApplySidebarConfig();
            };
            _settingsView.DockProjectsChanged += (_, _) => LoadDockedProjects();
            _settingsView.OpenFileInEditorRequested += (_, path) => OpenFileInEditor(path);
            SettingsHost.Content = _settingsView;
        }
        else
        {
            _settingsView.LoadAllFields();
        }
        return _settingsView;
    }

    private void ApplyLayoutMode(string mode)
    {
        _layoutMode = mode switch
        {
            "explorer" => "explorer",
            "terminal" => "terminal",
            "impact" => "impact",
            "editor" => "editor",
            "settings" => "settings",
            _ => "split",
        };

        var accent = (Style)Resources["AccentButton"];
        var cozy = (Style)Resources["CozyButton"];
        BtnModeSplit.Style = _layoutMode == "split" ? accent : cozy;
        BtnModeExplorer.Style = _layoutMode == "explorer" ? accent : cozy;
        BtnModeTerminal.Style = _layoutMode == "terminal" ? accent : cozy;
        BtnModeImpact.Style = _layoutMode == "impact" ? accent : cozy;
        BtnModeEditor.Style = _layoutMode == "editor" ? accent : cozy;
        BtnModeSettings.Style = _layoutMode == "settings" ? accent : cozy;

        DeckExplorer.Visibility = (_layoutMode is "split" or "explorer") ? Visibility.Visible : Visibility.Collapsed;
        ImpactMapHost.Visibility = _layoutMode == "impact" ? Visibility.Visible : Visibility.Collapsed;
        DeckEditor.Visibility = _layoutMode == "editor" ? Visibility.Visible : Visibility.Collapsed;
        SettingsHost.Visibility = _layoutMode == "settings" ? Visibility.Visible : Visibility.Collapsed;

        if (_layoutMode == "impact")
            _ = EnsureImpactMap().RefreshAsync();
        else if (_layoutMode == "settings")
            EnsureSettingsView();

        if (_layoutMode is "explorer" or "settings")
        {
            TopWorkspaceHost.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Collapsed;
            TopWorkspaceRow.Height = new GridLength(1, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(0);
        }
        else if (_layoutMode == "terminal")
        {
            TopWorkspaceHost.Visibility = Visibility.Collapsed;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Visible;
            TopWorkspaceRow.Height = new GridLength(0);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            TopWorkspaceHost.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Visible;
            TerminalPanel.Visibility = Visibility.Visible;
            TopWorkspaceRow.Height = new GridLength(_layoutMode == "editor" ? 1.45 : 1.18, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(8);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }

        if (!_isInitializing && _layoutMode != "settings")
            _db.SetSetting("deck_layout", _layoutMode);

        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void ApplyDualPane(bool enabled)
    {
        DeckExplorer.SetDualPane(enabled);
        BtnToggleDual.Style = (Style)Resources[enabled ? "AccentButton" : "CozyButton"];
        if (enabled && _layoutMode is "terminal" or "impact" or "editor" or "settings")
            ApplyLayoutMode("split");
        if (!_isInitializing)
            _db.SetSetting("dual_pane", enabled ? "true" : "false");
    }

    private void RefreshWidgetControls()
    {
        var cfg = _widgets.CurrentHudConfig;
        bool running = _widgets.IsHudRunning || cfg.Enabled;
        BtnWidgetToggle.Content = running ? "■ Hide Telemetry Widget" : "▶ Show Telemetry Widget";
        BtnWidgetToggle.Style = (Style)Resources[running ? "AccentButton" : "CozyButton"];
        BtnWidgetDrag.Content = cfg.ClickThrough ? "🔒 Locked" : "✥ Dragging";
        BtnWidgetPin.Content = cfg.PinToDesktop ? "📌 Desktop" : "Topmost";
    }

    private void SyncActiveTerminalToDirectory(string dir)
    {
        if (_layoutMode is "explorer" or "settings")
            ApplyLayoutMode("split");

        if (TerminalTabs.SelectedItem is TabItem { Tag: EasyTerminalControl ctrl } && ctrl.ConPTYTerm is not null)
        {
            try
            {
                var escaped = dir.Replace("'", "''");
                var cmd = $"Set-Location -LiteralPath '{escaped}'\r";
                ctrl.ConPTYTerm.WriteToTerm(cmd.AsSpan());
                UpdateStatusBar($"Synced active terminal -> {dir}");
                return;
            }
            catch { }
        }

        OpenTerminalTab(TerminalProfileKind.PowerShell7, dir, $"Ω {Path.GetFileName(dir.TrimEnd('\\'))}");
    }

    private void RegisterGlobalHotkey()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        _hotkey = GlobalHotkeyRegistration.RegisterLauncherHotkey(hwnd);
        TxtHotkeyBadge.Text = $"  {_hotkey.DisplayBinding}";
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == GlobalHotkeyRegistration.WmHotKey)
        {
            _summonLauncher();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void LoadMonitorsAndDock()
    {
        _monitors = MonitorService.GetMonitors();
        ComboMonitor.ItemsSource = _monitors.Select(m => m.Label).ToList();

        var savedIdxStr = _db.GetSetting("dock_monitor", _monitors.Count > 1 ? "1" : "0");
        if (!int.TryParse(savedIdxStr, out var monIdx) || monIdx < 0 || monIdx >= _monitors.Count)
            monIdx = _monitors.Count > 1 ? 1 : 0;

        ComboMonitor.SelectedIndex = monIdx;
        SnapToMonitor(monIdx);
    }

    public void SnapToMonitor(int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count)
            return;

        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        MonitorService.DockWindowToMonitor(hwnd, _monitors[monitorIndex], margin: 12);
        _db.SetSetting("dock_monitor", monitorIndex.ToString());
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void LoadThemeSelector()
    {
        var themes = _themes.AvailableThemes;
        ComboTheme.ItemsSource = themes.Select(t => t.Name).ToList();
        var activeIdx = themes.ToList().FindIndex(t => t.Id.Equals(_themes.ActiveTheme.Id, StringComparison.OrdinalIgnoreCase));
        ComboTheme.SelectedIndex = activeIdx >= 0 ? activeIdx : 0;
    }

    private void LoadDockedProjects()
    {
        DockItemsList.ItemsSource = null;
        DockItemsList.ItemsSource = WorkspaceDataLoader.LoadDockedProjects();
        DeckExplorer.RefreshFavorites();
    }

    public void OpenTerminalTab(TerminalProfileKind kind, string? workingDirectory, string? customTitle = null, string? initialCommand = null)
    {
        var title = customTitle ?? kind switch
        {
            TerminalProfileKind.PowerShell7 => "Ω PS7",
            TerminalProfileKind.PowerShell51 => "PS 5.1",
            TerminalProfileKind.Python => "Python",
            _ => "CMD",
        };

        var termControl = TerminalTabHost.CreateTerminalControl(kind, workingDirectory, _themes.ActiveTheme, initialCommand, _appearance);

        var headerPanel = new StackPanel { Orientation = Orientation.Horizontal };
        headerPanel.Children.Add(new TextBlock
        {
            Text = title,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });

        var tab = new TabItem
        {
            Header = headerPanel,
            Content = termControl,
            Tag = termControl,
        };

        var closeBtn = new Button
        {
            Content = "×",
            Width = 18,
            Height = 18,
            Padding = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = (System.Windows.Media.Brush)Application.Current.Resources["BrushTextMuted"],
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        closeBtn.Click += (_, _) => CloseTerminalTab(tab);
        headerPanel.Children.Add(closeBtn);

        TerminalTabs.Items.Add(tab);
        TerminalTabs.SelectedItem = tab;
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void CloseTerminalTab(TabItem tab)
    {
        if (tab.Tag is EasyTerminalControl ctrl)
        {
            try { ctrl.ConPTYTerm?.StopExternalTermOnly(); } catch { }
            try { ctrl.DisconnectConPTYTerm(); } catch { }
        }
        TerminalTabs.Items.Remove(tab);
        UpdateStatusBar();
        Dispatcher.BeginInvoke(SyncCrtOverlay);
    }

    private void OnThemeChanged(object? sender, ThemeDefinition theme)
    {
        Dispatcher.Invoke(() =>
        {
            ApplyAppearanceLive(_appearance);
            _isInitializing = true;
            LoadThemeSelector();
            _isInitializing = false;
            UpdateStatusBar();
        });
    }

    private void UpdateStatusBar(string? transientNote = null)
    {
        var monLabel = (ComboMonitor.SelectedIndex >= 0 && ComboMonitor.SelectedIndex < _monitors.Count)
            ? _monitors[ComboMonitor.SelectedIndex].Label
            : "Display 1";
        var crtTag = _appearance.TerminalRetroCrt ? "CRT ON" : "CRT OFF";
        var note = string.IsNullOrWhiteSpace(transientNote) ? $"{_appearance.Backdrop} • {crtTag} • {TerminalTabs.Items.Count} tab(s)" : transientNote;
        TxtStatusLeft.Text = $"☆ {_themes.ActiveTheme.Name}  •  {monLabel}  •  {note}";
    }

    private void TerminalPanel_SizeChanged(object sender, SizeChangedEventArgs e) => SyncCrtOverlay();

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            SnapToMonitor(Math.Max(0, ComboMonitor.SelectedIndex));
        else if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void ComboMonitor_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ComboMonitor.SelectedIndex < 0) return;
        SnapToMonitor(ComboMonitor.SelectedIndex);
    }

    private void ComboTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || ComboTheme.SelectedIndex < 0) return;
        var themes = _themes.AvailableThemes;
        if (ComboTheme.SelectedIndex < themes.Count)
        {
            var chosen = themes[ComboTheme.SelectedIndex];
            _themes.SelectTheme(chosen.Id);
            _db.SetSetting("theme", chosen.Id);
        }
    }

    private void BtnModeSplit_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("split");
    private void BtnModeExplorer_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("explorer");
    private void BtnModeTerminal_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("terminal");
    private void BtnModeImpact_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("impact");
    private void BtnModeEditor_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("editor");
    private void BtnModeSettings_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("settings");
    private void BtnEditSidebar_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("settings");
    private void BtnToggleDual_Click(object sender, RoutedEventArgs e) => ApplyDualPane(!DeckExplorer.IsDualPane);

    private void BtnQuickAddDock_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Pin Workspace Folder to Sidebar" };
        if (dlg.ShowDialog() != true) return;
        var path = dlg.FolderName;
        var name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf.ToLowerInvariant() : "workspace";
        var projects = WorkspaceDataLoader.LoadDockedProjects();
        projects.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        projects.Add(new DockProject { Name = name, Path = path, Description = "" });
        WorkspaceDataLoader.SaveDockedProjects(projects);
        LoadDockedProjects();
    }

    private void CustomShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SidebarShortcut sc }) return;
        var target = MothershipPaths.ExpandTokens(sc.Target);
        var args = MothershipPaths.ExpandTokens(sc.Args);

        switch (sc.Kind.ToLowerInvariant())
        {
            case "folder":
                OpenDirectoryInExplorer(target);
                break;
            case "exe":
            case "url":
                try { Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true }); } catch { }
                break;
            case "python":
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, $"Py {sc.Label}", $"python '{target.Replace("'", "''")}' {args}".Trim());
                break;
            case "ps51":
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell51, DeckExplorer.CurrentDirectory, $"PS5.1 {sc.Label}", target);
                break;
            default:
                if (_layoutMode is "explorer" or "settings") ApplyLayoutMode("split");
                OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, $"Ω {sc.Label}", target);
                break;
        }
    }

    private void BtnWidgetToggle_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHud(); RefreshWidgetControls(); }
    private void BtnWidgetDrag_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHudClickThrough(); RefreshWidgetControls(); }
    private void BtnWidgetPin_Click(object sender, RoutedEventArgs e) { _widgets.ToggleHudPinToDesktop(); RefreshWidgetControls(); }
    private void BtnEditWidgetJson_Click(object sender, RoutedEventArgs e) => OpenFileInEditor(_widgets.HudConfigPath);

    private void BtnLauncher_Click(object sender, RoutedEventArgs e) => _summonLauncher();
    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnHide_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnDock_Click(object sender, RoutedEventArgs e) => SnapToMonitor(Math.Max(0, ComboMonitor.SelectedIndex));

    private void BtnNewPs7_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, "Ω PS7");
    private void BtnNewPs51_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell51, DeckExplorer.CurrentDirectory, "PS 5.1");
    private void BtnNewPy_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Python, DeckExplorer.CurrentDirectory, "Python");
    private void BtnNewCmd_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Cmd, DeckExplorer.CurrentDirectory, "CMD");

    private void DockProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DockProject proj })
        {
            OpenDirectoryInExplorer(proj.Path);
            SyncActiveTerminalToDirectory(proj.Path);
        }
    }

    private async void BtnProbePs_Click(object sender, RoutedEventArgs e)
    {
        TxtProbeOutput.Text = "Probing PS 7.6 (in-proc) + PS 5.1 (worker)...";
        var r7 = await _psRouter.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.PowerShell7);
        var r5 = await _psRouter.ExecuteAsync("$PSVersionTable.PSVersion.ToString()", PowerShellRuntime.WindowsPowerShell51);

        var s7 = r7.Success ? $"PS7: {r7.Output} ({r7.Duration.TotalMilliseconds:0}ms)" : $"PS7 err: {r7.Errors}";
        var s5 = r5.Success ? $"PS5.1: {r5.Output} ({r5.Duration.TotalMilliseconds:0}ms)" : $"PS5.1 err: {r5.Errors}";
        TxtProbeOutput.Text = $"{s7}\n{s5}";
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _themes.ThemeChanged -= OnThemeChanged;
        _hotkey?.Dispose();
        try { _crtOverlay?.Close(); } catch { }

        foreach (var item in TerminalTabs.Items.OfType<TabItem>().ToList())
            CloseTerminalTab(item);
    }
}
