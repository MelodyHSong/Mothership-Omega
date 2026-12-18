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
    private NativeTelemetryWidget? _hudWindow;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;

    public WidgetConfig CurrentHudConfig { get; private set; } = new();
    public bool IsHudRunning => _hudWindow is not null && _hudWindow.IsVisible;
    public string HudConfigPath => _hudConfigPath;

    public event EventHandler<WidgetConfig>? HudConfigChanged;

    public WidgetHostService(SystemTelemetryService telemetry)
    {
        _telemetry = telemetry;
        _widgetsDir = Path.Combine(MothershipPaths.Root, "widgets");
        Directory.CreateDirectory(_widgetsDir);
        _hudConfigPath = Path.Combine(_widgetsDir, "telemetry-hud.json");

        CurrentHudConfig = LoadHudConfig();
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

    public void SaveHudConfig(WidgetConfig cfg, bool applyLive = true)
    {
        CurrentHudConfig = cfg;
        try
        {
            File.WriteAllText(_hudConfigPath, JsonSerializer.Serialize(cfg, JsonOpts) + Environment.NewLine);
        }
        catch { }

        if (applyLive)
            ApplyLiveOnUiThread(cfg);

        HudConfigChanged?.Invoke(this, cfg);
    }

    public void ShowHud()
    {
        CurrentHudConfig.Enabled = true;
        SaveHudConfig(CurrentHudConfig, applyLive: true);
    }

    public void HideHud()
    {
        CurrentHudConfig.Enabled = false;
        SaveHudConfig(CurrentHudConfig, applyLive: true);
    }

    public void ToggleHud()
    {
        if (IsHudRunning) HideHud();
        else ShowHud();
    }

    public void ToggleHudClickThrough()
    {
        CurrentHudConfig.ClickThrough = !CurrentHudConfig.ClickThrough;
        SaveHudConfig(CurrentHudConfig, applyLive: true);
    }

    public void ToggleHudPinToDesktop()
    {
        CurrentHudConfig.PinToDesktop = !CurrentHudConfig.PinToDesktop;
        SaveHudConfig(CurrentHudConfig, applyLive: true);
    }

    public void SetHudMonitor(int monitorIndex)
    {
        CurrentHudConfig.Monitor = monitorIndex;
        SaveHudConfig(CurrentHudConfig, applyLive: true);
    }

    public void ApplyOnStartupIfEnabled()
    {
        if (CurrentHudConfig.Enabled)
            ApplyLiveOnUiThread(CurrentHudConfig);
    }

    private void ApplyLiveOnUiThread(WidgetConfig cfg)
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

    private void StartWatcher()
    {
        _watcher = new FileSystemWatcher(_widgetsDir, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += (_, _) =>
        {
            _debounce?.Dispose();
            _debounce = new Timer(_ =>
            {
                var reloaded = LoadHudConfig();
                CurrentHudConfig = reloaded;
                ApplyLiveOnUiThread(reloaded);
                HudConfigChanged?.Invoke(this, reloaded);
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
    }
}
