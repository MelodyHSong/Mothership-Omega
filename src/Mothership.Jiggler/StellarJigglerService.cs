using Mothership.Core;

namespace Mothership.Jiggler;

/// <summary>
/// Background idle-prevention & wake-lock engine powering the Stellar Jiggler Bay
/// and the optional bottom-bar Awake status pill.
/// Uses zero CPU while disengaged and releases OS wake-lock cleanly on stop/exit.
/// </summary>
public sealed class StellarJigglerService : IDisposable
{
    private const int MaxLogEntries = 120;
    private readonly MothershipDatabase _db;
    private readonly object _sync = new();
    private readonly List<JigglerLogEntry> _logs = [];
    private readonly Random _rng = new();

    private JigglerConfig _config;
    private CancellationTokenSource? _cts;
    private Task? _workerTask;

    private bool _isEngaged;
    private bool _isPulsing;
    private bool _isGuardActive;
    private int _remainingSeconds;
    private double _progressFraction;
    private int _pulseCount;
    private DateTime? _sessionStartUtc;
    private string _lastPulseTime = "--:--:--";
    private bool _disposed;

    public event EventHandler<JigglerStatusSnapshot>? StatusChanged;
    public event EventHandler<JigglerLogEntry>? LogAdded;

    public StellarJigglerService(MothershipDatabase db)
    {
        _db = db;
        _config = JigglerConfigStore.Load(db);
        AppendLog("INFO", "Stellar Jiggler engine initialized and ready.");
    }

    public JigglerConfig GetConfig()
    {
        lock (_sync)
        {
            return new JigglerConfig
            {
                IntervalSeconds = _config.IntervalSeconds,
                Mode = _config.Mode,
                SmartActivityGuard = _config.SmartActivityGuard,
                SmartPauseThresholdSec = _config.SmartPauseThresholdSec,
                WakeLockEnabled = _config.WakeLockEnabled,
                StealthPixels = _config.StealthPixels,
                OrbitalRadius = _config.OrbitalRadius,
                AutoEngageOnLaunch = _config.AutoEngageOnLaunch,
            };
        }
    }

    public List<JigglerLogEntry> GetLogsSnapshot()
    {
        lock (_sync)
            return [.. _logs];
    }

    public JigglerStatusSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            var uptime = (_isEngaged && _sessionStartUtc is { } start)
                ? DateTime.UtcNow - start
                : TimeSpan.Zero;
            return new JigglerStatusSnapshot(
                _isEngaged,
                _isPulsing,
                _isGuardActive,
                _remainingSeconds,
                _progressFraction,
                _pulseCount,
                uptime,
                _lastPulseTime,
                _config.Mode,
                _config.WakeLockEnabled,
                _config.SmartActivityGuard,
                _config.IntervalSeconds);
        }
    }

    public void ApplyAutoEngageOnStartup()
    {
        if (GetConfig().AutoEngageOnLaunch)
            Start();
    }

    public void UpdateConfig(Action<JigglerConfig> mutator, string? logNote = null)
    {
        bool reapplyWake = false;
        bool wakeVal = false;

        lock (_sync)
        {
            mutator(_config);
            _config.IntervalSeconds = Math.Clamp(_config.IntervalSeconds, 5, 300);
            _config.SmartPauseThresholdSec = Math.Clamp(_config.SmartPauseThresholdSec, 2, 30);
            _config.StealthPixels = Math.Clamp(_config.StealthPixels, 1, 8);
            _config.OrbitalRadius = Math.Clamp(_config.OrbitalRadius, 4, 48);
            JigglerConfigStore.Save(_db, _config);

            if (_isEngaged)
            {
                reapplyWake = true;
                wakeVal = _config.WakeLockEnabled;
            }
        }

        if (reapplyWake)
            Win32WakeInterop.SetWakeLock(wakeVal);

        if (!string.IsNullOrWhiteSpace(logNote))
            AppendLog("INFO", logNote);

        EmitStatus();
    }

    public void Toggle()
    {
        bool engaged;
        lock (_sync) engaged = _isEngaged;
        if (engaged) Stop();
        else Start();
    }

    public void Start()
    {
        JigglerConfig cfg;
        lock (_sync)
        {
            if (_disposed || _isEngaged) return;
            _isEngaged = true;
            _isPulsing = false;
            _isGuardActive = false;
            _sessionStartUtc = DateTime.UtcNow;
            _remainingSeconds = _config.IntervalSeconds;
            _progressFraction = 0.0;
            _cts = new CancellationTokenSource();
            cfg = GetConfig();
            _workerTask = Task.Run(() => WorkerLoopAsync(_cts.Token));
        }

        if (cfg.WakeLockEnabled)
            Win32WakeInterop.SetWakeLock(true);

        AppendLog("INFO", $"Orbital Jiggler ENGAGED [Interval: {cfg.IntervalSeconds}s, Mode: {cfg.Mode.ToUpperInvariant()}]");
        EmitStatus();
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_sync)
        {
            if (!_isEngaged) return;
            _isEngaged = false;
            _isPulsing = false;
            _isGuardActive = false;
            _remainingSeconds = 0;
            _progressFraction = 0.0;
            cts = _cts;
            _cts = null;
        }

        try { cts?.Cancel(); } catch { }
        try { cts?.Dispose(); } catch { }
        Win32WakeInterop.SetWakeLock(false);

        AppendLog("INFO", "Orbital Jiggler DISENGAGED. Workstation on standby.");
        EmitStatus();
    }

    public void TriggerManualPulse()
    {
        var cfg = GetConfig();
        _ = Task.Run(() => ExecuteSinglePulse(cfg, CancellationToken.None, isManual: true));
    }

    public void ClearLogs()
    {
        lock (_sync) _logs.Clear();
    }

    private async Task WorkerLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                int interval = Math.Max(5, GetConfig().IntervalSeconds);
                double elapsed = 0.0;
                int lastPublishedSec = -1;

                while (elapsed < interval)
                {
                    if (ct.IsCancellationRequested) return;

                    // Re-read interval dynamically if user adjusted slider mid-countdown
                    interval = Math.Max(5, GetConfig().IntervalSeconds);
                    int rem = Math.Max(0, (int)Math.Ceiling(interval - elapsed));
                    double pct = Math.Clamp(elapsed / interval, 0.0, 1.0);

                    if (rem != lastPublishedSec)
                    {
                        lastPublishedSec = rem;
                        lock (_sync)
                        {
                            _remainingSeconds = rem;
                            _progressFraction = pct;
                            _isGuardActive = false;
                        }
                        EmitStatus();
                    }

                    await Task.Delay(125, ct);
                    elapsed += 0.125;
                }

                if (ct.IsCancellationRequested) return;

                var cfg = GetConfig();

                // Smart Activity Guard: defer pulse if user recently typed or moved the mouse
                if (cfg.SmartActivityGuard)
                {
                    double idleSec = Win32WakeInterop.GetIdleSeconds();
                    if (idleSec < cfg.SmartPauseThresholdSec)
                    {
                        lock (_sync)
                        {
                            _isGuardActive = true;
                            _remainingSeconds = 0;
                            _progressFraction = 1.0;
                        }
                        AppendLog("GUARD", $"Activity Guard: User active ({idleSec:0.1}s ago). Pulse deferred.");
                        EmitStatus();
                        await Task.Delay(1000, ct);
                        continue;
                    }
                }

                ExecuteSinglePulse(cfg, ct, isManual: false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            AppendLog("WARN", $"Engine warning: {ex.Message}");
        }
    }

    private void ExecuteSinglePulse(JigglerConfig cfg, CancellationToken ct, bool isManual)
    {
        lock (_sync) _isPulsing = true;
        EmitStatus();

        string detail = DispatchTrajectory(cfg, ct);

        int count;
        lock (_sync)
        {
            _pulseCount++;
            count = _pulseCount;
            _lastPulseTime = DateTime.Now.ToString("HH:mm:ss");
            _progressFraction = 1.0;
        }

        var tag = isManual ? $"Manual Pulse #{count}" : $"Pulse #{count}";
        AppendLog("PULSE", $"{tag}: {detail}");
        EmitStatus();

        try { Thread.Sleep(320); } catch { }
        lock (_sync) _isPulsing = false;
        EmitStatus();
    }

    private string DispatchTrajectory(JigglerConfig cfg, CancellationToken ct)
    {
        var mode = (cfg.Mode ?? "subtle").Trim().ToLowerInvariant();
        if (cfg.WakeLockEnabled)
            Win32WakeInterop.SetWakeLock(true);

        switch (mode)
        {
            case "zen":
                Win32WakeInterop.SetWakeLock(true);
                return "Zero cursor movement; Windows Kernel Wake Lock refreshed.";

            case "orbital":
            {
                int radius = Math.Clamp(cfg.OrbitalRadius, 4, 48);
                const int steps = 12;
                var (startX, startY) = Win32WakeInterop.GetCursorPosition();
                for (int i = 0; i < steps; i++)
                {
                    if (ct.IsCancellationRequested) break;
                    double angle = (2.0 * Math.PI / steps) * i;
                    int dx = (int)Math.Round(radius * Math.Cos(angle));
                    int dy = (int)Math.Round(radius * Math.Sin(angle));
                    Win32WakeInterop.SetCursorPosition(startX + dx, startY + dy);
                    Thread.Sleep(15);
                }
                Win32WakeInterop.SetCursorPosition(startX, startY);
                return $"Orbital circle completed ({steps} steps, r={radius}px).";
            }

            case "random":
            {
                int[] choices = [-2, -1, 1, 2];
                int delta;
                lock (_sync) delta = choices[_rng.Next(choices.Length)];
                var (startX, startY) = Win32WakeInterop.GetCursorPosition();
                Win32WakeInterop.RelativeMouseMove(delta, -delta);
                Thread.Sleep(20);
                Win32WakeInterop.RelativeMouseMove(-delta, delta);
                Win32WakeInterop.SetCursorPosition(startX, startY);
                return $"Random micro-jitter dispatched (delta={delta}px).";
            }

            default: // "subtle"
            {
                int px = Math.Clamp(cfg.StealthPixels, 1, 8);
                var (startX, startY) = Win32WakeInterop.GetCursorPosition();
                Win32WakeInterop.RelativeMouseMove(px, 0);
                Thread.Sleep(20);
                Win32WakeInterop.RelativeMouseMove(-px, 0);
                Win32WakeInterop.SetCursorPosition(startX, startY);
                return $"Hardware micro-nudge dispatched (±{px}px). Idle timer reset.";
            }
        }
    }

    private void AppendLog(string level, string message)
    {
        var entry = new JigglerLogEntry(DateTime.Now.ToString("HH:mm:ss"), level, message);
        lock (_sync)
        {
            _logs.Add(entry);
            if (_logs.Count > MaxLogEntries)
                _logs.RemoveRange(0, _logs.Count - MaxLogEntries);
        }
        LogAdded?.Invoke(this, entry);
    }

    private void EmitStatus()
    {
        StatusChanged?.Invoke(this, GetSnapshot());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        try { _workerTask?.Wait(250); } catch { }
    }
}
