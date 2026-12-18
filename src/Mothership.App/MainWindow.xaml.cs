using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using EasyWindowsTerminalControl;
using Mothership.Core;
using Mothership.Explorer;
using Mothership.PowerShell;
using Mothership.Win32;

namespace Mothership.App;

public partial class MainWindow : Window
{
    private readonly ThemeService _themes;
    private readonly MothershipDatabase _db;
    private readonly PowerShellRouter _psRouter;
    private readonly Action _summonLauncher;

    private List<MonitorDescriptor> _monitors = [];
    private GlobalHotkeyRegistration? _hotkey;
    private bool _isInitializing = true;
    private bool _allowClose;
    private string _layoutMode = "split";

    public MainWindow(
        ThemeService themes,
        MothershipDatabase db,
        PowerShellRouter psRouter,
        Action summonLauncher)
    {
        InitializeComponent();
        _themes = themes;
        _db = db;
        _psRouter = psRouter;
        _summonLauncher = summonLauncher;

        _themes.ThemeChanged += OnThemeChanged;

        DeckExplorer.AttachDatabase(_db);
        DeckExplorer.SyncActiveTerminalRequested += (_, dir) => SyncActiveTerminalToDirectory(dir);
        DeckExplorer.OpenTerminalActionRequested += (_, req) =>
        {
            if (_layoutMode == "explorer")
                ApplyLayoutMode("split");
            OpenTerminalTab(req.Runtime, req.WorkingDirectory, req.TabTitle, req.CommandToRun);
        };
        DeckExplorer.CurrentDirectoryChanged += (_, _) => UpdateStatusBar();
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
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadMonitorsAndDock();
        LoadThemeSelector();
        LoadDockedProjects();
        RegisterGlobalHotkey();

        var savedLayout = _db.GetSetting("deck_layout", "split");
        ApplyLayoutMode(savedLayout);

        var savedDual = _db.GetSetting("dual_pane", "false").Equals("true", StringComparison.OrdinalIgnoreCase);
        ApplyDualPane(savedDual);

        // Open initial embedded PowerShell 7 tab with Møthership Ω prompt & modules
        OpenTerminalTab(TerminalProfileKind.PowerShell7, MothershipPaths.Root, "Ω PS7");
        _isInitializing = false;
        UpdateStatusBar();
    }

    private void ApplyLayoutMode(string mode)
    {
        _layoutMode = mode switch
        {
            "explorer" => "explorer",
            "terminal" => "terminal",
            _ => "split",
        };

        var accent = (Style)Resources["AccentButton"];
        var cozy = (Style)Resources["CozyButton"];
        BtnModeSplit.Style = _layoutMode == "split" ? accent : cozy;
        BtnModeExplorer.Style = _layoutMode == "explorer" ? accent : cozy;
        BtnModeTerminal.Style = _layoutMode == "terminal" ? accent : cozy;

        if (_layoutMode == "explorer")
        {
            DeckExplorer.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Collapsed;
            ExplorerRow.Height = new GridLength(1, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(0);
        }
        else if (_layoutMode == "terminal")
        {
            DeckExplorer.Visibility = Visibility.Collapsed;
            DeckSplitter.Visibility = Visibility.Collapsed;
            TerminalPanel.Visibility = Visibility.Visible;
            ExplorerRow.Height = new GridLength(0);
            DeckSplitterRow.Height = new GridLength(0);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            DeckExplorer.Visibility = Visibility.Visible;
            DeckSplitter.Visibility = Visibility.Visible;
            TerminalPanel.Visibility = Visibility.Visible;
            ExplorerRow.Height = new GridLength(1.15, GridUnitType.Star);
            DeckSplitterRow.Height = new GridLength(8);
            TerminalRow.Height = new GridLength(1, GridUnitType.Star);
        }

        if (!_isInitializing)
            _db.SetSetting("deck_layout", _layoutMode);
    }

    private void SyncActiveTerminalToDirectory(string dir)
    {
        if (_layoutMode == "explorer")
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
            catch
            {
                // Fall back to opening a new terminal tab in the target folder
            }
        }

        OpenTerminalTab(TerminalProfileKind.PowerShell7, dir, $"Ω {System.IO.Path.GetFileName(dir.TrimEnd('\\'))}");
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

        var termControl = TerminalTabHost.CreateTerminalControl(kind, workingDirectory, _themes.ActiveTheme, initialCommand);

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
    }

    private void OnThemeChanged(object? sender, ThemeDefinition theme)
    {
        Dispatcher.Invoke(() =>
        {
            ThemeResourceManager.Apply(theme);

            foreach (var item in TerminalTabs.Items)
            {
                if (item is TabItem tab && tab.Tag is EasyTerminalControl ctrl)
                    TerminalTabHost.ApplyTheme(ctrl, theme);
            }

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
        var note = string.IsNullOrWhiteSpace(transientNote) ? $"{TerminalTabs.Items.Count} terminal tab(s)" : transientNote;
        TxtStatusLeft.Text = $"☆ {_themes.ActiveTheme.Name}  •  {monLabel}  •  {note}";
    }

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

    private void ApplyDualPane(bool enabled)
    {
        DeckExplorer.SetDualPane(enabled);
        BtnToggleDual.Style = (Style)Resources[enabled ? "AccentButton" : "CozyButton"];
        if (enabled && _layoutMode == "terminal")
            ApplyLayoutMode("split");
        if (!_isInitializing)
            _db.SetSetting("dual_pane", enabled ? "true" : "false");
    }

    public void OpenDirectoryInExplorer(string path)
    {
        ShowAndFocus();
        if (_layoutMode == "terminal")
            ApplyLayoutMode("split");
        DeckExplorer.NavigateTo(path);
    }

    private void BtnModeSplit_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("split");
    private void BtnModeExplorer_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("explorer");
    private void BtnModeTerminal_Click(object sender, RoutedEventArgs e) => ApplyLayoutMode("terminal");
    private void BtnToggleDual_Click(object sender, RoutedEventArgs e) => ApplyDualPane(!DeckExplorer.IsDualPane);

    private void BtnLauncher_Click(object sender, RoutedEventArgs e) => _summonLauncher();
    private void BtnMinimize_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnHide_Click(object sender, RoutedEventArgs e) => Hide();
    private void BtnDock_Click(object sender, RoutedEventArgs e) => SnapToMonitor(Math.Max(0, ComboMonitor.SelectedIndex));
    private void BtnRefreshDock_Click(object sender, RoutedEventArgs e) => LoadDockedProjects();

    private void BtnNewPs7_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell7, DeckExplorer.CurrentDirectory, "Ω PS7");
    private void BtnNewPs51_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.PowerShell51, DeckExplorer.CurrentDirectory, "PS 5.1");
    private void BtnNewPy_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Python, DeckExplorer.CurrentDirectory, "Python");
    private void BtnNewCmd_Click(object sender, RoutedEventArgs e) => OpenTerminalTab(TerminalProfileKind.Cmd, DeckExplorer.CurrentDirectory, "CMD");

    private void DockProject_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DockProject proj })
        {
            DeckExplorer.NavigateTo(proj.Path);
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

        foreach (var item in TerminalTabs.Items.OfType<TabItem>().ToList())
            CloseTerminalTab(item);
    }
}
