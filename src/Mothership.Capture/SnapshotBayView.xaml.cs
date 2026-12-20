using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Mothership.Core;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using Path = System.IO.Path;

namespace Mothership.Capture;

public partial class SnapshotBayView : UserControl
{
    private BitmapSource? _capturedImage;
    private string _activeTool = "arrow";
    private bool _drawing;
    private Point _drawStart;
    private UIElement? _activeShape;
    private readonly List<SwatchColorInfo> _currentPalette = [];
    private readonly List<SwatchColorInfo> _pickedHistory = [];

    public event EventHandler<string>? OpenInInspectorRequested;
    public event EventHandler<ThemeDefinition>? GeneratedThemeRequested;
    public Action? HideHostWindowForCapture { get; set; }
    public Action? RestoreHostWindowAfterCapture { get; set; }

    public SnapshotBayView()
    {
        InitializeComponent();
    }

    public void SelectMode(string mode)
    {
        bool isColor = mode.Equals("color", StringComparison.OrdinalIgnoreCase);
        PanelSnapshot.Visibility = isColor ? Visibility.Collapsed : Visibility.Visible;
        PanelColorLab.Visibility = isColor ? Visibility.Visible : Visibility.Collapsed;
        BtnTabSnap.Style = (Style)Resources[isColor ? "CapBtn" : "CapAccentBtn"];
        BtnTabColor.Style = (Style)Resources[isColor ? "CapAccentBtn" : "CapBtn"];

        if (isColor && _currentPalette.Count == 0)
            ExtractFromWallpaperSilently();
    }

    public void TriggerDesktopEyedropper()
    {
        SelectMode("color");
        RunDesktopEyedropperAsync();
    }

    public void TriggerRegionSnip()
    {
        SelectMode("snap");
        _ = RunRegionSnipAsync(delayMs: 220);
    }

    private void BtnTabSnap_Click(object sender, RoutedEventArgs e) => SelectMode("snap");
    private void BtnTabColor_Click(object sender, RoutedEventArgs e) => SelectMode("color");

    // =========================================================================
    // SNAPSHOT CAPTURE & ANNOTATE
    // =========================================================================
    private void BtnSnipRegion_Click(object sender, RoutedEventArgs e) => _ = RunRegionSnipAsync(delayMs: 220);
    private void BtnSnipDelay_Click(object sender, RoutedEventArgs e) => _ = RunRegionSnipAsync(delayMs: 3000);

    private async void BtnSnipFull_Click(object sender, RoutedEventArgs e)
    {
        HideHostWindowForCapture?.Invoke();
        await Task.Delay(250);
        try
        {
            using var bmp = ScreenCaptureHelper.CapturePrimaryScreenBitmap();
            LoadCapturedBitmap(ScreenCaptureHelper.ToFrozenBitmapSource(bmp), "Full screen captured");
        }
        finally
        {
            RestoreHostWindowAfterCapture?.Invoke();
        }
    }

    private async Task RunRegionSnipAsync(int delayMs)
    {
        TxtStatus.Text = delayMs >= 1000 ? $"Capturing in {delayMs / 1000}s..." : "Preparing region snip...";
        HideHostWindowForCapture?.Invoke();
        await Task.Delay(delayMs);

        BitmapSource? result = null;
        try
        {
            var bounds = ScreenCaptureHelper.GetVirtualScreenBounds();
            using var bmp = ScreenCaptureHelper.CaptureVirtualDesktopBitmap();
            var frozen = ScreenCaptureHelper.ToFrozenBitmapSource(bmp);

            var snip = new RegionSnipWindow(frozen, bounds);
            if (snip.ShowDialog() == true && snip.CapturedRegion is not null)
                result = snip.CapturedRegion;
        }
        finally
        {
            RestoreHostWindowAfterCapture?.Invoke();
        }

        if (result is not null)
            LoadCapturedBitmap(result, $"Captured {result.PixelWidth} × {result.PixelHeight} px");
        else
            TxtStatus.Text = "Region snip cancelled";
    }

    private void LoadCapturedBitmap(BitmapSource bmp, string statusMsg)
    {
        _capturedImage = bmp;
        ImgCapture.Source = bmp;
        ImgCapture.Width = bmp.PixelWidth;
        ImgCapture.Height = bmp.PixelHeight;
        AnnotCanvas.Width = bmp.PixelWidth;
        AnnotCanvas.Height = bmp.PixelHeight;
        AnnotCanvas.Children.Clear();

        SnapEmptyHint.Visibility = Visibility.Collapsed;
        SnapScroller.Visibility = Visibility.Visible;
        BtnCopyPng.IsEnabled = true;
        BtnSavePng.IsEnabled = true;
        BtnSendInspector.IsEnabled = true;
        TxtStatus.Text = statusMsg;

        // Also seed Color Lab palette from the capture automatically!
        UpdatePaletteFromBitmap(bmp, "Captured Image");
    }

    private void BtnAnnotTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tool }) return;
        _activeTool = tool;
        var accent = (Style)Resources["CapAccentBtn"];
        var normal = (Style)Resources["CapBtn"];
        BtnToolArrow.Style = tool == "arrow" ? accent : normal;
        BtnToolBox.Style = tool == "box" ? accent : normal;
        BtnToolHighlight.Style = tool == "highlight" ? accent : normal;
        BtnToolBlur.Style = tool == "redact" ? accent : normal;
    }

    private void AnnotCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_capturedImage is null) return;
        _drawing = true;
        _drawStart = e.GetPosition(AnnotCanvas);

        _activeShape = _activeTool switch
        {
            "arrow" => new Line
            {
                X1 = _drawStart.X,
                Y1 = _drawStart.Y,
                X2 = _drawStart.X,
                Y2 = _drawStart.Y,
                Stroke = new SolidColorBrush(Color.FromRgb(240, 127, 133)),
                StrokeThickness = 3.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Triangle,
            },
            "highlight" => new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(95, 242, 184, 102)),
                RadiusX = 3,
                RadiusY = 3,
            },
            "redact" => new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromRgb(14, 20, 24)),
                Stroke = new SolidColorBrush(Color.FromRgb(46, 74, 82)),
                StrokeThickness = 1,
            },
            _ => new Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(94, 214, 198)),
                StrokeThickness = 3,
                Fill = Brushes.Transparent,
                RadiusX = 4,
                RadiusY = 4,
            },
        };

        if (_activeShape is Rectangle r)
        {
            Canvas.SetLeft(r, _drawStart.X);
            Canvas.SetTop(r, _drawStart.Y);
            r.Width = 0;
            r.Height = 0;
        }

        AnnotCanvas.Children.Add(_activeShape);
        SnapCompositeHost.CaptureMouse();
    }

    private void AnnotCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_drawing || _activeShape is null) return;
        var cur = e.GetPosition(AnnotCanvas);
        if (_activeShape is Line line)
        {
            line.X2 = cur.X;
            line.Y2 = cur.Y;
        }
        else if (_activeShape is Rectangle rect)
        {
            double x = Math.Min(_drawStart.X, cur.X);
            double y = Math.Min(_drawStart.Y, cur.Y);
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            rect.Width = Math.Abs(cur.X - _drawStart.X);
            rect.Height = Math.Abs(cur.Y - _drawStart.Y);
        }
    }

    private void AnnotCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_drawing) return;
        _drawing = false;
        SnapCompositeHost.ReleaseMouseCapture();

        // Add arrowhead polygon on arrow lines
        if (_activeShape is Line l)
        {
            double dx = l.X2 - l.X1, dy = l.Y2 - l.Y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len >= 8)
            {
                double ux = dx / len, uy = dy / len;
                double px = -uy, py = ux;
                double head = 13;
                var tip = new Point(l.X2, l.Y2);
                var left = new Point(l.X2 - ux * head + px * 6, l.Y2 - uy * head + py * 6);
                var right = new Point(l.X2 - ux * head - px * 6, l.Y2 - uy * head - py * 6);
                AnnotCanvas.Children.Add(new Polygon
                {
                    Points = [tip, left, right],
                    Fill = l.Stroke,
                });
            }
        }
        _activeShape = null;
    }

    private void BtnUndoAnnot_Click(object sender, RoutedEventArgs e)
    {
        if (AnnotCanvas.Children.Count == 0) return;
        var last = AnnotCanvas.Children[^1];
        AnnotCanvas.Children.RemoveAt(AnnotCanvas.Children.Count - 1);
        // Remove paired line if last was an arrowhead polygon
        if (last is Polygon && AnnotCanvas.Children.Count > 0 && AnnotCanvas.Children[^1] is Line)
            AnnotCanvas.Children.RemoveAt(AnnotCanvas.Children.Count - 1);
    }

    private void BtnClearAnnot_Click(object sender, RoutedEventArgs e) => AnnotCanvas.Children.Clear();

    private BitmapSource? RenderAnnotatedBitmap()
    {
        if (_capturedImage is null) return null;
        if (AnnotCanvas.Children.Count == 0) return _capturedImage;

        int w = _capturedImage.PixelWidth;
        int h = _capturedImage.PixelHeight;
        SnapCompositeHost.Measure(new Size(w, h));
        SnapCompositeHost.Arrange(new Rect(0, 0, w, h));

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(SnapCompositeHost);
        rtb.Freeze();
        return rtb;
    }

    private void BtnCopyPng_Click(object sender, RoutedEventArgs e)
    {
        var bmp = RenderAnnotatedBitmap();
        if (bmp is null) return;
        try
        {
            Clipboard.SetImage(bmp);
            TxtStatus.Text = $"✓ Copied {bmp.PixelWidth}×{bmp.PixelHeight} PNG to clipboard";
        }
        catch (Exception ex)
        {
            TxtStatus.Text = $"Clipboard error: {ex.Message}";
        }
    }

    private void BtnSavePng_Click(object sender, RoutedEventArgs e)
    {
        var bmp = RenderAnnotatedBitmap();
        if (bmp is null) return;
        var dlg = new SaveFileDialog
        {
            Title = "Save Snapshot PNG",
            Filter = "PNG Image|*.png",
            FileName = $"Mothership_Snap_{DateTime.Now:yyyyMMdd_HHmmss}.png",
        };
        if (dlg.ShowDialog() != true) return;

        ScreenCaptureHelper.SaveAsPng(bmp, dlg.FileName);
        TxtStatus.Text = $"✓ Saved -> {Path.GetFileName(dlg.FileName)}";
    }

    private void BtnSendInspector_Click(object sender, RoutedEventArgs e)
    {
        var bmp = RenderAnnotatedBitmap();
        if (bmp is null) return;
        var dir = Path.Combine(MothershipPaths.AppDataDir, "captures");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"snap_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        ScreenCaptureHelper.SaveAsPng(bmp, path);
        OpenInInspectorRequested?.Invoke(this, path);
    }

    // =========================================================================
    // PALETTE & COLOR LAB
    // =========================================================================
    private void BtnPickDesktopPixel_Click(object sender, RoutedEventArgs e) => RunDesktopEyedropperAsync();

    private async void RunDesktopEyedropperAsync()
    {
        HideHostWindowForCapture?.Invoke();
        await Task.Delay(220);

        SwatchColorInfo? picked = null;
        try
        {
            var bounds = ScreenCaptureHelper.GetVirtualScreenBounds();
            using var bmp = ScreenCaptureHelper.CaptureVirtualDesktopBitmap();
            var frozen = ScreenCaptureHelper.ToFrozenBitmapSource(bmp);
            var picker = new DesktopEyedropperWindow(frozen, bounds);
            if (picker.ShowDialog() == true && picker.PickedColor is not null)
                picked = picker.PickedColor;
        }
        finally
        {
            RestoreHostWindowAfterCapture?.Invoke();
        }

        if (picked is not null)
        {
            _pickedHistory.Insert(0, picked);
            if (_pickedHistory.Count > 12) _pickedHistory.RemoveAt(_pickedHistory.Count - 1);
            RenderPickedHistory();
            TxtStatus.Text = $"✓ Picked & copied {picked.Hex} ({picked.RgbText})";
            TxtColorLabHint.Text = $"Sampled {picked.Hex}  •  {picked.RgbText}  •  {picked.HslText}  •  {picked.ContrastSummary}";
        }
    }

    private void BtnExtractWallpaper_Click(object sender, RoutedEventArgs e) => ExtractFromWallpaperSilently(showMissingMsg: true);

    private void ExtractFromWallpaperSilently(bool showMissingMsg = false)
    {
        var wp = ScreenCaptureHelper.GetActiveWallpaperPath();
        if (string.IsNullOrWhiteSpace(wp))
        {
            if (showMissingMsg)
                TxtStatus.Text = "Could not detect active Windows wallpaper path";
            return;
        }
        var bmp = ScreenCaptureHelper.LoadImageFile(wp);
        if (bmp is not null)
        {
            TxtThemeName.Text = "Wallpaper Harmony";
            UpdatePaletteFromBitmap(bmp, Path.GetFileName(wp));
        }
    }

    private void BtnLoadPaletteImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Extract Palette from Image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All Files|*.*",
        };
        if (dlg.ShowDialog() != true) return;
        var bmp = ScreenCaptureHelper.LoadImageFile(dlg.FileName);
        if (bmp is not null)
        {
            TxtThemeName.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
            UpdatePaletteFromBitmap(bmp, Path.GetFileName(dlg.FileName));
        }
    }

    private void UpdatePaletteFromBitmap(BitmapSource bmp, string label)
    {
        var palette = PaletteAnalyzer.ExtractPalette(bmp, count: 6);
        _currentPalette.Clear();
        _currentPalette.AddRange(palette);
        BtnGenTheme.IsEnabled = _currentPalette.Count > 0;
        RenderPaletteCards();
        TxtStatus.Text = $"✓ Extracted {_currentPalette.Count} colors from {label}";
    }

    private void RenderPaletteCards()
    {
        PaletteWrap.Children.Clear();
        foreach (var sw in _currentPalette)
            PaletteWrap.Children.Add(BuildSwatchCard(sw));
    }

    private void RenderPickedHistory()
    {
        TxtPickedHeader.Visibility = _pickedHistory.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PickedWrap.Children.Clear();
        foreach (var sw in _pickedHistory)
            PickedWrap.Children.Add(BuildSwatchCard(sw));
    }

    private Border BuildSwatchCard(SwatchColorInfo sw)
    {
        var card = new Border
        {
            Width = 178,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(9),
            CornerRadius = new CornerRadius(8),
            Background = (Brush)Application.Current.Resources["BrushViewport"],
            BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            ToolTip = $"Click to copy {sw.Hex}  •  Right-click to copy {sw.RgbText}",
        };

        var stack = new StackPanel();
        stack.Children.Add(new Border
        {
            Height = 42,
            CornerRadius = new CornerRadius(6),
            Background = sw.SwatchBrush,
            BorderBrush = (Brush)Application.Current.Resources["BrushBorderSubtle"],
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 6),
        });
        stack.Children.Add(new TextBlock
        {
            Text = $"{sw.Hex}  [{sw.WcagDarkBadge}]",
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["BrushTextPrimary"],
        });
        stack.Children.Add(new TextBlock
        {
            Text = $"{sw.Role}  •  {sw.RgbText}",
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 9.5,
            Foreground = (Brush)Application.Current.Resources["BrushTextSecondary"],
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        stack.Children.Add(new TextBlock
        {
            Text = sw.ContrastSummary,
            FontFamily = (FontFamily)Application.Current.Resources["FontMono"],
            FontSize = 9,
            Foreground = (Brush)Application.Current.Resources["BrushTextMuted"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0),
        });

        card.Child = stack;
        card.MouseLeftButtonUp += (_, _) =>
        {
            try { Clipboard.SetText(sw.Hex); } catch { }
            TxtStatus.Text = $"✓ Copied {sw.Hex} to clipboard";
        };
        card.MouseRightButtonUp += (_, _) =>
        {
            try { Clipboard.SetText(sw.RgbText); } catch { }
            TxtStatus.Text = $"✓ Copied {sw.RgbText} to clipboard";
        };
        return card;
    }

    private void BtnGenTheme_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPalette.Count == 0) return;
        var theme = PaletteAnalyzer.BuildClearGlassThemeFromPalette(TxtThemeName.Text, _currentPalette);
        var path = PaletteAnalyzer.SaveThemeToDisk(theme);
        GeneratedThemeRequested?.Invoke(this, theme);
        TxtStatus.Text = $"✨ Forged & applied '{theme.Name}' -> {Path.GetFileName(path)}";
    }

    private void Root_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Root_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
        var bmp = ScreenCaptureHelper.LoadImageFile(files[0]);
        if (bmp is null) return;

        if (PanelColorLab.Visibility == Visibility.Visible)
        {
            TxtThemeName.Text = Path.GetFileNameWithoutExtension(files[0]);
            UpdatePaletteFromBitmap(bmp, Path.GetFileName(files[0]));
        }
        else
        {
            LoadCapturedBitmap(bmp, $"Loaded {Path.GetFileName(files[0])} ({bmp.PixelWidth}×{bmp.PixelHeight})");
        }
        e.Handled = true;
    }
}
