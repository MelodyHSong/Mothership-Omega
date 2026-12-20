using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Audio;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

public partial class FloatingStartPillWindow : Window, IDisposable
{
    private readonly MothershipDatabase _db;
    private readonly AudioControlService _audio;
    private readonly Action<Point?> _summonStartMenu;
    private readonly Action _openAudioDeck;
    private readonly DispatcherTimer _syncTimer;
    private int _refreshInFlight;

    public FloatingStartPillWindow(
        MothershipDatabase db,
        AudioControlService audio,
        Action<Point?> summonStartMenu,
        Action openAudioDeck)
    {
        InitializeComponent();
        _db = db;
        _audio = audio;
        _summonStartMenu = summonStartMenu;
        _openAudioDeck = openAudioDeck;

        _audio.AudioStateChanged += OnAudioStateChanged;
        _syncTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2.5) };
        _syncTimer.Tick += (_, _) =>
        {
            if (IsVisible) _ = RefreshAudioAsync();
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        RestorePosition();
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        DesktopWidgetWin32.ApplyWidgetStyle(
            hwnd,
            clickThrough: false,
            WidgetZLayer.AlwaysOnTop,
            (int)Math.Round(Left * sx),
            (int)Math.Round(Top * sy),
            (int)Math.Round(ActualWidth * sx),
            (int)Math.Round(ActualHeight * sy));
        _ = RefreshAudioAsync();
        _syncTimer.Start();
    }

    private void RestorePosition()
    {
        var savedX = _db.GetSetting("start_pill_x", "");
        var savedY = _db.GetSetting("start_pill_y", "");
        if (double.TryParse(savedX, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
            double.TryParse(savedY, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
        {
            Left = x;
            Top = y;
            return;
        }

        // Default: bottom-left of Primary Monitor
        var monitors = MonitorService.GetMonitors();
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
        if (primary is not null)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            int workBottom = primary.WorkY + primary.WorkHeight;
            Left = (primary.WorkX + 24) / sx;
            Top = (workBottom - 64 * sy) / sy;
        }
    }

    private void SavePosition()
    {
        _db.SetSetting("start_pill_x", Left.ToString("0.0", CultureInfo.InvariantCulture));
        _db.SetSetting("start_pill_y", Top.ToString("0.0", CultureInfo.InvariantCulture));
    }

    private void OnAudioStateChanged(object? sender, EventArgs e)
    {
        if (IsVisible)
            _ = RefreshAudioAsync();
    }

    private async Task RefreshAudioAsync()
    {
        if (Interlocked.CompareExchange(ref _refreshInFlight, 1, 0) != 0)
            return;
        try
        {
            var quick = await Task.Run(() => _audio.CaptureQuickMasterSnapshot());
            await Dispatcher.InvokeAsync(() =>
            {
                TxtPillAudioIcon.Text = quick.IsMasterMuted ? "🔇" : (quick.MasterVolumePercent >= 60 ? "🔊" : "🔉");
                TxtPillAudioIcon.Foreground = (Brush)Application.Current.Resources[
                    quick.IsMasterMuted ? "BrushDestructive" : "BrushAccentPrimary"];
                TxtPillAudioVol.Text = quick.IsMasterMuted ? "MUTE" : $"{quick.MasterVolumePercent}%";
            }, DispatcherPriority.Background);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _refreshInFlight, 0);
        }
    }

    private void DragHandle_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
            SavePosition();
        }
    }

    private void AppsPill_Click(object sender, MouseButtonEventArgs e)
    {
        var pt = PointToScreen(new Point(0, ActualHeight / 2.0));
        _summonStartMenu(pt);
    }

    private void AudioPill_Click(object sender, MouseButtonEventArgs e) => _openAudioDeck();

    private void AudioPill_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle)
        {
            _ = Task.Run(() => _audio.ToggleMasterMute()).ContinueWith(_ => _ = RefreshAudioAsync());
            e.Handled = true;
        }
    }

    private void AudioPill_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        int step = e.Delta > 0 ? 2 : -2;
        _ = Task.Run(() => _audio.StepMasterVolume(step)).ContinueWith(_ => _ = RefreshAudioAsync());
        e.Handled = true;
    }

    public void Dispose()
    {
        _syncTimer.Stop();
        _audio.AudioStateChanged -= OnAudioStateChanged;
    }
}
