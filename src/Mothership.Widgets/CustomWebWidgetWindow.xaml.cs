using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Mothership.Core;
using Mothership.Telemetry;
using Mothership.Win32;

namespace Mothership.Widgets;

public partial class CustomWebWidgetWindow : Window
{
    private readonly SystemTelemetryService _telemetry;
    private readonly Action<CustomWidgetConfig> _onConfigUpdated;
    private readonly DispatcherTimer _telemetryTimer;

    private CustomWidgetConfig _config;
    private bool _webReady;
    private bool _isDragging;
    private int _dragOffsetX, _dragOffsetY;
    private int _tickInFlight;

    public string WidgetId => _config.Id;

    public CustomWebWidgetWindow(
        CustomWidgetConfig config,
        SystemTelemetryService telemetry,
        Action<CustomWidgetConfig> onConfigUpdated)
    {
        InitializeComponent();
        _config = config;
        _telemetry = telemetry;
        _onConfigUpdated = onConfigUpdated;

        _telemetryTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(config.RefreshMs, 1000, 60000)),
        };
        _telemetryTimer.Tick += (_, _) => _ = PushTelemetryAsync();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);

        ApplyConfig(_config, reloadHtml: false);
        await InitWebViewAsync();
        _telemetryTimer.Start();
    }

    private async Task InitWebViewAsync()
    {
        try
        {
            var userData = Path.Combine(MothershipPaths.AppDataDir, "WebView2Data");
            Directory.CreateDirectory(userData);
            var env = await CoreWebView2Environment.CreateAsync(null, userData);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled = true;
            WebView.CoreWebView2.NavigationCompleted += async (_, _) =>
            {
                _webReady = true;
                await InjectThemeTokensAsync();
                await PushTelemetryAsync();
            };

            NavigateToEntry();
        }
        catch { }
    }

    public void ApplyConfig(CustomWidgetConfig config, bool reloadHtml = false)
    {
        _config = config;
        TxtTitle.Text = config.Name.ToUpperInvariant();
        Width = Math.Clamp(config.Width, 140, 1200) + 12;
        Height = Math.Clamp(config.Height, 90, 900) + 12;
        Opacity = Math.Clamp(config.Opacity, 0.25, 1.0);
        _telemetryTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(config.RefreshMs, 1000, 60000));

        bool unlocked = !config.ClickThrough;
        DragHandle.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        FrameBorder.Background = config.ShowFrame
            ? (Brush)Application.Current.Resources["BrushPanel"]
            : Brushes.Transparent;
        FrameBorder.BorderThickness = config.ShowFrame ? new Thickness(1) : new Thickness(unlocked ? 1 : 0);
        FrameBorder.BorderBrush = (Brush)Application.Current.Resources[unlocked ? "BrushWarmAlert" : "BrushBorderSubtle"];

        UpdateLayout();
        ApplyWin32Placement();

        if (reloadHtml && WebView.CoreWebView2 is not null)
            NavigateToEntry();
        else if (_webReady)
            _ = InjectThemeTokensAsync();
    }

    public void RefreshThemeTokens()
    {
        if (_webReady)
            _ = InjectThemeTokensAsync();
    }

    public void ReloadEntry()
    {
        if (WebView.CoreWebView2 is not null)
            NavigateToEntry();
    }

    private void NavigateToEntry()
    {
        try
        {
            if (File.Exists(_config.EntryFullPath))
                WebView.CoreWebView2?.Navigate(new Uri(_config.EntryFullPath, UriKind.Absolute).AbsoluteUri);
            else
                WebView.CoreWebView2?.NavigateToString($"<html><body style='color:#E2F1EF;font-family:monospace;padding:12px;background:transparent;'>Missing entry:<br>{_config.Entry}</body></html>");
        }
        catch { }
    }

    private async Task InjectThemeTokensAsync()
    {
        if (!_webReady || WebView.CoreWebView2 is null) return;
        try
        {
            string Hex(string key, string fallback)
            {
                if (Application.Current?.Resources[key] is SolidColorBrush sb)
                    return $"#{sb.Color.R:X2}{sb.Color.G:X2}{sb.Color.B:X2}";
                return fallback;
            }

            var css = $":root{{" +
                      $"--mship-accent:{Hex("BrushAccentPrimary", "#5ED6C6")};" +
                      $"--mship-secondary:{Hex("BrushAccentSecondary", "#A79BFF")};" +
                      $"--mship-warm:{Hex("BrushWarmAlert", "#F2B866")};" +
                      $"--mship-success:{Hex("BrushSuccess", "#7FE09E")};" +
                      $"--mship-danger:{Hex("BrushDestructive", "#F07F85")};" +
                      $"--mship-text:{Hex("BrushTextPrimary", "#E2F1EF")};" +
                      $"--mship-muted:{Hex("BrushTextMuted", "#678280")};" +
                      $"--mship-panel:{Hex("BrushPanel", "#151F26")};" +
                      $"--mship-border:{Hex("BrushBorderSubtle", "#2E4A52")};" +
                      $"}}";

            var js = $"(()=>{{let s=document.getElementById('mship-theme-vars');if(!s){{s=document.createElement('style');s.id='mship-theme-vars';document.head.appendChild(s);}}s.textContent={JsonSerializer.Serialize(css)};}})();";
            await WebView.CoreWebView2.ExecuteScriptAsync(js);
        }
        catch { }
    }

    private async Task PushTelemetryAsync()
    {
        if (!_webReady || !IsVisible || WebView.CoreWebView2 is null) return;
        if (Interlocked.CompareExchange(ref _tickInFlight, 1, 0) != 0) return;

        try
        {
            var snap = await Task.Run(() => _telemetry.CaptureSystemMetrics());
            var payload = JsonSerializer.Serialize(new
            {
                cpu = Math.Round(snap.CpuPercent, 1),
                ramPercent = Math.Round(snap.RamPercent, 1),
                ramUsedGb = Math.Round(snap.RamUsedGb, 1),
                ramTotalGb = Math.Round(snap.RamTotalGb, 0),
                diskFreeGb = Math.Round(snap.DiskFreeGb, 0),
                diskPercent = Math.Round(snap.DiskPercent, 1),
                uptime = snap.UptimeDisplay,
                time = snap.TimestampLocal.ToString("h:mm tt"),
                time24 = snap.TimestampLocal.ToString("HH:mm:ss"),
                date = snap.TimestampLocal.ToString("ddd, MMM dd"),
            });

            await Dispatcher.InvokeAsync(async () =>
            {
                if (_webReady && WebView.CoreWebView2 is not null)
                {
                    try
                    {
                        await WebView.CoreWebView2.ExecuteScriptAsync(
                            $"window.mshipTelemetry={payload};window.dispatchEvent(new CustomEvent('mship-telemetry',{{detail:{payload}}}));");
                    }
                    catch { }
                }
            }, DispatcherPriority.Background);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _tickInFlight, 0);
        }
    }

    private void ApplyWin32Placement()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        var monitors = MonitorService.GetMonitors();
        if (monitors.Count == 0) return;

        var mon = monitors[Math.Clamp(_config.Monitor, 0, monitors.Count - 1)];
        int w = (int)Math.Max(140, Width);
        int h = (int)Math.Max(90, Height);
        int x = mon.WorkX + Math.Clamp(_config.X, 0, Math.Max(0, mon.WorkWidth - w));
        int y = mon.WorkY + Math.Clamp(_config.Y, 0, Math.Max(0, mon.WorkHeight - h));

        var layer = _config.PinToDesktop ? WidgetZLayer.DesktopPinned : WidgetZLayer.AlwaysOnTop;
        DesktopWidgetWin32.ApplyWidgetStyle(hwnd, _config.ClickThrough, layer, x, y, w, h);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == DesktopWidgetWin32.WmWindowPosChanging && _config.PinToDesktop && !_isDragging)
        {
            var wp = Marshal.PtrToStructure<WindowPos>(lParam);
            wp.hwndInsertAfter = new IntPtr(1);
            Marshal.StructureToPtr(wp, lParam, false);
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPos { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_config.ClickThrough) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        var (cx, cy) = DesktopWidgetWin32.GetCursorPosition();
        var (wx, wy, _, _) = DesktopWidgetWin32.GetRect(hwnd);
        _dragOffsetX = cx - wx;
        _dragOffsetY = cy - wy;
        _isDragging = true;
        DragHandle.CaptureMouse();
    }

    private void DragHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || _config.ClickThrough) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        var (cx, cy) = DesktopWidgetWin32.GetCursorPosition();
        var layer = _config.PinToDesktop ? WidgetZLayer.DesktopPinned : WidgetZLayer.AlwaysOnTop;
        DesktopWidgetWin32.MoveFast(hwnd, cx - _dragOffsetX, cy - _dragOffsetY, layer);
    }

    private void DragHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        DragHandle.ReleaseMouseCapture();
        SaveDraggedPosition();
    }

    private void SaveDraggedPosition()
    {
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
            _config.X = Math.Max(0, nx - mon.WorkX);
            _config.Y = Math.Max(0, ny - mon.WorkY);
            _onConfigUpdated(_config);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _telemetryTimer.Stop();
        try { WebView.Dispose(); } catch { }
        base.OnClosed(e);
    }
}
