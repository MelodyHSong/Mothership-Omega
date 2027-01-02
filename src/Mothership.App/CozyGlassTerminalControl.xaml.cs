using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Mothership.Core;
using Mothership.PowerShell;

namespace Mothership.App;

/// <summary>
/// True transparent GPU-composited terminal control (DirectComposition WebView2 + offline xterm.js + native Win32 ConPTY).
/// Renders unblurred 85% Clear Glass transparency, real per-character CRT phosphor bloom, strictly contained scanlines,
/// and a faint PNG watermark behind the text with zero airspace or clipping issues.
/// </summary>
public partial class CozyGlassTerminalControl : UserControl, IDisposable
{
    private static Task<CoreWebView2Environment>? _sharedEnvTask;
    private static readonly object EnvLock = new();

    private readonly string _commandLine;
    private readonly string _workingDirectory;
    private ThemeDefinition _theme;
    private AppearanceSettings _appearance;

    private ConPtySession? _pty;
    private bool _webReady;
    private bool _termReady;
    private bool _disposed;

    public event EventHandler<string>? LinkActivated;

    public CozyGlassTerminalControl(
        TerminalProfileKind kind,
        string? workingDirectory,
        ThemeDefinition theme,
        AppearanceSettings appearance,
        string? initialCommand = null)
    {
        InitializeComponent();

        _workingDirectory = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            ? workingDirectory
            : MothershipPaths.Root;
        _commandLine = PowerShellRouter.BuildTerminalCommandLine(kind, _workingDirectory, initialCommand);
        _theme = theme;
        _appearance = appearance;

        WebTerm.DefaultBackgroundColor = System.Drawing.Color.Transparent;
        ApplyWatermark();

        Loaded += CozyGlassTerminalControl_Loaded;
    }

    private static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        lock (EnvLock)
        {
            if (_sharedEnvTask is null)
            {
                var userData = Path.Combine(MothershipPaths.AppDataDir, "WebView2Data");
                Directory.CreateDirectory(userData);
                _sharedEnvTask = CoreWebView2Environment.CreateAsync(null, userData);
            }
            return _sharedEnvTask;
        }
    }

    private async void CozyGlassTerminalControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (_disposed || _webReady) return;
        _webReady = true;

        try
        {
            var env = await GetSharedEnvironmentAsync();
            if (_disposed) return;

            await WebTerm.EnsureCoreWebView2Async(env);
            if (_disposed || WebTerm.CoreWebView2 is null) return;

            WebTerm.DefaultBackgroundColor = System.Drawing.Color.Transparent;

            var settings = WebTerm.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
            settings.AreBrowserAcceleratorKeysEnabled = false;

            var assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "terminal");
            WebTerm.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "mothership.term",
                assetsDir,
                CoreWebView2HostResourceAccessKind.Allow);

            WebTerm.CoreWebView2.WebMessageReceived += CoreWebView2_WebMessageReceived;
            WebTerm.CoreWebView2.Navigate("https://mothership.term/terminal.html");
        }
        catch (Exception ex)
        {
            // Surface initialization diagnostic gracefully without crashing Deck
            System.Diagnostics.Debug.WriteLine($"CozyGlassTerminalControl init error: {ex}");
        }
    }

    private void CoreWebView2_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_disposed) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeProp)) return;
            var type = typeProp.GetString();

            switch (type)
            {
                case "ready":
                {
                    short cols = root.TryGetProperty("cols", out var c) ? (short)Math.Clamp(c.GetInt32(), 40, 400) : (short)120;
                    short rows = root.TryGetProperty("rows", out var r) ? (short)Math.Clamp(r.GetInt32(), 8, 120) : (short)28;
                    _termReady = true;
                    PushThemeToWeb();
                    StartConPty(cols, rows);
                    break;
                }
                case "input":
                {
                    if (root.TryGetProperty("data", out var dataProp) && dataProp.GetString() is { Length: > 0 } data)
                        _pty?.Write(data);
                    break;
                }
                case "resize":
                {
                    if (root.TryGetProperty("cols", out var c) && root.TryGetProperty("rows", out var r))
                    {
                        short cols = (short)Math.Clamp(c.GetInt32(), 20, 400);
                        short rows = (short)Math.Clamp(r.GetInt32(), 5, 160);
                        _pty?.Resize(cols, rows);
                    }
                    break;
                }
                case "link":
                {
                    if (root.TryGetProperty("uri", out var uriProp) && uriProp.GetString() is { Length: > 0 } uri)
                    {
                        if (uri.StartsWith("mship://showimg/", StringComparison.OrdinalIgnoreCase))
                        {
                            var imgPath = Uri.UnescapeDataString(uri[16..]);
                            RenderInlineImage(imgPath);
                        }
                        else
                        {
                            LinkActivated?.Invoke(this, uri);
                        }
                    }
                    break;
                }
                case "showimg":
                {
                    if (root.TryGetProperty("path", out var pathProp) && pathProp.GetString() is { Length: > 0 } imgPath)
                        RenderInlineImage(imgPath);
                    break;
                }
                case "copyimg":
                {
                    if (root.TryGetProperty("path", out var pathProp) && pathProp.GetString() is { Length: > 0 } imgPath && File.Exists(imgPath))
                    {
                        try
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.UriSource = new Uri(imgPath, UriKind.Absolute);
                            bmp.EndInit();
                            bmp.Freeze();
                            Clipboard.SetImage(bmp);
                        }
                        catch { }
                    }
                    break;
                }
                case "openimg":
                {
                    if (root.TryGetProperty("path", out var pathProp) && pathProp.GetString() is { Length: > 0 } imgPath && File.Exists(imgPath))
                    {
                        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(imgPath) { UseShellExecute = true }); } catch { }
                    }
                    break;
                }
            }
        }
        catch { }
    }

    private void RenderInlineImage(string rawPath)
    {
        if (_disposed || WebTerm.CoreWebView2 is null || string.IsNullOrWhiteSpace(rawPath)) return;
        try
        {
            var full = Path.GetFullPath(rawPath.Trim().Trim('"'));
            if (!File.Exists(full)) return;

            var fi = new FileInfo(full);
            if (fi.Length == 0 || fi.Length > 10 * 1024 * 1024) return;

            var ext = fi.Extension.ToLowerInvariant();
            string? mime = ext switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                ".ico" => "image/x-icon",
                _ => null,
            };
            if (mime is null) return;

            var b64 = Convert.ToBase64String(File.ReadAllBytes(full));
            var name = fi.Name;
            bool pixelated = name.StartsWith("qr_", StringComparison.OrdinalIgnoreCase) ||
                             name.StartsWith("barcode", StringComparison.OrdinalIgnoreCase);

            var payload = JsonSerializer.Serialize(new
            {
                type = "renderImage",
                dataUrl = $"data:{mime};base64,{b64}",
                title = name,
                path = full,
                pixelated,
            });
            WebTerm.CoreWebView2.PostWebMessageAsJson(payload);
        }
        catch { }
    }

    private void StartConPty(short cols, short rows)
    {
        if (_disposed || _pty is not null) return;

        var session = new ConPtySession();
        session.OutputReceived += (_, chunk) =>
        {
            if (_disposed) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (_disposed || WebTerm.CoreWebView2 is null) return;
                try
                {
                    var payload = JsonSerializer.Serialize(new { type = "output", data = chunk });
                    WebTerm.CoreWebView2.PostWebMessageAsJson(payload);
                }
                catch { }
            });
        };

        session.Exited += (_, exitCode) =>
        {
            if (_disposed) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (_disposed || WebTerm.CoreWebView2 is null) return;
                try
                {
                    var payload = JsonSerializer.Serialize(new
                    {
                        type = "output",
                        data = $"\r\n\x1b[90m[Process exited with code {exitCode}]\x1b[0m\r\n",
                    });
                    WebTerm.CoreWebView2.PostWebMessageAsJson(payload);
                }
                catch { }
            });
        };

        _pty = session;
        try
        {
            session.Start(_commandLine, _workingDirectory, cols, rows);
        }
        catch (Exception ex)
        {
            if (WebTerm.CoreWebView2 is not null)
            {
                var payload = JsonSerializer.Serialize(new
                {
                    type = "output",
                    data = $"\x1b[31mFailed to launch shell:\x1b[0m {ex.Message}\r\n",
                });
                WebTerm.CoreWebView2.PostWebMessageAsJson(payload);
            }
        }
    }

    public void SendInput(string text)
    {
        _pty?.Write(text);
    }

    public void FocusTerminal()
    {
        if (_disposed || !_termReady || WebTerm.CoreWebView2 is null) return;
        try
        {
            WebTerm.Focus();
            WebTerm.CoreWebView2.PostWebMessageAsJson("{\"type\":\"focus\"}");
            WebTerm.CoreWebView2.PostWebMessageAsJson("{\"type\":\"fit\"}");
        }
        catch { }
    }

    public void ApplyAppearance(ThemeDefinition theme, AppearanceSettings appearance)
    {
        _theme = theme;
        _appearance = appearance;
        ApplyWatermark();
        PushThemeToWeb();
    }

    private void PushThemeToWeb()
    {
        if (_disposed || !_termReady || WebTerm.CoreWebView2 is null) return;
        try
        {
            var t = _theme;
            var fontName = !string.IsNullOrWhiteSpace(_appearance.TerminalFontFamily)
                ? _appearance.TerminalFontFamily
                : (!string.IsNullOrWhiteSpace(t.Typography.MonoFont) ? t.Typography.MonoFont : "Cascadia Code");
            int fontSize = Math.Clamp(_appearance.TerminalFontSize, 8, 22);

            var msg = new
            {
                type = "theme",
                fontFamily = fontName,
                fontSize,
                crtEnabled = _appearance.TerminalRetroCrt,
                scanlines = _appearance.TerminalScanlineOpacity,
                glow = _appearance.TerminalPhosphorGlow,
                theme = new
                {
                    background = "#00000000",
                    foreground = t.Text.Primary,
                    cursor = t.Accents.Primary,
                    cursorAccent = t.Surfaces.Canvas,
                    selectionBackground = "rgba(167, 155, 255, 0.30)",
                    black = t.Surfaces.PanelElevated,
                    red = t.Accents.Destructive,
                    green = t.Accents.Success,
                    yellow = t.Accents.WarmAlert,
                    blue = "#8AC8FF",
                    magenta = t.Accents.Secondary,
                    cyan = t.Accents.Primary,
                    white = t.Text.Primary,
                    brightBlack = t.Text.Muted,
                    brightRed = t.Accents.Destructive,
                    brightGreen = t.Accents.Success,
                    brightYellow = t.Accents.WarmAlert,
                    brightBlue = "#A4D7FF",
                    brightMagenta = t.Accents.Secondary,
                    brightCyan = t.Accents.Primary,
                    brightWhite = "#F7FCFB",
                },
            };
            WebTerm.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(msg));
        }
        catch { }
    }

    private void ApplyWatermark()
    {
        bool show = _appearance.WatermarkEnabled && _appearance.WatermarkOnTerminal;
        var path = _appearance.ResolveWatermarkPath();
        if (!show || !File.Exists(path))
        {
            TermWatermark.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();

            TermWatermark.Source = bmp;
            TermWatermark.Opacity = Math.Clamp(_appearance.WatermarkOpacity, 0.02, 0.35);
            TermWatermark.Width = Math.Clamp(_appearance.WatermarkSize * 0.85, 80, 420);
            TermWatermark.Height = TermWatermark.Width;
            TermWatermark.HorizontalAlignment = _appearance.WatermarkAlignment == "Center"
                ? HorizontalAlignment.Center
                : HorizontalAlignment.Right;
            TermWatermark.VerticalAlignment = _appearance.WatermarkAlignment switch
            {
                "Center" => VerticalAlignment.Center,
                "TopRight" => VerticalAlignment.Top,
                _ => VerticalAlignment.Bottom,
            };
            TermWatermark.Visibility = Visibility.Visible;
        }
        catch
        {
            TermWatermark.Visibility = Visibility.Collapsed;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _pty?.Dispose(); } catch { }
        _pty = null;
        try { WebTerm.Dispose(); } catch { }
    }
}
