using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Mothership.Audio;

public partial class AudioDeckView : UserControl, IDisposable
{
    private readonly AudioControlService _audio;
    private readonly DispatcherTimer _pollTimer;
    private bool _suppressSliders = true;
    private bool _draggingMaster;
    private bool _draggingMic;
    private string? _draggingSessionKey;
    private string _lastDeviceSig = "";
    private string _lastSessionSig = "";

    public AudioDeckView(AudioControlService audio)
    {
        _audio = audio;
        InitializeComponent();
        _suppressSliders = false;

        _audio.AudioStateChanged += OnAudioStateChanged;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _pollTimer.Tick += (_, _) =>
        {
            if (IsVisible)
                RefreshLive(forceFull: false);
        };

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                RefreshLive(forceFull: true);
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
            RefreshLive(forceFull: true);
            RenderProfiles();
            if (IsVisible) _pollTimer.Start();
        };
    }

    private void OnAudioStateChanged(object? sender, EventArgs e)
    {
        if (!IsVisible) return;
        Dispatcher.BeginInvoke(() => RefreshLive(forceFull: true));
    }

    public void RefreshLive(bool forceFull)
    {
        var snap = _audio.CaptureSnapshot(includeSessions: true);

        TxtDefaultOutput.Text = snap.DefaultOutputName;
        TxtDefaultInput.Text = snap.DefaultInputName;

        if (!_draggingMaster)
        {
            _suppressSliders = true;
            SliderMasterVol.Value = snap.MasterVolumePercent;
            TxtMasterVol.Text = $"{snap.MasterVolumePercent}%";
            _suppressSliders = false;
        }

        BtnMasterMute.Content = snap.IsMasterMuted ? "🔇 Muted" : "🔊 Active";
        BtnMasterMute.Foreground = (Brush)Application.Current.Resources[
            snap.IsMasterMuted ? "BrushDestructive" : "BrushSuccess"];

        // Animate peak meter bar smoothly
        if (MasterPeakFill.Parent is FrameworkElement barHost && barHost.ActualWidth > 4)
        {
            double targetW = snap.IsMasterMuted ? 0 : barHost.ActualWidth * Math.Clamp(snap.MasterPeak, 0f, 1f);
            MasterPeakFill.Width = targetW;
        }

        SliderMicVol.IsEnabled = snap.HasMic;
        BtnMicMute.IsEnabled = snap.HasMic;
        if (!_draggingMic)
        {
            _suppressSliders = true;
            SliderMicVol.Value = snap.MicVolumePercent;
            TxtMicVol.Text = snap.HasMic ? $"{snap.MicVolumePercent}%" : "—";
            _suppressSliders = false;
        }

        BtnMicMute.Content = snap.IsMicMuted ? "🔇 Mic Muted" : "🎙 Mic Live";
        BtnMicMute.Foreground = (Brush)Application.Current.Resources[
            snap.IsMicMuted ? "BrushWarmAlert" : "BrushSuccess"];

        // Rebuild device lists only when devices or default changed
        var devSig = string.Join("|", snap.OutputDevices.Select(d => $"{d.Id}:{d.IsDefault}"))
                     + "#" + string.Join("|", snap.InputDevices.Select(d => $"{d.Id}:{d.IsDefault}"));
        if (forceFull || devSig != _lastDeviceSig)
        {
            _lastDeviceSig = devSig;
            RenderDevices(OutputDevicesPanel, snap.OutputDevices);
            RenderDevices(InputDevicesPanel, snap.InputDevices);
        }

        // Rebuild per-app mixer list when sessions change (skip while actively dragging a session slider)
        TxtSessionCount.Text = $"{snap.Sessions.Count} active {(snap.Sessions.Count == 1 ? "app" : "apps")}";
        var sessSig = string.Join("|", snap.Sessions.Select(s => $"{s.SessionKey}:{s.IsMuted}:{(int)(s.Volume * 100)}"));
        if (_draggingSessionKey is null && (forceFull || sessSig != _lastSessionSig))
        {
            _lastSessionSig = sessSig;
            RenderSessions(snap.Sessions);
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
                if (_audio.SwitchDefaultDevice(dev.Id))
                {
                    TxtAudioFeedback.Text = $"✓ Switched default {dev.DeviceKind.ToLowerInvariant()} → {dev.FriendlyName}";
                    RefreshLive(forceFull: true);
                }
            };
            host.Children.Add(btn);
        }
    }

    private void RenderSessions(List<AudioSessionInfo> sessions)
    {
        SessionsPanel.Children.Clear();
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
            muteBtn.Click += (_, _) =>
            {
                _audio.SetSessionMuted(s.ProcessId, s.IsSystemSounds, !s.IsMuted);
                RefreshLive(forceFull: true);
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

            var slider = new Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = Math.Round(s.Volume * 100f),
                VerticalAlignment = VerticalAlignment.Center,
            };
            slider.PreviewMouseLeftButtonDown += (_, _) => _draggingSessionKey = s.SessionKey;
            slider.PreviewMouseLeftButtonUp += (_, _) => _draggingSessionKey = null;
            slider.ValueChanged += (_, args) =>
            {
                int val = (int)Math.Round(args.NewValue);
                pctText.Text = $"{val}%";
                _audio.SetSessionVolume(s.ProcessId, s.IsSystemSounds, val);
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
                _audio.ApplyProfile(prof);
                TxtAudioFeedback.Text = $"☆ Applied profile '{prof.Name}' ({prof.MasterVolume}%)";
                RefreshLive(forceFull: true);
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
        _audio.SetMasterVolume(val);
    }

    private void SliderMicVol_BeginDrag(object sender, MouseButtonEventArgs e) => _draggingMic = true;
    private void SliderMicVol_EndDrag(object sender, MouseButtonEventArgs e) => _draggingMic = false;
    private void SliderMicVol_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliders || _audio is null || TxtMicVol is null) return;
        int val = (int)Math.Round(e.NewValue);
        TxtMicVol.Text = $"{val}%";
        _audio.SetMicVolume(val);
    }

    private void BtnMasterMute_Click(object sender, RoutedEventArgs e)
    {
        _audio.ToggleMasterMute();
        RefreshLive(forceFull: true);
    }

    private void BtnMicMute_Click(object sender, RoutedEventArgs e)
    {
        _audio.ToggleMicMute();
        RefreshLive(forceFull: true);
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
        RefreshLive(forceFull: true);
        RenderProfiles();
        TxtAudioFeedback.Text = "↻ Refreshed audio devices & sessions.";
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        _audio.AudioStateChanged -= OnAudioStateChanged;
    }
}
