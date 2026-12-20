using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Mothership.Win32;

namespace Mothership.Widgets;

public partial class CustomScriptWidgetWindow : Window
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly Action<CustomWidgetConfig> _onConfigUpdated;
    private readonly DispatcherTimer _timer;
    private CustomWidgetConfig _config;
    private int _running;
    private bool _isDragging;
    private int _dragOffsetX, _dragOffsetY;

    public string WidgetId => _config.Id;

    public CustomScriptWidgetWindow(CustomWidgetConfig config, Action<CustomWidgetConfig> onConfigUpdated)
    {
        InitializeComponent();
        _config = config;
        _onConfigUpdated = onConfigUpdated;

        _timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(Math.Clamp(config.RefreshMs, 1500, 300000)),
        };
        _timer.Tick += (_, _) => _ = RefreshScriptAsync();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        ApplyConfig(_config);
        _timer.Start();
    }

    public void ApplyConfig(CustomWidgetConfig config)
    {
        _config = config;
        TxtTitle.Text = $"✦ {config.Name.ToUpperInvariant()}";
        Width = Math.Clamp(config.Width, 180, 620) + 16;
        Opacity = Math.Clamp(config.Opacity, 0.25, 1.0);
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(config.RefreshMs, 1500, 300000));

        bool unlocked = !config.ClickThrough;
        TxtDragBadge.Visibility = unlocked ? Visibility.Visible : Visibility.Collapsed;
        Cursor = unlocked ? Cursors.SizeAll : Cursors.Arrow;
        CardBorder.BorderBrush = (Brush)Application.Current.Resources[unlocked ? "BrushWarmAlert" : "BrushBorderSubtle"];

        UpdateLayout();
        ApplyWin32Placement();
        _ = RefreshScriptAsync();
    }

    public void TriggerRefreshNow() => _ = RefreshScriptAsync();

    private async Task RefreshScriptAsync()
    {
        if (!IsVisible) return;
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0) return;

        try
        {
            var cfg = _config;
            var output = await Task.Run(() => RunScriptProcess(cfg));
            await Dispatcher.InvokeAsync(() => RenderOutput(output), DispatcherPriority.Background);
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private static string RunScriptProcess(CustomWidgetConfig cfg)
    {
        try
        {
            bool isPy = cfg.Runtime.Equals("python", StringComparison.OrdinalIgnoreCase) ||
                        cfg.Entry.EndsWith(".py", StringComparison.OrdinalIgnoreCase);

            string fileName;
            string args;
            if (isPy)
            {
                fileName = "python";
                args = File.Exists(cfg.EntryFullPath) ? $"\"{cfg.EntryFullPath}\"" : $"-c \"{cfg.Entry.Replace("\"", "\\\"")}\"";
            }
            else
            {
                fileName = "powershell.exe";
                args = File.Exists(cfg.EntryFullPath)
                    ? $"-NoProfile -ExecutionPolicy Bypass -File \"{cfg.EntryFullPath}\""
                    : $"-NoProfile -ExecutionPolicy Bypass -Command \"{cfg.Entry.Replace("\"", "\\\"")}\"";
            }

            var psi = new ProcessStartInfo(fileName, args)
            {
                WorkingDirectory = Directory.Exists(cfg.DirectoryPath) ? cfg.DirectoryPath : Environment.CurrentDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "Unable to start script";

            var stdOut = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(6000))
            {
                try { proc.Kill(); } catch { }
                return "Script timeout (>6s)";
            }
            return stdOut.Trim();
        }
        catch (Exception ex)
        {
            return $"Error: {ex.Message}";
        }
    }

    private void RenderOutput(string raw)
    {
        RowsPanel.Children.Clear();
        TxtSubtitle.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(raw))
        {
            RowsPanel.Children.Add(new TextBlock
            {
                Text = "(No output)",
                FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                FontSize = 10.5,
                Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            });
            return;
        }

        // Try structured JSON first: { "subtitle": "...", "rows": [{ "label": "...", "value": "...", "percent": 50 }] }
        if (raw.StartsWith('{'))
        {
            try
            {
                var payload = JsonSerializer.Deserialize<ScriptWidgetPayload>(raw, JsonOpts);
                if (payload is not null)
                {
                    if (!string.IsNullOrWhiteSpace(payload.Title))
                        TxtTitle.Text = $"✦ {payload.Title.ToUpperInvariant()}";
                    if (!string.IsNullOrWhiteSpace(payload.Subtitle))
                    {
                        TxtSubtitle.Text = payload.Subtitle;
                        TxtSubtitle.Visibility = Visibility.Visible;
                    }
                    if (payload.Rows is not null)
                    {
                        foreach (var r in payload.Rows.Take(16))
                            AddStructuredRow(r);
                        return;
                    }
                }
            }
            catch { }
        }

        // Fallback: render clean plain-text or "Key: Value" lines
        foreach (var line in raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Take(16))
        {
            var colon = line.IndexOf(':');
            if (colon > 0 && colon < 24)
                AddStructuredRow(new ScriptWidgetRow { Label = line[..colon].Trim(), Value = line[(colon + 1)..].Trim() });
            else
                RowsPanel.Children.Add(new TextBlock
                {
                    Text = line,
                    FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
                    FontSize = 10.5,
                    Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 1, 0, 1),
                });
        }
    }

    private void AddStructuredRow(ScriptWidgetRow r)
    {
        var box = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        var dp = new DockPanel();
        var lbl = new TextBlock
        {
            Text = r.Label,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 10.5,
            Foreground = (Brush)Application.Current.Resources["BrushTextSecondary"],
        };
        DockPanel.SetDock(lbl, Dock.Left);
        dp.Children.Add(lbl);
        dp.Children.Add(new TextBlock
        {
            Text = r.Value,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        box.Children.Add(dp);

        if (r.Percent.HasValue)
        {
            double pct = Math.Clamp(r.Percent.Value, 0, 100);
            var bar = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = pct,
                Height = 5,
                Margin = new Thickness(0, 3, 0, 0),
                Background = (Brush)Application.Current.Resources["BrushCanvas"],
                Foreground = (Brush)Application.Current.Resources[pct >= 85 ? "BrushDestructive" : (pct >= 65 ? "BrushWarmAlert" : "BrushAccentPrimary")],
                BorderThickness = new Thickness(0),
            };
            box.Children.Add(bar);
        }
        RowsPanel.Children.Add(box);
    }

    private void ApplyWin32Placement()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        var monitors = MonitorService.GetMonitors();
        if (monitors.Count == 0) return;

        var mon = monitors[Math.Clamp(_config.Monitor, 0, monitors.Count - 1)];
        var (_, _, curW, curH) = DesktopWidgetWin32.GetRect(hwnd);
        int w = curW > 40 ? curW : (int)Math.Max(180, Width);
        int h = curH > 40 ? curH : (int)Math.Max(100, ActualHeight > 0 ? ActualHeight : 140);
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
            _config.X = Math.Max(0, nx - mon.WorkX);
            _config.Y = Math.Max(0, ny - mon.WorkY);
            _onConfigUpdated(_config);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
