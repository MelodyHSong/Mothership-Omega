using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Win32;

namespace Mothership.Widgets;

public partial class FocusTerrariumWidget : Window
{
    private readonly Action<FocusWidgetConfig> _onConfigUpdatedByDrag;
    private readonly DispatcherTimer _timer;

    private FocusWidgetConfig _config;
    private bool _isRunning;
    private bool _isBreak;
    private int _remainingSeconds;
    private int _totalPhaseSeconds;
    private int _completedSprints;

    private bool _isDragging;
    private int _dragOffsetX;
    private int _dragOffsetY;

    public bool IsRunning => _isRunning;
    public bool IsBreakPhase => _isBreak;
    public int CompletedSprints => _completedSprints;
    public string FormattedCountdown => $"{_remainingSeconds / 60:00}:{_remainingSeconds % 60:00}";

    public event EventHandler? TimerStateChanged;

    public FocusTerrariumWidget(FocusWidgetConfig config, Action<FocusWidgetConfig> onConfigUpdatedByDrag)
    {
        InitializeComponent();
        _config = config;
        _onConfigUpdatedByDrag = onConfigUpdatedByDrag;

        _totalPhaseSeconds = Math.Max(1, config.FocusMinutes) * 60;
        _remainingSeconds = _totalPhaseSeconds;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => OnSecondTick();
    }

    public void ApplyConfig(FocusWidgetConfig config)
    {
        bool durationsChanged = _config.FocusMinutes != config.FocusMinutes || _config.BreakMinutes != config.BreakMinutes;
        _config = config;
        Opacity = Math.Clamp(config.Opacity, 0.25, 1.0);

        if (durationsChanged && !_isRunning)
        {
            _totalPhaseSeconds = Math.Max(1, _isBreak ? config.BreakMinutes : config.FocusMinutes) * 60;
            _remainingSeconds = _totalPhaseSeconds;
        }

        bool unlocked = !config.ClickThrough;
        DragBadge.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        TxtSprintCount.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;
        Cursor = unlocked ? Cursors.SizeAll : Cursors.Arrow;
        CardBorder.BorderBrush = (Brush)Application.Current.Resources[unlocked ? "BrushWarmAlert" : "BrushBorderSubtle"];

        TxtFooter.Text = $"{config.FocusMinutes}m focus • {config.BreakMinutes}m break";
        UpdateVisuals();
        UpdateLayout();
        ApplyWin32Placement();
    }

    public void ToggleStartPause()
    {
        _isRunning = !_isRunning;
        if (_isRunning) _timer.Start();
        else _timer.Stop();
        UpdateVisuals();
        TimerStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ResetTimer()
    {
        _isRunning = false;
        _isBreak = false;
        _timer.Stop();
        _totalPhaseSeconds = Math.Max(1, _config.FocusMinutes) * 60;
        _remainingSeconds = _totalPhaseSeconds;
        UpdateVisuals();
        TimerStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSecondTick()
    {
        if (!_isRunning) return;
        if (_remainingSeconds > 0)
        {
            _remainingSeconds--;
            UpdateVisuals();
            TimerStateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Phase completed!
        if (_config.ChimeEnabled)
        {
            try { SystemSounds.Asterisk.Play(); } catch { }
        }

        if (!_isBreak)
        {
            _completedSprints++;
            _isBreak = true;
            _totalPhaseSeconds = Math.Max(1, _config.BreakMinutes) * 60;
        }
        else
        {
            _isBreak = false;
            _totalPhaseSeconds = Math.Max(1, _config.FocusMinutes) * 60;
        }
        _remainingSeconds = _totalPhaseSeconds;
        UpdateVisuals();
        TimerStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateVisuals()
    {
        double progress = _totalPhaseSeconds > 0
            ? Math.Clamp(1.0 - (_remainingSeconds / (double)_totalPhaseSeconds), 0.0, 1.0)
            : 0.0;

        TxtCountdown.Text = FormattedCountdown;
        TxtSprintCount.Text = $"☆ {_completedSprints}";
        TxtPhase.Text = _isBreak ? "☾ COSMIC BREAK" : "✦ ORBITAL FOCUS";
        TxtStateHint.Text = _isRunning ? (_isBreak ? "RESTING" : "GROWING") : "PAUSED";

        if (_isBreak)
        {
            TxtSprout.Text = "☾";
            SetRingColor("BrushAccentSecondary");
        }
        else
        {
            TxtSprout.Text = progress < 0.34 ? "🌱" : (progress < 0.72 ? "🌿" : "✦");
            SetRingColor(progress >= 0.72 ? "BrushSuccess" : "BrushAccentPrimary");
        }

        DrawProgressArc(Math.Max(0.015, progress));
    }

    private void SetRingColor(string brushKey)
    {
        if (Application.Current?.Resources[brushKey] is Brush b)
        {
            RingArc.Stroke = b;
            TxtPhase.Foreground = b;
        }
    }

    private void DrawProgressArc(double fraction)
    {
        // Draw circular arc centered at (68, 68), radius 63, starting from 12 o'clock (-90°)
        const double cx = 68.0, cy = 68.0, r = 63.0;
        double clamped = Math.Clamp(fraction, 0.005, 0.999);
        double angleDeg = clamped * 360.0;
        double endRad = (angleDeg - 90.0) * Math.PI / 180.0;

        var startPt = new Point(cx, cy - r);
        var endPt = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

        var fig = new PathFigure { StartPoint = startPt, IsClosed = false };
        fig.Segments.Add(new ArcSegment
        {
            Point = endPt,
            Size = new Size(r, r),
            IsLargeArc = angleDeg > 180.0,
            SweepDirection = SweepDirection.Clockwise,
        });

        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        RingArc.Data = geo;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);
        ApplyConfig(_config);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == DesktopWidgetWin32.WmWindowPosChanging && _config.PinToDesktop && !_isDragging)
        {
            var wp = Marshal.PtrToStructure<WindowPos>(lParam);
            wp.hwndInsertAfter = new IntPtr(1); // HWND_BOTTOM
            Marshal.StructureToPtr(wp, lParam, false);
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    private void ApplyWin32Placement()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;

        var monitors = MonitorService.GetMonitors();
        if (monitors.Count == 0) return;

        int monIdx = Math.Clamp(_config.Monitor, 0, monitors.Count - 1);
        var mon = monitors[monIdx];

        var (_, _, curW, curH) = DesktopWidgetWin32.GetRect(hwnd);
        int w = curW > 40 ? curW : (int)Math.Max(220, ActualWidth);
        int h = curH > 40 ? curH : (int)Math.Max(220, ActualHeight);

        var (x, y) = ComputePosition(mon, w, h);
        var layer = _config.PinToDesktop ? WidgetZLayer.DesktopPinned : WidgetZLayer.AlwaysOnTop;
        DesktopWidgetWin32.ApplyWidgetStyle(hwnd, _config.ClickThrough, layer, x, y, w, h);
    }

    private (int X, int Y) ComputePosition(MonitorDescriptor mon, int w, int h)
    {
        int wx = mon.WorkX, wy = mon.WorkY, ww = mon.WorkWidth, wh = mon.WorkHeight;
        int mx = _config.MarginX, my = _config.MarginY;

        return (_config.Anchor ?? "bottom-right").ToLowerInvariant() switch
        {
            "top-left" => (wx + mx, wy + my),
            "top-right" => (wx + ww - w - mx, wy + my),
            "bottom-left" => (wx + mx, wy + wh - h - my),
            "center" => (wx + (ww - w) / 2, wy + (wh - h) / 2),
            "custom" => (wx + Math.Clamp(_config.CustomX, 0, Math.Max(0, ww - w)), wy + Math.Clamp(_config.CustomY, 0, Math.Max(0, wh - h))),
            _ => (wx + ww - w - mx, wy + wh - h - my),
        };
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_config.ClickThrough) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        var (cx, cy) = DesktopWidgetWin32.GetCursorPosition();
        var (wx, wy, _, _) = DesktopWidgetWin32.GetRect(hwnd);
        _dragOffsetX = cx - wx;
        _dragOffsetY = cy - wy;
        _isDragging = true;
        CaptureMouse();
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || _config.ClickThrough) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        var (cx, cy) = DesktopWidgetWin32.GetCursorPosition();
        var layer = _config.PinToDesktop ? WidgetZLayer.DesktopPinned : WidgetZLayer.AlwaysOnTop;
        DesktopWidgetWin32.MoveFast(hwnd, cx - _dragOffsetX, cy - _dragOffsetY, layer);
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        var hwnd = new WindowInteropHelper(this).Handle;
        var (nx, ny, w, h) = DesktopWidgetWin32.GetRect(hwnd);
        int midX = nx + w / 2, midY = ny + h / 2;

        var monitors = MonitorService.GetMonitors();
        var mon = monitors.FirstOrDefault(m =>
            midX >= m.BoundsX && midX < m.BoundsX + m.BoundsWidth &&
            midY >= m.BoundsY && midY < m.BoundsY + m.BoundsHeight) ?? monitors.FirstOrDefault();

        if (mon is not null)
        {
            _config.Monitor = mon.Index;
            _config.Anchor = "custom";
            _config.CustomX = Math.Max(0, nx - mon.WorkX);
            _config.CustomY = Math.Max(0, ny - mon.WorkY);
            _onConfigUpdatedByDrag(_config);
        }
    }
}
