using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Mothership.Jiggler;

public sealed class JigglerLogRowVm
{
    public required string TimeDisplay { get; init; }
    public required string LevelDisplay { get; init; }
    public required string Message { get; init; }
    public required Brush LevelBrush { get; init; }
}

public partial class StellarJigglerView : UserControl, IDisposable
{
    private readonly StellarJigglerService _service;
    private readonly ObservableCollection<JigglerLogRowVm> _logRows = [];
    private bool _loading = true;
    private bool _disposed;

    public StellarJigglerView(StellarJigglerService service)
    {
        _service = service;
        InitializeComponent();

        LogListBox.ItemsSource = _logRows;
        LoadFromService();

        _service.StatusChanged += OnServiceStatusChanged;
        _service.LogAdded += OnServiceLogAdded;
    }

    private void LoadFromService()
    {
        _loading = true;

        var cfg = _service.GetConfig();
        SliderInterval.Value = Math.Clamp(cfg.IntervalSeconds, 5, 300);
        TxtIntervalVal.Text = $"{cfg.IntervalSeconds}s";
        ChkSmartGuard.IsChecked = cfg.SmartActivityGuard;
        ChkWakeLock.IsChecked = cfg.WakeLockEnabled;
        ChkAutoEngage.IsChecked = cfg.AutoEngageOnLaunch;

        switch ((cfg.Mode ?? "subtle").ToLowerInvariant())
        {
            case "zen": RbZen.IsChecked = true; break;
            case "orbital": RbOrbital.IsChecked = true; break;
            case "random": RbRandom.IsChecked = true; break;
            default: RbSubtle.IsChecked = true; break;
        }
        UpdateModeDescription(cfg.Mode ?? "subtle");

        _logRows.Clear();
        foreach (var entry in _service.GetLogsSnapshot())
            _logRows.Add(CreateLogRow(entry));
        ScrollLogToEnd();

        ApplySnapshot(_service.GetSnapshot());
        _loading = false;
    }

    private void OnServiceStatusChanged(object? sender, JigglerStatusSnapshot snap)
    {
        if (_disposed) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!_disposed) ApplySnapshot(snap);
        });
    }

    private void OnServiceLogAdded(object? sender, JigglerLogEntry entry)
    {
        if (_disposed) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            _logRows.Add(CreateLogRow(entry));
            while (_logRows.Count > 120)
                _logRows.RemoveAt(0);
            ScrollLogToEnd();
        });
    }

    private void ApplySnapshot(JigglerStatusSnapshot snap)
    {
        if (snap.IsEngaged)
        {
            BtnToggleJiggler.Content = "⏸  DISENGAGE JIGGLER  (Space)";
            BtnToggleJiggler.Style = (Style)Resources["JigDangerBtn"];

            if (snap.IsPulsing)
            {
                TxtStatusBadge.Text = "● PULSING...";
                TxtStatusBadge.Foreground = GetResBrush("BrushWarmAlert");
                StatusBadgeBorder.BorderBrush = GetResBrush("BrushWarmAlert");
            }
            else if (snap.IsGuardActive)
            {
                TxtStatusBadge.Text = "🛡 USER ACTIVE";
                TxtStatusBadge.Foreground = GetResBrush("BrushWarmAlert");
                StatusBadgeBorder.BorderBrush = GetResBrush("BrushWarmAlert");
            }
            else
            {
                TxtStatusBadge.Text = "● ENGAGED";
                TxtStatusBadge.Foreground = GetResBrush("BrushSuccess");
                StatusBadgeBorder.BorderBrush = GetResBrush("BrushSuccess");
            }

            TxtCountdown.Text = snap.IsGuardActive ? "Active" : $"{snap.RemainingSeconds}s";
            TxtCountdown.Foreground = snap.IsGuardActive ? GetResBrush("BrushWarmAlert") : GetResBrush("BrushAccentPrimary");
            ProgressFillScale.ScaleX = Math.Clamp(snap.ProgressFraction, 0.0, 1.0);
        }
        else
        {
            BtnToggleJiggler.Content = "✦  ENGAGE ORBITAL JIGGLER  (Space)";
            BtnToggleJiggler.Style = (Style)Resources["JigAccentBtn"];
            TxtStatusBadge.Text = "○ STANDBY";
            TxtStatusBadge.Foreground = GetResBrush("BrushTextMuted");
            StatusBadgeBorder.BorderBrush = GetResBrush("BrushBorderSubtle");
            TxtCountdown.Text = "Standby";
            TxtCountdown.Foreground = GetResBrush("BrushWarmAlert");
            ProgressFillScale.ScaleX = 0.0;
        }

        TxtStatPulses.Text = snap.PulseCount.ToString();
        TxtStatUptime.Text = $"{(int)snap.Uptime.TotalHours:00}:{snap.Uptime.Minutes:00}:{snap.Uptime.Seconds:00}";
        TxtStatLastPulse.Text = snap.LastPulseTime;
    }

    private void UpdateModeDescription(string mode)
    {
        TxtModeDesc.Text = mode.ToLowerInvariant() switch
        {
            "zen" => "Zero cursor movement. Keeps Windows and display awake strictly via OS Kernel Wake-Lock.",
            "orbital" => "Moves cursor smoothly in a small celestial orbit (~12px radius) and restores exact position.",
            "random" => "Dispatches gentle micro-jitter in random directions and restores cursor position immediately.",
            _ => "Hardware micro-nudge (±1px). Virtually invisible to eyes, resets idle timers without interrupting work.",
        };
    }

    private JigglerLogRowVm CreateLogRow(JigglerLogEntry entry)
    {
        string brushKey = entry.Level switch
        {
            "PULSE" => "BrushSuccess",
            "GUARD" => "BrushWarmAlert",
            "WARN" => "BrushDestructive",
            _ => "BrushAccentPrimary",
        };
        return new JigglerLogRowVm
        {
            TimeDisplay = $"[{entry.Timestamp}]",
            LevelDisplay = $"[{entry.Level,-5}]",
            Message = entry.Message,
            LevelBrush = GetResBrush(brushKey),
        };
    }

    private static Brush GetResBrush(string key) =>
        Application.Current.TryFindResource(key) as Brush ?? Brushes.White;

    private void ScrollLogToEnd()
    {
        if (_logRows.Count > 0)
            LogListBox.ScrollIntoView(_logRows[^1]);
    }

    private void BtnToggleJiggler_Click(object sender, RoutedEventArgs e) => _service.Toggle();

    private void BtnTestPulse_Click(object sender, RoutedEventArgs e) => _service.TriggerManualPulse();

    private void ModeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string mode = RbZen.IsChecked == true ? "zen"
            : RbOrbital.IsChecked == true ? "orbital"
            : RbRandom.IsChecked == true ? "random"
            : "subtle";
        UpdateModeDescription(mode);
        _service.UpdateConfig(c => c.Mode = mode, $"Trajectory mode switched to: {mode.ToUpperInvariant()}");
    }

    private void SliderInterval_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || TxtIntervalVal is null) return;
        int sec = Math.Clamp((int)Math.Round(e.NewValue), 5, 300);
        TxtIntervalVal.Text = $"{sec}s";
        _service.UpdateConfig(c => c.IntervalSeconds = sec);
    }

    private void BtnPresetInterval_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string raw } && int.TryParse(raw, out int sec))
        {
            _loading = true;
            SliderInterval.Value = sec;
            TxtIntervalVal.Text = $"{sec}s";
            _loading = false;
            _service.UpdateConfig(c => c.IntervalSeconds = sec, $"Pulse interval set to: {sec}s");
        }
    }

    private void GuardOption_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool guard = ChkSmartGuard.IsChecked == true;
        bool wake = ChkWakeLock.IsChecked == true;
        bool auto = ChkAutoEngage.IsChecked == true;
        _service.UpdateConfig(c =>
        {
            c.SmartActivityGuard = guard;
            c.WakeLockEnabled = wake;
            c.AutoEngageOnLaunch = auto;
        }, $"Guards updated (ActivityGuard={guard}, WakeLock={wake}, AutoEngage={auto})");
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        _service.ClearLogs();
        _logRows.Clear();
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not TextBox)
        {
            _service.Toggle();
            e.Handled = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _service.StatusChanged -= OnServiceStatusChanged;
        _service.LogAdded -= OnServiceLogAdded;
    }
}
