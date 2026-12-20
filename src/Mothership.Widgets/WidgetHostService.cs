using System.IO;
using System.Text.Json;
using System.Windows;
using Mothership.Core;
using Mothership.Telemetry;

namespace Mothership.Widgets;

public sealed class WidgetHostService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly SystemTelemetryService _telemetry;
    private readonly string _widgetsDir;
    private readonly string _customWidgetsDir;
    private readonly string _hudConfigPath;
    private readonly string _focusConfigPath;
    private NativeTelemetryWidget? _hudWindow;
    private FocusTerrariumWidget? _focusWindow;
    private readonly Dictionary<string, CustomWidgetConfig> _customConfigs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CustomWebWidgetWindow> _webWindows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CustomScriptWidgetWindow> _scriptWindows = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _watcher;
    private FileSystemWatcher? _customWatcher;
    private Timer? _debounce;
    private Timer? _customDebounce;

    public WidgetConfig CurrentHudConfig { get; private set; } = new();
    public FocusWidgetConfig CurrentFocusConfig { get; private set; } = new();

    public bool IsHudRunning => _hudWindow is not null && _hudWindow.IsVisible;
    public bool IsFocusRunning => _focusWindow is not null && _focusWindow.IsVisible;
    public bool IsFocusTimerActive => _focusWindow is not null && _focusWindow.IsRunning;
    public string FocusCountdownText => _focusWindow?.FormattedCountdown ?? $"{CurrentFocusConfig.FocusMinutes:00}:00";

    public string HudConfigPath => _hudConfigPath;
    public string FocusConfigPath => _focusConfigPath;
    public string CustomWidgetsDir => _customWidgetsDir;

    public event EventHandler<WidgetConfig>? HudConfigChanged;
    public event EventHandler<FocusWidgetConfig>? FocusConfigChanged;
    public event EventHandler? FocusTimerTicked;
    public event EventHandler? CustomWidgetsChanged;

    public WidgetHostService(SystemTelemetryService telemetry)
    {
        _telemetry = telemetry;
        _widgetsDir = MothershipPaths.WidgetsDir;
        _customWidgetsDir = MothershipPaths.CustomWidgetsDir;
        Directory.CreateDirectory(_widgetsDir);
        Directory.CreateDirectory(_customWidgetsDir);
        _hudConfigPath = Path.Combine(_widgetsDir, "telemetry-hud.json");
        _focusConfigPath = Path.Combine(_widgetsDir, "focus-terrarium.json");

        CurrentHudConfig = LoadHudConfig();
        CurrentFocusConfig = LoadFocusConfig();
        EnsureStarterCustomWidgets();
        ReloadCustomWidgetConfigs();
        StartWatcher();
    }

    public WidgetConfig LoadHudConfig()
    {
        if (File.Exists(_hudConfigPath))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<WidgetConfig>(File.ReadAllText(_hudConfigPath), JsonOpts);
                if (parsed is not null)
                    return parsed;
            }
            catch { }
        }
        return new WidgetConfig();
    }

    public FocusWidgetConfig LoadFocusConfig()
    {
        if (File.Exists(_focusConfigPath))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<FocusWidgetConfig>(File.ReadAllText(_focusConfigPath), JsonOpts);
                if (parsed is not null)
                    return parsed;
            }
            catch { }
        }
        return new FocusWidgetConfig();
    }

    public void SaveHudConfig(WidgetConfig cfg, bool applyLive = true)
    {
        CurrentHudConfig = cfg;
        try { File.WriteAllText(_hudConfigPath, JsonSerializer.Serialize(cfg, JsonOpts) + Environment.NewLine); } catch { }

        if (applyLive)
            ApplyHudLiveOnUiThread(cfg);

        HudConfigChanged?.Invoke(this, cfg);
    }

    public void SaveFocusConfig(FocusWidgetConfig cfg, bool applyLive = true)
    {
        CurrentFocusConfig = cfg;
        try { File.WriteAllText(_focusConfigPath, JsonSerializer.Serialize(cfg, JsonOpts) + Environment.NewLine); } catch { }

        if (applyLive)
            ApplyFocusLiveOnUiThread(cfg);

        FocusConfigChanged?.Invoke(this, cfg);
    }

    public void ShowHud() { CurrentHudConfig.Enabled = true; SaveHudConfig(CurrentHudConfig, applyLive: true); }
    public void HideHud() { CurrentHudConfig.Enabled = false; SaveHudConfig(CurrentHudConfig, applyLive: true); }
    public void ToggleHud() { if (IsHudRunning) HideHud(); else ShowHud(); }
    public void ToggleHudClickThrough() { CurrentHudConfig.ClickThrough = !CurrentHudConfig.ClickThrough; SaveHudConfig(CurrentHudConfig, applyLive: true); }
    public void ToggleHudPinToDesktop() { CurrentHudConfig.PinToDesktop = !CurrentHudConfig.PinToDesktop; SaveHudConfig(CurrentHudConfig, applyLive: true); }
    public void SetHudMonitor(int monitorIndex) { CurrentHudConfig.Monitor = monitorIndex; SaveHudConfig(CurrentHudConfig, applyLive: true); }

    public void ToggleFocusWidget()
    {
        CurrentFocusConfig.Enabled = !IsFocusRunning;
        SaveFocusConfig(CurrentFocusConfig, applyLive: true);
    }

    public void StartOrPauseFocus()
    {
        if (!IsFocusRunning)
        {
            CurrentFocusConfig.Enabled = true;
            SaveFocusConfig(CurrentFocusConfig, applyLive: true);
        }
        Application.Current?.Dispatcher.Invoke(() => _focusWindow?.ToggleStartPause());
        FocusTimerTicked?.Invoke(this, EventArgs.Empty);
    }

    public void ResetFocus()
    {
        Application.Current?.Dispatcher.Invoke(() => _focusWindow?.ResetTimer());
        FocusTimerTicked?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleFocusClickThrough()
    {
        CurrentFocusConfig.ClickThrough = !CurrentFocusConfig.ClickThrough;
        SaveFocusConfig(CurrentFocusConfig, applyLive: true);
    }

    public void ApplyOnStartupIfEnabled()
    {
        if (CurrentHudConfig.Enabled)
            ApplyHudLiveOnUiThread(CurrentHudConfig);
        if (CurrentFocusConfig.Enabled)
            ApplyFocusLiveOnUiThread(CurrentFocusConfig);
        foreach (var cw in GetCustomWidgets())
        {
            if (cw.Enabled)
                ApplyCustomWidgetLiveOnUiThread(cw, reloadEntry: false);
        }
    }

    public List<CustomWidgetConfig> GetCustomWidgets()
    {
        lock (_customConfigs)
            return _customConfigs.Values.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public bool IsCustomWidgetRunning(string id)
    {
        return (_webWindows.TryGetValue(id, out var ww) && ww.IsVisible) ||
               (_scriptWindows.TryGetValue(id, out var sw) && sw.IsVisible);
    }

    public void ReloadCustomWidgetConfigs()
    {
        Directory.CreateDirectory(_customWidgetsDir);
        var discovered = new Dictionary<string, CustomWidgetConfig>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in Directory.EnumerateDirectories(_customWidgetsDir))
        {
            var manifestPath = Path.Combine(dir, "widget.json");
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var parsed = JsonSerializer.Deserialize<CustomWidgetConfig>(File.ReadAllText(manifestPath), JsonOpts);
                if (parsed is null) continue;
                if (string.IsNullOrWhiteSpace(parsed.Id))
                    parsed.Id = Path.GetFileName(dir);
                parsed.DirectoryPath = dir;
                discovered[parsed.Id] = parsed;
            }
            catch { }
        }

        lock (_customConfigs)
        {
            _customConfigs.Clear();
            foreach (var kv in discovered)
                _customConfigs[kv.Key] = kv.Value;
        }
        CustomWidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveCustomWidgetConfig(CustomWidgetConfig cfg, bool applyLive = true, bool reloadEntry = false)
    {
        if (string.IsNullOrWhiteSpace(cfg.DirectoryPath))
            cfg.DirectoryPath = Path.Combine(_customWidgetsDir, cfg.Id);
        Directory.CreateDirectory(cfg.DirectoryPath);
        try
        {
            File.WriteAllText(cfg.ManifestPath, JsonSerializer.Serialize(cfg, JsonOpts) + Environment.NewLine);
        }
        catch { }

        lock (_customConfigs)
            _customConfigs[cfg.Id] = cfg;

        if (applyLive)
            ApplyCustomWidgetLiveOnUiThread(cfg, reloadEntry);
        CustomWidgetsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleCustomWidget(string id)
    {
        if (!TryGetCustom(id, out var cfg)) return;
        cfg.Enabled = !IsCustomWidgetRunning(id);
        SaveCustomWidgetConfig(cfg, applyLive: true);
    }

    public void ToggleCustomWidgetClickThrough(string id)
    {
        if (!TryGetCustom(id, out var cfg)) return;
        cfg.ClickThrough = !cfg.ClickThrough;
        SaveCustomWidgetConfig(cfg, applyLive: true);
    }

    public void ToggleCustomWidgetPin(string id)
    {
        if (!TryGetCustom(id, out var cfg)) return;
        cfg.PinToDesktop = !cfg.PinToDesktop;
        SaveCustomWidgetConfig(cfg, applyLive: true);
    }

    public void NotifyThemeChanged()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            foreach (var ww in _webWindows.Values)
                ww.RefreshThemeTokens();
        });
    }

    public CustomWidgetConfig ScaffoldCustomWidget(string displayName, bool isWeb)
    {
        var cleanName = string.IsNullOrWhiteSpace(displayName) ? (isWeb ? "My Web Widget" : "My Script Widget") : displayName.Trim();
        var slug = System.Text.RegularExpressions.Regex.Replace(cleanName.ToLowerInvariant(), @"[^a-z0-9\-]+", "-").Trim('-');
        if (string.IsNullOrWhiteSpace(slug)) slug = $"widget-{DateTime.Now:HHmmss}";

        var targetDir = Path.Combine(_customWidgetsDir, slug);
        int suffix = 2;
        while (Directory.Exists(targetDir))
        {
            targetDir = Path.Combine(_customWidgetsDir, $"{slug}-{suffix++}");
        }
        Directory.CreateDirectory(targetDir);
        var finalId = Path.GetFileName(targetDir);

        var cfg = new CustomWidgetConfig
        {
            Id = finalId,
            Name = cleanName,
            Author = Environment.UserName,
            Description = isWeb ? "Custom HTML/CSS/JS ClearGlass widget" : "Custom PowerShell ClearGlass widget",
            Kind = isWeb ? "web" : "script",
            Entry = isWeb ? "index.html" : "widget.ps1",
            Runtime = "powershell",
            Enabled = true,
            Monitor = 0,
            X = 80,
            Y = 80,
            Width = isWeb ? 260 : 250,
            Height = isWeb ? 150 : 140,
            Opacity = 0.94,
            ClickThrough = false,
            PinToDesktop = true,
            RefreshMs = 3000,
            ShowFrame = true,
            DirectoryPath = targetDir,
        };

        if (isWeb)
        {
            File.WriteAllText(cfg.EntryFullPath, BuildStarterWebHtml(cleanName));
        }
        else
        {
            File.WriteAllText(cfg.EntryFullPath, BuildStarterScriptPs1(cleanName));
        }

        SaveCustomWidgetConfig(cfg, applyLive: true);
        return cfg;
    }

    private bool TryGetCustom(string id, out CustomWidgetConfig cfg)
    {
        lock (_customConfigs)
            return _customConfigs.TryGetValue(id, out cfg!);
    }

    private void ApplyCustomWidgetLiveOnUiThread(CustomWidgetConfig cfg, bool reloadEntry)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (cfg.IsWeb)
            {
                if (_scriptWindows.Remove(cfg.Id, out var oldSw))
                    try { oldSw.Close(); } catch { }

                if (cfg.Enabled)
                {
                    if (!_webWindows.TryGetValue(cfg.Id, out var win))
                    {
                        win = new CustomWebWidgetWindow(cfg, _telemetry, updated => SaveCustomWidgetConfig(updated, applyLive: false));
                        _webWindows[cfg.Id] = win;
                        win.Show();
                    }
                    else
                    {
                        if (!win.IsVisible) win.Show();
                        win.ApplyConfig(cfg, reloadHtml: reloadEntry);
                    }
                }
                else if (_webWindows.Remove(cfg.Id, out var closeWin))
                {
                    try { closeWin.Close(); } catch { }
                }
            }
            else
            {
                if (_webWindows.Remove(cfg.Id, out var oldWw))
                    try { oldWw.Close(); } catch { }

                if (cfg.Enabled)
                {
                    if (!_scriptWindows.TryGetValue(cfg.Id, out var win))
                    {
                        win = new CustomScriptWidgetWindow(cfg, updated => SaveCustomWidgetConfig(updated, applyLive: false));
                        _scriptWindows[cfg.Id] = win;
                        win.Show();
                    }
                    else
                    {
                        if (!win.IsVisible) win.Show();
                        win.ApplyConfig(cfg);
                    }
                }
                else if (_scriptWindows.Remove(cfg.Id, out var closeWin))
                {
                    try { closeWin.Close(); } catch { }
                }
            }
        });
    }

    private void EnsureStarterCustomWidgets()
    {
        try
        {
            Directory.CreateDirectory(_customWidgetsDir);
            if (Directory.EnumerateDirectories(_customWidgetsDir).Any())
                return;

            // Starter 1: Cute Animated Paper Saucer Web Widget (disabled by default)
            var webDir = Path.Combine(_customWidgetsDir, "saucer-companion");
            Directory.CreateDirectory(webDir);
            var webCfg = new CustomWidgetConfig
            {
                Id = "saucer-companion",
                Name = "Saucer Companion",
                Author = "Paper Saucer Softworks",
                Description = "Animated HTML/CSS ClearGlass saucer with live CPU, RAM & clock",
                Kind = "web",
                Entry = "index.html",
                Enabled = false,
                Width = 260,
                Height = 148,
                X = 60,
                Y = 60,
                RefreshMs = 2000,
                DirectoryPath = webDir,
            };
            File.WriteAllText(webCfg.ManifestPath, JsonSerializer.Serialize(webCfg, JsonOpts) + Environment.NewLine);
            File.WriteAllText(webCfg.EntryFullPath, BuildStarterWebHtml("Saucer Companion"));

            // Starter 2: Ultra-Lightweight PowerShell Script Widget (disabled by default)
            var psDir = Path.Combine(_customWidgetsDir, "quick-vitals");
            Directory.CreateDirectory(psDir);
            var psCfg = new CustomWidgetConfig
            {
                Id = "quick-vitals",
                Name = "Quick Vitals (Script)",
                Author = "Paper Saucer Softworks",
                Description = "Native WPF ClearGlass card powered by a tiny PowerShell script",
                Kind = "script",
                Entry = "widget.ps1",
                Runtime = "powershell",
                Enabled = false,
                Width = 250,
                Height = 140,
                X = 60,
                Y = 230,
                RefreshMs = 5000,
                DirectoryPath = psDir,
            };
            File.WriteAllText(psCfg.ManifestPath, JsonSerializer.Serialize(psCfg, JsonOpts) + Environment.NewLine);
            File.WriteAllText(psCfg.EntryFullPath, BuildStarterScriptPs1("Quick Vitals"));
        }
        catch { }
    }

    private static string BuildStarterWebHtml(string title) => $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
        <meta charset="utf-8" />
        <style>
          * { box-sizing: border-box; margin: 0; padding: 0; }
          html, body {
            width: 100%; height: 100%; overflow: hidden;
            background: transparent;
            color: var(--mship-text, #E2F1EF);
            font-family: 'Segoe UI Variable', 'Segoe UI', sans-serif;
            display: flex; flex-direction: column; justify-content: center; padding: 12px 14px;
            user-select: none;
          }
          .row { display: flex; align-items: center; gap: 12px; }
          .saucer {
            font-family: 'Cascadia Code', monospace; font-size: 11px; line-height: 1.15;
            color: var(--mship-accent, #5ED6C6);
            text-shadow: 0 0 10px var(--mship-accent, #5ED6C6);
            animation: floaty 3.2s ease-in-out infinite;
            white-space: pre;
          }
          @keyframes floaty {
            0%, 100% { transform: translateY(0px); }
            50% { transform: translateY(-4px); }
          }
          .title { font-size: 11px; font-weight: 700; letter-spacing: .06em; color: var(--mship-secondary, #A79BFF); text-transform: uppercase; }
          .clock { font-family: 'Cascadia Code', monospace; font-size: 20px; font-weight: 700; margin: 2px 0; }
          .meta { font-family: 'Cascadia Code', monospace; font-size: 10.5px; color: var(--mship-muted, #9CB8B5); }
        </style>
        </head>
        <body>
          <div class="row">
            <div class="saucer">  .---.
        _/_____\_
        '-(---)-'</div>
            <div>
              <div class="title">{{title}}</div>
              <div class="clock" id="clk">--:--</div>
              <div class="meta" id="stat">CPU --% • RAM --%</div>
            </div>
          </div>
          <script>
            function apply(d) {
              if (!d) return;
              document.getElementById('clk').textContent = d.time || '--:--';
              document.getElementById('stat').textContent = `CPU ${Math.round(d.cpu)}%  •  RAM ${Math.round(d.ramPercent)}%`;
            }
            window.addEventListener('mship-telemetry', e => apply(e.detail));
            if (window.mshipTelemetry) apply(window.mshipTelemetry);
          </script>
        </body>
        </html>
        """;

    private static string BuildStarterScriptPs1(string title) => $$"""
        # Møthership Ω Sideloaded Script Widget — outputs JSON rows or plain text
        $drive = Get-PSDrive C
        $freeGb = [math]::Round($drive.Free / 1GB, 1)
        $usedPct = [math]::Round(($drive.Used / ($drive.Used + $drive.Free)) * 100, 0)
        $procs = (Get-Process).Count

        @{
            title    = "{{title}}"
            subtitle = "Live PowerShell script • $(Get-Date -Format 'HH:mm:ss')"
            rows     = @(
                @{ label = "C: Free Space"; value = "$freeGb GB"; percent = $usedPct },
                @{ label = "Active Procs";  value = "$procs running" },
                @{ label = "Host";          value = $env:COMPUTERNAME }
            )
        } | ConvertTo-Json -Depth 4 -Compress
        """;

    private void ApplyHudLiveOnUiThread(WidgetConfig cfg)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (cfg.Enabled)
            {
                if (_hudWindow is null)
                {
                    _hudWindow = new NativeTelemetryWidget(cfg, _telemetry, updated => SaveHudConfig(updated, applyLive: false));
                    _hudWindow.Show();
                }
                else
                {
                    if (!_hudWindow.IsVisible) _hudWindow.Show();
                    _hudWindow.ApplyConfig(cfg);
                }
            }
            else if (_hudWindow is not null)
            {
                _hudWindow.Close();
                _hudWindow = null;
            }
        });
    }

    private void ApplyFocusLiveOnUiThread(FocusWidgetConfig cfg)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            if (cfg.Enabled)
            {
                if (_focusWindow is null)
                {
                    _focusWindow = new FocusTerrariumWidget(cfg, updated => SaveFocusConfig(updated, applyLive: false));
                    _focusWindow.TimerStateChanged += (_, _) => FocusTimerTicked?.Invoke(this, EventArgs.Empty);
                    _focusWindow.Show();
                }
                else
                {
                    if (!_focusWindow.IsVisible) _focusWindow.Show();
                    _focusWindow.ApplyConfig(cfg);
                }
            }
            else if (_focusWindow is not null)
            {
                _focusWindow.Close();
                _focusWindow = null;
            }
        });
    }

    private void StartWatcher()
    {
        _watcher = new FileSystemWatcher(_widgetsDir, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += (_, args) =>
        {
            _debounce?.Dispose();
            _debounce = new Timer(_ =>
            {
                if (args.Name?.Equals("focus-terrarium.json", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var reloadedF = LoadFocusConfig();
                    CurrentFocusConfig = reloadedF;
                    ApplyFocusLiveOnUiThread(reloadedF);
                    FocusConfigChanged?.Invoke(this, reloadedF);
                }
                else
                {
                    var reloaded = LoadHudConfig();
                    CurrentHudConfig = reloaded;
                    ApplyHudLiveOnUiThread(reloaded);
                    HudConfigChanged?.Invoke(this, reloaded);
                }
            }, null, 180, Timeout.Infinite);
        };

        if (Directory.Exists(_customWidgetsDir))
        {
            _customWatcher = new FileSystemWatcher(_customWidgetsDir, "*.*")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.DirectoryName,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler onCustomFs = (_, _) =>
            {
                _customDebounce?.Dispose();
                _customDebounce = new Timer(_ =>
                {
                    ReloadCustomWidgetConfigs();
                    foreach (var cw in GetCustomWidgets())
                    {
                        if (cw.Enabled || IsCustomWidgetRunning(cw.Id))
                            ApplyCustomWidgetLiveOnUiThread(cw, reloadEntry: true);
                    }
                }, null, 280, Timeout.Infinite);
            };
            _customWatcher.Changed += onCustomFs;
            _customWatcher.Created += onCustomFs;
            _customWatcher.Deleted += onCustomFs;
        }
    }

    public void Dispose()
    {
        _debounce?.Dispose();
        _customDebounce?.Dispose();
        _watcher?.Dispose();
        _customWatcher?.Dispose();
        if (_hudWindow is not null)
        {
            try { _hudWindow.Close(); } catch { }
            _hudWindow = null;
        }
        if (_focusWindow is not null)
        {
            try { _focusWindow.Close(); } catch { }
            _focusWindow = null;
        }
        foreach (var ww in _webWindows.Values.ToList())
            try { ww.Close(); } catch { }
        _webWindows.Clear();
        foreach (var sw in _scriptWindows.Values.ToList())
            try { sw.Close(); } catch { }
        _scriptWindows.Clear();
    }
}
