using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Mothership.Maintenance;

namespace Mothership.Visor;

public partial class StellarVisorView : UserControl, IDisposable
{
    private readonly VisorTelemetryService _service;
    private readonly DispatcherTimer _sampleTimer;
    private readonly DispatcherTimer _pingTimer;
    private readonly DispatcherTimer _loreTimer;

    private bool _paused;
    private bool _pingInFlight;
    private bool _cleanupBusy;
    private List<ListeningPortInfo> _allPorts = [];
    private bool _ready;
    private bool _disposed;
    private int _loreTick;

    public event EventHandler<string>? OpenLoreFileRequested;

    public StellarVisorView(VisorTelemetryService service)
    {
        InitializeComponent();
        _service = service;

        ComboBeacon.Text = _service.PingTarget;
        RefreshAdapterInfo();
        RefreshLoreBanner();

        _sampleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _sampleTimer.Tick += (_, _) => SampleTick();

        _pingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        _pingTimer.Tick += async (_, _) => await PingTickAsync();

        _loreTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
        _loreTimer.Tick += (_, _) =>
        {
            _loreTick++;
            RefreshLoreBanner();
        };

        _ready = true;
        StartTimers();
        _ = PingTickAsync();
    }

    private void StartTimers()
    {
        if (_disposed || _paused) return;
        _sampleTimer.Start();
        _pingTimer.Start();
        _loreTimer.Start();
    }

    private void StopTimers()
    {
        _sampleTimer.Stop();
        _pingTimer.Stop();
        _loreTimer.Stop();
    }

    private void RefreshAdapterInfo()
    {
        var adapter = _service.DetectActiveAdapter();
        TxtAdapterName.Text = $"{adapter.Name} ({adapter.LinkSpeedText})";
        TxtAdapterSub.Text = $"IP: {adapter.IPv4}  •  MAC: {adapter.MacAddress}";
    }

    private void RefreshLoreBanner()
    {
        TxtKaomoji.Text = _service.PickKaomoji(_service.CurrentHealth, _loreTick);
        TxtChatter.Text = $"☆ {_service.PickChatter(_loreTick)}";
    }

    private void SampleTick()
    {
        if (_disposed || _paused) return;
        _service.SampleBandwidthAndRecord();
        UpdateMetricsUi();
        RenderCharts();
    }

    private async Task PingTickAsync()
    {
        if (_disposed || _paused || _pingInFlight) return;
        _pingInFlight = true;
        try
        {
            await _service.ProbeLatencyAsync();
            if (_disposed) return;
            UpdateHealthUi();
        }
        finally
        {
            _pingInFlight = false;
        }
    }

    private void UpdateMetricsUi()
    {
        TxtDownNow.Text = VisorTelemetryService.FormatSpeed(_service.CurrentDownBps);
        TxtDownSub.Text = $"Peak: {VisorTelemetryService.FormatSpeed(_service.PeakDownBps)}  •  Total: {VisorTelemetryService.FormatBytes(_service.SessionTotalDownBytes)}";

        TxtUpNow.Text = VisorTelemetryService.FormatSpeed(_service.CurrentUpBps);
        TxtUpSub.Text = $"Peak: {VisorTelemetryService.FormatSpeed(_service.PeakUpBps)}  •  Total: {VisorTelemetryService.FormatBytes(_service.SessionTotalUpBytes)}";

        TxtPingNow.Text = _service.CurrentLatencyMs >= 0 ? $"{_service.CurrentLatencyMs:0.0} ms" : "OFFLINE";
        TxtPingSub.Text = $"Jitter: {_service.JitterMs:0.0}ms  •  Loss: {_service.PacketLossPercent:0.0}%";
        UpdateHealthUi();
    }

    private void UpdateHealthUi()
    {
        var (label, brushKey) = _service.CurrentHealth switch
        {
            LinkHealth.Dropped => ("● DROPPED", "BrushDestructive"),
            LinkHealth.Marginal => ("● MARGINAL", "BrushWarmAlert"),
            _ => ("● OPTIMAL", "BrushSuccess"),
        };

        TxtHealthBadge.Text = label;
        if (Application.Current?.Resources[brushKey] is Brush b)
        {
            TxtHealthBadge.Foreground = b;
            HealthBadge.BorderBrush = b;
        }
        TxtKaomoji.Text = _service.PickKaomoji(_service.CurrentHealth, _loreTick);
    }

    private void RenderCharts()
    {
        RenderBandwidthChart();
        RenderLatencyChart();
    }

    private void RenderBandwidthChart()
    {
        BwCanvas.Children.Clear();
        double w = BwCanvas.ActualWidth;
        double h = BwCanvas.ActualHeight;
        if (w < 20 || h < 20) return;

        var hist = _service.History;
        double maxBps = 64 * 1024; // minimum 64 KB/s floor
        foreach (var s in hist)
        {
            if (s.DownloadBytesPerSec > maxBps) maxBps = s.DownloadBytesPerSec;
            if (s.UploadBytesPerSec > maxBps) maxBps = s.UploadBytesPerSec;
        }
        maxBps *= 1.15;
        TxtBwScale.Text = $"Max: {VisorTelemetryService.FormatSpeed(maxBps)}";

        DrawGridLines(BwCanvas, w, h, 3);
        if (hist.Count < 2) return;

        var dlColor = ResolveColor("BrushAccentPrimary", Color.FromRgb(94, 214, 198));
        var ulColor = ResolveColor("BrushAccentSecondary", Color.FromRgb(167, 155, 255));

        DrawSeriesWithArea(BwCanvas, w, h, hist.Select(s => s.DownloadBytesPerSec).ToList(), maxBps, dlColor, fillAlpha: 46, strokeWidth: 2.0);
        DrawSeriesWithArea(BwCanvas, w, h, hist.Select(s => s.UploadBytesPerSec).ToList(), maxBps, ulColor, fillAlpha: 28, strokeWidth: 1.6);
    }

    private void RenderLatencyChart()
    {
        PingCanvas.Children.Clear();
        double w = PingCanvas.ActualWidth;
        double h = PingCanvas.ActualHeight;
        if (w < 20 || h < 20) return;

        var hist = _service.History;
        double maxMs = Math.Max(140.0, _service.MarginalThresholdMs * 1.4);
        foreach (var s in hist)
        {
            if (s.LatencyMs > maxMs) maxMs = s.LatencyMs * 1.15;
        }
        TxtPingScale.Text = $"Max: {maxMs:0} ms";

        DrawGridLines(PingCanvas, w, h, 3);

        // Dashed amber marginal latency threshold line
        double threshY = h - Math.Clamp(_service.MarginalThresholdMs / maxMs, 0.0, 1.0) * (h - 6) - 3;
        var warnBrush = Application.Current?.Resources["BrushWarmAlert"] as Brush ?? Brushes.Goldenrod;
        PingCanvas.Children.Add(new Line
        {
            X1 = 0,
            X2 = w,
            Y1 = threshY,
            Y2 = threshY,
            Stroke = warnBrush,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 4 },
            Opacity = 0.55,
        });

        if (hist.Count < 2) return;

        var okColor = ResolveColor("BrushSuccess", Color.FromRgb(127, 224, 158));
        var dropBrush = Application.Current?.Resources["BrushDestructive"] as Brush ?? Brushes.IndianRed;

        var pts = new PointCollection();
        double stepX = w / Math.Max(1, hist.Count - 1);
        for (int i = 0; i < hist.Count; i++)
        {
            double x = i * stepX;
            double ms = hist[i].LatencyMs;
            if (ms < 0)
            {
                // Draw red vertical drop spike
                PingCanvas.Children.Add(new Line
                {
                    X1 = x,
                    X2 = x,
                    Y1 = 4,
                    Y2 = h - 4,
                    Stroke = dropBrush,
                    StrokeThickness = 1.5,
                    Opacity = 0.75,
                });
                continue;
            }

            double y = h - Math.Clamp(ms / maxMs, 0.0, 1.0) * (h - 8) - 4;
            pts.Add(new Point(x, y));
        }

        if (pts.Count >= 2)
        {
            var areaPts = new PointCollection(pts);
            areaPts.Add(new Point(pts[^1].X, h));
            areaPts.Add(new Point(pts[0].X, h));

            PingCanvas.Children.Add(new Polygon
            {
                Points = areaPts,
                Fill = new SolidColorBrush(Color.FromArgb(36, okColor.R, okColor.G, okColor.B)),
            });
            PingCanvas.Children.Add(new Polyline
            {
                Points = pts,
                Stroke = new SolidColorBrush(okColor),
                StrokeThickness = 2.0,
                StrokeLineJoin = PenLineJoin.Round,
            });
        }
    }

    private static void DrawGridLines(Canvas canvas, double w, double h, int rows)
    {
        var gridBrush = Application.Current?.Resources["BrushBorderSubtle"] as Brush ?? Brushes.Gray;
        for (int i = 1; i <= rows; i++)
        {
            double y = h * i / (rows + 1);
            canvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = w,
                Y1 = y,
                Y2 = y,
                Stroke = gridBrush,
                StrokeThickness = 0.7,
                Opacity = 0.32,
            });
        }
    }

    private static void DrawSeriesWithArea(
        Canvas canvas,
        double w,
        double h,
        List<double> values,
        double maxVal,
        Color color,
        byte fillAlpha,
        double strokeWidth)
    {
        var pts = new PointCollection();
        double stepX = w / Math.Max(1, values.Count - 1);
        for (int i = 0; i < values.Count; i++)
        {
            double x = i * stepX;
            double ratio = Math.Clamp(values[i] / Math.Max(1.0, maxVal), 0.0, 1.0);
            double y = h - ratio * (h - 8) - 4;
            pts.Add(new Point(x, y));
        }

        var area = new PointCollection(pts);
        area.Add(new Point(w, h));
        area.Add(new Point(0, h));

        canvas.Children.Add(new Polygon
        {
            Points = area,
            Fill = new SolidColorBrush(Color.FromArgb(fillAlpha, color.R, color.G, color.B)),
        });

        canvas.Children.Add(new Polyline
        {
            Points = pts,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = strokeWidth,
            StrokeLineJoin = PenLineJoin.Round,
        });
    }

    private static Color ResolveColor(string brushKey, Color fallback)
    {
        if (Application.Current?.Resources[brushKey] is SolidColorBrush scb)
            return scb.Color;
        return fallback;
    }

    private void ApplyBeaconTarget()
    {
        if (!_ready) return;
        var t = ComboBeacon.Text?.Trim();
        if (!string.IsNullOrWhiteSpace(t))
        {
            _service.PingTarget = t;
            _ = PingTickAsync();
        }
    }

    // ------------------------------------------------------------------
    // EVENT HANDLERS
    // ------------------------------------------------------------------
    private void UserControl_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!_ready || _disposed) return;
        if (IsVisible)
        {
            RefreshAdapterInfo();
            StartTimers();
            RenderCharts();
        }
        else
        {
            StopTimers();
        }
    }

    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_ready) RenderCharts();
    }

    private void ComboBeacon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        if (ComboBeacon.SelectedItem is ComboBoxItem item && item.Content?.ToString() is { Length: > 0 } host)
        {
            _service.PingTarget = host;
            _ = PingTickAsync();
        }
    }

    private void ComboBeacon_LostFocus(object sender, RoutedEventArgs e) => ApplyBeaconTarget();

    private void ComboBeacon_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            ApplyBeaconTarget();
        }
    }

    private void BtnPause_Click(object sender, RoutedEventArgs e)
    {
        _paused = !_paused;
        BtnPause.Content = _paused ? "▶ Resume" : "⏸ Pause";
        if (_paused) StopTimers();
        else StartTimers();
    }

    public void OpenNetworkCleanupPanel()
    {
        PortRadarPanel.Visibility = Visibility.Collapsed;
        NetCleanupPanel.Visibility = Visibility.Visible;
    }

    public void OpenPortRadarPanel()
    {
        NetCleanupPanel.Visibility = Visibility.Collapsed;
        PortRadarPanel.Visibility = Visibility.Visible;
        _ = RefreshPortRadarAsync();
    }

    private void BtnNetCleanup_Click(object sender, RoutedEventArgs e)
    {
        bool open = NetCleanupPanel.Visibility != Visibility.Visible;
        if (open) PortRadarPanel.Visibility = Visibility.Collapsed;
        NetCleanupPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnPortRadar_Click(object sender, RoutedEventArgs e)
    {
        bool open = PortRadarPanel.Visibility != Visibility.Visible;
        if (open) NetCleanupPanel.Visibility = Visibility.Collapsed;
        PortRadarPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) _ = RefreshPortRadarAsync();
    }

    private void BtnRefreshPorts_Click(object sender, RoutedEventArgs e) => _ = RefreshPortRadarAsync();

    private void TxtPortFilter_TextChanged(object sender, TextChangedEventArgs e) => ApplyPortFilter();

    private async Task RefreshPortRadarAsync()
    {
        TxtPortRadarHeader.Text = "🔌 PORT & LOCALHOST RADAR — SCANNING...";
        var ports = await Task.Run(PortRadarService.ScanListeningPorts);
        _allPorts = ports;
        ApplyPortFilter();
    }

    private void ApplyPortFilter()
    {
        var q = TxtPortFilter.Text?.Trim() ?? "";
        var filtered = string.IsNullOrEmpty(q)
            ? _allPorts
            : _allPorts.Where(p =>
                p.Port.ToString().Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Category.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        PortListBox.ItemsSource = filtered;
        TxtPortRadarHeader.Text = $"🔌 PORT & LOCALHOST RADAR ({filtered.Count} / {_allPorts.Count} LISTENING TCP)";
    }

    private void BtnOpenPortUrl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ListeningPortInfo info }) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(info.LocalhostUrl) { UseShellExecute = true });
            TxtChatter.Text = $"🌐 Opened {info.LocalhostUrl} ({info.ProcessName})";
        }
        catch { }
    }

    private void BtnKillPortProc_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ListeningPortInfo info } || !info.CanKill) return;
        var ans = MessageBox.Show(
            $"Terminate '{info.ProcessName}' (PID {info.ProcessId}) listening on port :{info.Port}?",
            "Møthership Ω — Port Radar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (ans != MessageBoxResult.Yes) return;

        var (ok, msg) = PortRadarService.KillProcessByPid(info.ProcessId);
        TxtChatter.Text = ok ? $"✓ {msg}" : $"! {msg}";
        _ = RefreshPortRadarAsync();
    }

    private void BtnQuickFlushDns_Click(object sender, RoutedEventArgs e)
    {
        _ = ExecuteNetworkCleanupAsync(new NetworkCleanupOptions
        {
            FlushDns = true,
            ReleaseRenewIp = false,
            ResetWinsock = false,
            ResetIpStack = false,
            ClearArp = false,
        });
    }

    private void BtnRunNetCleanup_Click(object sender, RoutedEventArgs e)
    {
        _ = ExecuteNetworkCleanupAsync(new NetworkCleanupOptions
        {
            FlushDns = ChkCleanDns.IsChecked == true,
            ReleaseRenewIp = ChkCleanIp.IsChecked == true,
            ResetWinsock = ChkCleanWinsock.IsChecked == true,
            ResetIpStack = ChkCleanIpStack.IsChecked == true,
            ClearArp = ChkCleanArp.IsChecked == true,
        });
    }

    private async Task ExecuteNetworkCleanupAsync(NetworkCleanupOptions options)
    {
        if (_cleanupBusy) return;
        _cleanupBusy = true;
        BtnRunNetCleanup.IsEnabled = false;
        BtnQuickFlushDns.IsEnabled = false;
        TxtNetCleanupLog.Text = $"[{DateTime.Now:HH:mm:ss}] Starting Network Cache Cleanup...";

        try
        {
            var lines = new List<string> { $"[{DateTime.Now:HH:mm:ss}] Starting Network Cache Cleanup..." };
            var progress = new Progress<string>(msg =>
            {
                lines.Add(msg);
                TxtNetCleanupLog.Text = string.Join(Environment.NewLine, lines);
            });

            var res = await NetworkCleanupService.RunAsync(options, progress);
            RefreshAdapterInfo();
            TxtChatter.Text = res.Success
                ? (res.RestartRecommended ? "✓ Network cleanup complete (system restart recommended)." : "✓ Network cache cleanup complete!")
                : $"! Network cleanup: {res.OutputLog}";
        }
        finally
        {
            _cleanupBusy = false;
            BtnRunNetCleanup.IsEnabled = true;
            BtnQuickFlushDns.IsEnabled = true;
        }
    }

    private void BtnReset_Click(object sender, RoutedEventArgs e)
    {
        _service.ResetSession();
        UpdateMetricsUi();
        RenderCharts();
    }

    private void BtnEditLore_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(_service.DataFilePath))
            OpenLoreFileRequested?.Invoke(this, _service.DataFilePath);
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var dlg = new SaveFileDialog
        {
            Title = "Export Stellar Visor Telemetry Holocron",
            FileName = $"stellar_visor_{stamp}.json",
            Filter = "JSON Holocron (*.json)|*.json|CSV Telemetry (*.csv)|*.csv",
        };
        if (dlg.ShowDialog() == true)
        {
            _service.ExportTelemetryReport(dlg.FileName);
            TxtChatter.Text = $"✓ Exported telemetry Holocron -> {System.IO.Path.GetFileName(dlg.FileName)}";
        }
    }

    private void UserControl_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Keyboard.FocusedElement is not TextBox)
        {
            BtnPause_Click(sender, e);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.R)
        {
            BtnReset_Click(sender, e);
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.E)
        {
            BtnExport_Click(sender, e);
            e.Handled = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopTimers();
    }
}
