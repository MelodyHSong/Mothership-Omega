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
    private readonly string _hudConfigPath;
    private readonly string _focusConfigPath;
    private NativeTelemetryWidget? _hudWindow;
    private FocusTerrariumWidget? _focusWindow;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;

    public WidgetConfig CurrentHudConfig { get; private set; } = new();
    public FocusWidgetConfig CurrentFocusConfig { get; private set; } = new();

    public bool IsHudRunning => _hudWindow is not null && _hudWindow.IsVisible;
    public bool IsFocusRunning => _focusWindow is not null && _focusWindow.IsVisible;
    public bool IsFocusTimerActive => _focusWindow is not null && _focusWindow.IsRunning;
    public string FocusCountdownText => _focusWindow?.FormattedCountdown ?? $"{CurrentFocusConfig.FocusMinutes:00}:00";

    public string HudConfigPath => _hudConfigPath;
    public string FocusConfigPath => _focusConfigPath;

    public event EventHandler<WidgetConfig>? HudConfigChanged;
    public event EventHandler<FocusWidgetConfig>? FocusConfigChanged;
    public event EventHandler? FocusTimerTicked;

    public WidgetHostService(SystemTelemetryService telemetry)
    {
        _telemetry = telemetry;
        _widgetsDir = Path.Combine(MothershipPaths.Root, "widgets");
        Directory.CreateDirectory(_widgetsDir);
        _hudConfigPath = Path.Combine(_widgetsDir, "telemetry-hud.json");
        _focusConfigPath = Path.Combine(_widgetsDir, "focus-terrarium.json");

        CurrentHudConfig = LoadHudConfig();
        CurrentFocusConfig = LoadFocusConfig();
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
    }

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
    }

    public void Dispose()
    {
        _debounce?.Dispose();
        _watcher?.Dispose();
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
    }
}
