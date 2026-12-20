using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Mothership.Audio;

public partial class AudioDeckView : UserControl, IDisposable
{
    private sealed class SessionRowControls
    {
        public required Border Card { get; init; }
        public required Slider Slider { get; init; }
        public required TextBlock PctText { get; init; }
        public required Button MuteBtn { get; init; }
        public bool IsMuted { get; set; }
        public bool SuppressSlider { get; set; }
    }

    private readonly AudioControlService _audio;
    private readonly DispatcherTimer _pollTimer;
    private readonly Dictionary<string, SessionRowControls> _sessionControls = new(StringComparer.OrdinalIgnoreCase);
    private bool _suppressSliders = true;
    private bool _draggingMaster;
    private bool _draggingMic;
    private string? _draggingSessionKey;
    private string _lastDeviceSig = "";
    private string _lastSessionKeysSig = "";
    private string _lastQuickSig = "";
    private double _lastPeakScale = -1;
    private long _pausePollUntilMs;
    private int _pollInFlight;
    private int _pollTick;
    private bool _disposed;

    public AudioDeckView(AudioControlService audio)
    {
        _audio = audio;
        InitializeComponent();
        _suppressSliders = false;

        _audio.AudioStateChanged += OnAudioStateChanged;

        // Pause background audio polls briefly while scrolling or dragging sliders for 100% smooth input
        PreviewMouseWheel += (_, _) => _pausePollUntilMs = Environment.TickCount64 + 650;

        _pollTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(900) };
        _pollTimer.Tick += (_, _) =>
        {
            if (!IsVisible || Environment.TickCount64 < _pausePollUntilMs || _draggingMaster || _draggingMic || _draggingSessionKey is not null)
                return;

            _pollTick++;
            // Full session/device scan every ~6.3s (7 ticks); fast master/peak sync every 900ms
            _ = RefreshAsync(fullScan: _pollTick % 7 == 0);
        };

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _ = RefreshAsync(fullScan: true);
                RenderProfiles();
                _pollTimer.Start();
            }
            else
            {
                _pollTimer.Stop();
            }
        };

        Loaded += (_, _) =>
        {
            _ = RefreshAsync(fullScan: true);
            RenderProfiles();
            if (IsVisible) _pollTimer.Start();
        };
    }

    private void OnAudioStateChanged(object? sender, EventArgs e)
    {
        if (!IsVisible || _disposed) return;
        _ = RefreshAsync(fullScan: true);
    }

    private async Task RefreshAsync(bool fullScan)
    {
        if (_disposed || Interlocked.CompareExchange(ref _pollInFlight, 1, 0) != 0)
            return;

        try
        {
            if (fullScan)
            {
                var snap = await Task.Run(() => _audio.CaptureSnapshot(includeSessions: true));
                if (_disposed) return;
                await Dispatcher.InvokeAsync(() => ApplyFullSnapshot(snap), DispatcherPriority.Background);
            }
            else
            {
                var quick = await Task.Run(() => _audio.CaptureQuickMasterSnapshot());
                if (_disposed) return;
                await Dispatcher.InvokeAsync(() => ApplyQuickSnapshot(quick), DispatcherPriority.Background);
            }
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _pollInFlight, 0);
        }
    }

    private void ApplyQuickSnapshot(AudioQuickSnapshot quick)
    {
        double nextPeak = quick.IsMasterMuted ? 0.0 : Math.Clamp(quick.MasterPeak, 0f, 1f);
        if (Math.Abs(nextPeak - _lastPeakScale) > 0.015)
        {
            _lastPeakScale = nextPeak;
            MasterPeakScale.ScaleX = nextPeak;
        }

        // Skip all label/button/slider mutations when nothing changed (zero WPF repaints!)
        var sig = $"{quick.MasterVolumePercent}:{quick.IsMasterMuted}:{quick.MicVolumePercent}:{quick.IsMicMuted}:{quick.HasMic}";
        if (sig == _lastQuickSig)
            return;
        _lastQuickSig = sig;

        if (!_draggingMaster)
        {
            _suppressSliders = true;
            SliderMasterVol.Value = quick.MasterVolumePercent;
            TxtMasterVol.Text = $"{quick.MasterVolumePercent}%";
            _suppressSliders = false;
        }

        BtnMasterMute.Content = quick.IsMasterMuted ? "🔇 Muted" : "🔊 Active";
        BtnMasterMute.Foreground = (Brush)Application.Current.Resources[
            quick.IsMasterMuted ? "BrushDestructive" : "BrushSuccess"];

        SliderMicVol.IsEnabled = quick.HasMic;
        BtnMicMute.IsEnabled = quick.HasMic;
        if (!_draggingMic)
        {
            _suppressSliders = true;
            SliderMicVol.Value = quick.MicVolumePercent;
            TxtMicVol.Text = quick.HasMic ? $"{quick.MicVolumePercent}%" : "—";
            _suppressSliders = false;
        }

        BtnMicMute.Content = quick.IsMicMuted ? "🔇 Mic Muted" : "🎙 Mic Live";
        BtnMicMute.Foreground = (Brush)Application.Current.Resources[
            quick.IsMicMuted ? "BrushWarmAlert" : "BrushSuccess"];
    }

    private void ApplyFullSnapshot(AudioSnapshot snap)
    {
        if (TxtDefaultOutput.Text != snap.DefaultOutputName)
            TxtDefaultOutput.Text = snap.DefaultOutputName;
        if (TxtDefaultInput.Text != snap.DefaultInputName)
            TxtDefaultInput.Text = snap.DefaultInputName;

        ApplyQuickSnapshot(new AudioQuickSnapshot(
            snap.MasterVolumePercent, snap.IsMasterMuted, snap.MasterPeak,
            snap.MicVolumePercent, snap.IsMicMuted, snap.HasMic));

        // Rebuild device lists only when devices or default changed
        var devSig = string.Join("|", snap.OutputDevices.Select(d => $"{d.Id}:{d.IsDefault}"))
                     + "#" + string.Join("|", snap.InputDevices.Select(d => $"{d.Id}:{d.IsDefault}"));
        if (devSig != _lastDeviceSig)
        {
            _lastDeviceSig = devSig;
            RenderDevices(OutputDevicesPanel, snap.OutputDevices);
            RenderDevices(InputDevicesPanel, snap.InputDevices);
        }

        // Update existing per-app session sliders IN-PLACE; only rebuild when the set of apps changes!
        var countText = $"{snap.Sessions.Count} active {(snap.Sessions.Count == 1 ? "app" : "apps")}";
        if (TxtSessionCount.Text != countText)
            TxtSessionCount.Text = countText;

        var keysSig = string.Join("|", snap.Sessions.Select(s => s.SessionKey));
        if (keysSig != _lastSessionKeysSig)
        {
            _lastSessionKeysSig = keysSig;
            RenderSessions(snap.Sessions);
        }
        else
        {
            UpdateSessionsInPlace(snap.Sessions);
        }
    }

    private void UpdateSessionsInPlace(List<AudioSessionInfo> sessions)
    {
        var activeBrush = (Brush)Application.Current.Resources["BrushAccentPrimary"];
        var idleBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"];
        var mutedBrush = (Brush)Application.Current.Resources["BrushDestructive"];
        var textBrush = (Brush)Application.Current.Resources["BrushTextPrimary"];

        foreach (var s in sessions)
        {
            if (!_sessionControls.TryGetValue(s.SessionKey, out var row))
                continue;

            var wantBorder = s.PeakLevel > 0.01f ? activeBrush : idleBrush;
            if (!ReferenceEquals(row.Card.BorderBrush, wantBorder))
                row.Card.BorderBrush = wantBorder;

            if (row.IsMuted != s.IsMuted)
            {
                row.IsMuted = s.IsMuted;
                row.MuteBtn.Content = s.IsMuted ? "🔇" : "🔊";
                row.MuteBtn.Foreground = s.IsMuted ? mutedBrush : textBrush;
            }

            if (!string.Equals(_draggingSessionKey, s.SessionKey, StringComparison.OrdinalIgnoreCase))
            {
                int pct = (int)Math.Round(s.Volume * 100f);
                if ((int)Math.Round(row.Slider.Value) != pct)
                {
                    row.SuppressSlider = true;
                    row.Slider.Value = pct;
                    row.PctText.Text = $"{pct}%";
                    row.SuppressSlider = false;
                }
            }
        }
    }

    private void RenderDevices(Panel host, List<AudioDeviceInfo> devices)
    {
        host.Children.Clear();
        if (devices.Count == 0)
        {
            host.Children.Add(new TextBlock
            {
                Text = "No active devices detected.",
                FontSize = 11,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                Margin = new Thickness(2, 4, 2, 4),
            });
            return;
        }

        var accentBtn = (Style)Resources["AudAccentBtn"];
        var normalBtn = (Style)Resources["AudBtn"];

        foreach (var d in devices)
        {
            var dev = d;
            var btn = new Button
            {
                Style = dev.IsDefault ? accentBtn : normalBtn,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 5),
                Padding = new Thickness(10, 6, 10, 6),
                Content = dev.IsDefault ? $"●  {dev.FriendlyName}" : $"○  {dev.FriendlyName}",
                ToolTip = dev.IsDefault ? "Currently active Windows default device" : "Click to switch default audio device",
            };
            btn.Click += (_, _) =>
            {
                _ = Task.Run(() => _audio.SwitchDefaultDevice(dev.Id)).ContinueWith(_ =>
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtAudioFeedback.Text = $"✓ Switched default {dev.DeviceKind.ToLowerInvariant()} → {dev.FriendlyName}";
                        _ = RefreshAsync(fullScan: true);
                    }));
            };
            host.Children.Add(btn);
        }
    }

    private void RenderSessions(List<AudioSessionInfo> sessions)
    {
        SessionsPanel.Children.Clear();
        _sessionControls.Clear();
        if (sessions.Count == 0)
        {
            SessionsPanel.Children.Add(new TextBlock
            {
                Text = "Play music, video, or open Discord/games to mix individual app volumes here.",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                Margin = new Thickness(2, 8, 2, 8),
            });
            return;
        }

        var normalBtn = (Style)Resources["AudBtn"];
        var mono = (FontFamily)Application.Current.Resources["FontMono"];

        foreach (var sess in sessions)
        {
            var s = sess;
            var card = new Border
            {
                Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources[s.PeakLevel > 0.01f ? "BrushAccentPrimary" : "BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
            };

            var stack = new StackPanel();

            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var pctText = new TextBlock
            {
                Text = $"{(int)Math.Round(s.Volume * 100f)}%",
                FontFamily = mono,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = (Brush)Application.Current.Resources["BrushAccentPrimary"],
                Width = 38,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(pctText, Dock.Right);

            var muteBtn = new Button
            {
                Content = s.IsMuted ? "🔇" : "🔊",
                Style = normalBtn,
                Padding = new Thickness(6, 2, 6, 2),
                FontSize = 10.5,
                Margin = new Thickness(6, 0, 4, 0),
                Foreground = (Brush)Application.Current.Resources[s.IsMuted ? "BrushDestructive" : "BrushTextPrimary"],
                ToolTip = s.IsMuted ? $"Unmute {s.AppName}" : $"Mute {s.AppName}",
            };
            DockPanel.SetDock(muteBtn, Dock.Right);

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = Math.Round(s.Volume * 100f),
                VerticalAlignment = VerticalAlignment.Center,
            };

            var rowCtrl = new SessionRowControls
            {
                Card = card,
                Slider = slider,
                PctText = pctText,
                MuteBtn = muteBtn,
                IsMuted = s.IsMuted,
            };
            _sessionControls[s.SessionKey] = rowCtrl;

            muteBtn.Click += (_, _) =>
            {
                bool nextMute = !rowCtrl.IsMuted;
                rowCtrl.IsMuted = nextMute;
                muteBtn.Content = nextMute ? "🔇" : "🔊";
                _ = Task.Run(() => _audio.SetSessionMuted(s.ProcessId, s.IsSystemSounds, nextMute));
            };

            top.Children.Add(pctText);
            top.Children.Add(muteBtn);
            top.Children.Add(new TextBlock
            {
                Text = s.AppName,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            stack.Children.Add(top);

            slider.PreviewMouseLeftButtonDown += (_, _) => _draggingSessionKey = s.SessionKey;
            slider.PreviewMouseLeftButtonUp += (_, _) => _draggingSessionKey = null;
            slider.ValueChanged += (_, args) =>
            {
                if (rowCtrl.SuppressSlider) return;
                int val = (int)Math.Round(args.NewValue);
                pctText.Text = $"{val}%";
                _ = Task.Run(() => _audio.SetSessionVolume(s.ProcessId, s.IsSystemSounds, val));
            };
            stack.Children.Add(slider);

            card.Child = stack;
            SessionsPanel.Children.Add(card);
        }
    }

    private void RenderProfiles()
    {
        ProfilesWrap.Children.Clear();
        var normalBtn = (Style)Resources["AudBtn"];
        var profiles = _audio.LoadProfiles();

        foreach (var p in profiles)
        {
            var prof = p;
            var pill = new Border
            {
                Background = (Brush)Application.Current.Resources["BrushPanelElevated"],
                BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 6, 4),
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };

            var applyBtn = new Button
            {
                Style = normalBtn,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(9, 4, 7, 4),
                Content = $"{prof.Icon} {prof.Name} ({prof.MasterVolume}%)",
                ToolTip = string.IsNullOrWhiteSpace(prof.OutputDeviceName)
                    ? $"Apply {prof.Name}: {prof.MasterVolume}% vol, mic {(prof.MicMuted ? "muted" : "live")}"
                    : $"Apply {prof.Name}: {prof.OutputDeviceName} @ {prof.MasterVolume}%, mic {(prof.MicMuted ? "muted" : "live")}",
            };
            applyBtn.Click += (_, _) =>
            {
                _ = Task.Run(() => _audio.ApplyProfile(prof)).ContinueWith(_ =>
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtAudioFeedback.Text = $"☆ Applied profile '{prof.Name}' ({prof.MasterVolume}%)";
                        _ = RefreshAsync(fullScan: true);
                    }));
            };
            row.Children.Add(applyBtn);

            if (profiles.Count > 1)
            {
                var delBtn = new Button
                {
                    Content = "×",
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
                    Padding = new Thickness(4, 2, 7, 2),
                    Cursor = Cursors.Hand,
                    FontSize = 11,
                    ToolTip = $"Remove '{prof.Name}' profile",
                };
                delBtn.Click += (_, _) =>
                {
                    _audio.DeleteProfile(prof.Id);
                    RenderProfiles();
                };
                row.Children.Add(delBtn);
            }

            pill.Child = row;
            ProfilesWrap.Children.Add(pill);
        }
    }

    private void SliderMasterVol_BeginDrag(object sender, MouseButtonEventArgs e) => _draggingMaster = true;
    private void SliderMasterVol_EndDrag(object sender, MouseButtonEventArgs e) => _draggingMaster = false;
    private void SliderMasterVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliders || _audio is null || TxtMasterVol is null) return;
        int val = (int)Math.Round(e.NewValue);
        TxtMasterVol.Text = $"{val}%";
        _ = Task.Run(() => _audio.SetMasterVolume(val, notify: false));
    }

    private void SliderMicVol_BeginDrag(object sender, MouseButtonEventArgs e) => _draggingMic = true;
    private void SliderMicVol_EndDrag(object sender, MouseButtonEventArgs e) => _draggingMic = false;
    private void SliderMicVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliders || _audio is null || TxtMicVol is null) return;
        int val = (int)Math.Round(e.NewValue);
        TxtMicVol.Text = $"{val}%";
        _ = Task.Run(() => _audio.SetMicVolume(val, notify: false));
    }

    private void BtnMasterMute_Click(object sender, RoutedEventArgs e)
    {
        _ = Task.Run(() => _audio.ToggleMasterMute());
    }

    private void BtnMicMute_Click(object sender, RoutedEventArgs e)
    {
        _ = Task.Run(() => _audio.ToggleMicMute());
    }

    private void BtnSaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtNewProfileName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            TxtAudioFeedback.Text = "! Enter a profile name first (e.g. 'Stream' or 'Speakers').";
            return;
        }
        var created = _audio.CaptureCurrentAsProfile(name);
        TxtNewProfileName.Text = "";
        RenderProfiles();
        TxtAudioFeedback.Text = $"☆ Saved profile '{created.Name}' ({created.MasterVolume}%)";
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        _lastDeviceSig = "";
        _lastSessionKeysSig = "";
        _ = RefreshAsync(fullScan: true);
        RenderProfiles();
        TxtAudioFeedback.Text = "↻ Refreshed audio devices & sessions.";
    }

    public void Dispose()
    {
        _disposed = true;
        _pollTimer.Stop();
        _audio.AudioStateChanged -= OnAudioStateChanged;
    }
}
