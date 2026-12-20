using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Telemetry;
using Mothership.Visor;
using Mothership.Win32;

namespace Mothership.Widgets;

public partial class NativeTelemetryWidget : Window
{
    private readonly SystemTelemetryService _telemetry;
    private readonly VisorTelemetryService _visor = new();
    private readonly Action<WidgetConfig> _onConfigUpdatedByDrag;
    private readonly DispatcherTimer _timer;

    private WidgetConfig _config;
    private int _netTick;
    private int _refreshInFlight;
    private bool _pingBusy;
    private bool _isDragging;
    private int _dragOffsetX;
    private int _dragOffsetY;

    public NativeTelemetryWidget(
        WidgetConfig config,
        SystemTelemetryService telemetry,
        Action<WidgetConfig> onConfigUpdatedByDrag)
    {
        InitializeComponent();
        _config = config;
        _telemetry = telemetry;
        _onConfigUpdatedByDrag = onConfigUpdatedByDrag;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1500) };
        _timer.Tick += (_, _) => _ = RefreshMetricsAsync();
    }

    public void ApplyConfig(WidgetConfig config)
    {
        _config = config;
        Width = Math.Clamp(config.Width, 210, 540) + 20;
        Opacity = Math.Clamp(config.Opacity, 0.25, 1.0);

        RowCpu.Visibility = config.ShowCpu ? Visibility.Visible : Visibility.Collapsed;
        RowRam.Visibility = config.ShowRam ? Visibility.Visible : Visibility.Collapsed;
        RowDisk.Visibility = config.ShowDisk ? Visibility.Visible : Visibility.Collapsed;
        RowNetwork.Visibility = config.ShowNetwork ? Visibility.Visible : Visibility.Collapsed;
        TxtUptime.Visibility = config.ShowUptime ? Visibility.Visible : Visibility.Collapsed;
        TxtDiskLbl.Text = $"DSK {config.DiskDrive.TrimEnd('\\')}";

        bool unlocked = !config.ClickThrough;
        DragBadge.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        StarBadge.Visibility = unlocked ? Visibility.Collapsed : Visibility.Visible;
        Cursor = unlocked ? Cursors.SizeAll : Cursors.Arrow;
        CardBorder.BorderBrush = (Brush)Application.Current.Resources[unlocked ? "BrushWarmAlert" : "BrushBorderSubtle"];

        UpdateLayout();
        ApplyWin32Placement();
        _ = RefreshMetricsAsync();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(WndProc);

        ApplyConfig(_config);
        _timer.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Keep desktop-pinned widgets cleanly at the bottom z-order layer (survives Win+D!)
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
        public int x;
        public int y;
        public int cx;
        public int cy;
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
        int h = curH > 40 ? curH : (int)Math.Max(160, ActualHeight);

        var (x, y) = ComputePosition(mon, w, h);
        var layer = _config.PinToDesktop ? WidgetZLayer.DesktopPinned : WidgetZLayer.AlwaysOnTop;
        DesktopWidgetWin32.ApplyWidgetStyle(hwnd, _config.ClickThrough, layer, x, y, w, h);
    }

    private (int X, int Y) ComputePosition(MonitorDescriptor mon, int w, int h)
    {
        int wx = mon.WorkX, wy = mon.WorkY, ww = mon.WorkWidth, wh = mon.WorkHeight;
        int mx = _config.MarginX, my = _config.MarginY;

        return (_config.Anchor ?? "top-right").ToLowerInvariant() switch
        {
            "top-left" => (wx + mx, wy + my),
            "top-center" => (wx + (ww - w) / 2, wy + my),
            "bottom-left" => (wx + mx, wy + wh - h - my),
            "bottom-center" => (wx + (ww - w) / 2, wy + wh - h - my),
            "bottom-right" => (wx + ww - w - mx, wy + wh - h - my),
            "center" => (wx + (ww - w) / 2, wy + (wh - h) / 2),
            "custom" => (wx + Math.Clamp(_config.CustomX, 0, Math.Max(0, ww - w)), wy + Math.Clamp(_config.CustomY, 0, Math.Max(0, wh - h))),
            _ => (wx + ww - w - mx, wy + my),
        };
    }

    private async Task RefreshMetricsAsync()
    {
        if (Interlocked.CompareExchange(ref _refreshInFlight, 1, 0) != 0)
            return;

        try
        {
            var cfg = _config;
            var (snap, hasNet, dlSpeed, ulSpeed) = await Task.Run(() =>
            {
                var sys = _telemetry.CaptureSystemMetrics(cfg.DiskDrive);
                if (cfg.ShowNetwork)
                {
                    var net = _visor.SampleBandwidthAndRecord();
                    return (sys, true, net.DownloadBytesPerSec, net.UploadBytesPerSec);
                }
                return (sys, false, 0.0, 0.0);
            });

            await Dispatcher.InvokeAsync(() =>
            {
                var fmt = cfg.Time24h
                    ? (cfg.ShowSeconds ? "HH:mm:ss" : "HH:mm")
                    : (cfg.ShowSeconds ? "h:mm:ss tt" : "h:mm tt");

                TxtTime.Text = snap.TimestampLocal.ToString(fmt);
                TxtDate.Text = snap.TimestampLocal.ToString("ddd • MMM dd, yyyy");

                BarCpu.Value = snap.CpuPercent;
                TxtCpuVal.Text = $"{snap.CpuPercent:0}%";
                BarCpu.Foreground = (Brush)Application.Current.Resources[
                    snap.CpuPercent >= 85 ? "BrushDestructive" : (snap.CpuPercent >= 65 ? "BrushWarmAlert" : "BrushSuccess")];

                BarRam.Value = snap.RamPercent;
                TxtRamVal.Text = $"{snap.RamUsedGb:0.0}/{snap.RamTotalGb:0} GB ({snap.RamPercent:0}%)";

                BarDisk.Value = snap.DiskPercent;
                TxtDiskVal.Text = $"{snap.DiskFreeGb:0} GB free ({snap.DiskPercent:0}%)";

                TxtUptime.Text = $"UP {snap.UptimeDisplay}";

                if (cfg.ShowNetwork && hasNet)
                {
                    TxtNetVal.Text = $"↓ {VisorTelemetryService.FormatSpeed(dlSpeed)}  ↑ {VisorTelemetryService.FormatSpeed(ulSpeed)}";
                    TxtNetAlien.Text = _visor.PickKaomoji(_visor.CurrentHealth, _netTick / 6);
                    TxtNetPing.Text = _visor.CurrentLatencyMs >= 0 ? $"{_visor.CurrentLatencyMs:0}ms" : "OFFLINE";
                    var pingBrushKey = _visor.CurrentHealth switch
                    {
                        LinkHealth.Dropped => "BrushDestructive",
                        LinkHealth.Marginal => "BrushWarmAlert",
                        _ => "BrushSuccess",
                    };
                    if (Application.Current?.Resources[pingBrushKey] is Brush pb)
                        TxtNetPing.Foreground = pb;

                    _netTick++;
                    if (_netTick % 4 == 1 && !_pingBusy)
                    {
                        _pingBusy = true;
                        _ = Task.Run(async () =>
                        {
                            try { await _visor.ProbeLatencyAsync(); }
                            finally { _pingBusy = false; }
                        });
                    }
                }
            }, DispatcherPriority.Background);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _refreshInFlight, 0);
        }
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
