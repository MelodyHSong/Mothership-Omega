using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mothership.Capture;

public partial class DesktopEyedropperWindow : Window
{
    private readonly BitmapSource _frozenDesktop;
    private readonly byte[] _pixels;
    private readonly int _w;
    private readonly int _h;
    private readonly int _stride;

    public SwatchColorInfo? PickedColor { get; private set; }

    public DesktopEyedropperWindow(BitmapSource frozenDesktop, System.Drawing.Rectangle virtualBounds)
    {
        InitializeComponent();
        var bgra = frozenDesktop.Format == PixelFormats.Bgra32
            ? frozenDesktop
            : new FormatConvertedBitmap(frozenDesktop, PixelFormats.Bgra32, null, 0);
        bgra.Freeze();
        _frozenDesktop = bgra;
        _w = bgra.PixelWidth;
        _h = bgra.PixelHeight;
        _stride = _w * 4;
        _pixels = new byte[_stride * _h];
        bgra.CopyPixels(_pixels, _stride, 0);
        BackdropImage.Source = _frozenDesktop;

        Loaded += (_, _) =>
        {
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            Left = virtualBounds.Left * m.M11;
            Top = virtualBounds.Top * m.M22;
            Width = virtualBounds.Width * m.M11;
            Height = virtualBounds.Height * m.M22;
        };

        var dpi = VisualTreeHelper.GetDpi(this);
        Left = virtualBounds.Left / dpi.DpiScaleX;
        Top = virtualBounds.Top / dpi.DpiScaleY;
        Width = virtualBounds.Width / dpi.DpiScaleX;
        Height = virtualBounds.Height / dpi.DpiScaleY;
    }

    private void RootGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var pt = e.GetPosition(LoupeCanvas);
        int px = Math.Clamp((int)Math.Round(pt.X * _w / ActualWidth), 0, _w - 1);
        int py = Math.Clamp((int)Math.Round(pt.Y * _h / ActualHeight), 0, _h - 1);

        int off = py * _stride + px * 4;
        byte b = _pixels[off], g = _pixels[off + 1], r = _pixels[off + 2];
        PickedColor = PaletteAnalyzer.CreateSwatch(r, g, b, "Sampled Pixel");

        SwatchDot.Background = PickedColor.SwatchBrush;
        TxtHex.Text = PickedColor.Hex;
        TxtRgb.Text = PickedColor.RgbText;

        // Build crisp 9x9 magnified crop around cursor
        int cropX = Math.Clamp(px - 4, 0, Math.Max(0, _w - 9));
        int cropY = Math.Clamp(py - 4, 0, Math.Max(0, _h - 9));
        int cropW = Math.Min(9, _w - cropX);
        int cropH = Math.Min(9, _h - cropY);
        if (cropW > 0 && cropH > 0)
            LoupeImg.Source = new CroppedBitmap(_frozenDesktop, new Int32Rect(cropX, cropY, cropW, cropH));

        double cardX = pt.X + 22;
        double cardY = pt.Y + 22;
        if (cardX + 140 > ActualWidth) cardX = pt.X - 145;
        if (cardY + 175 > ActualHeight) cardY = pt.Y - 175;
        Canvas.SetLeft(LoupeCard, Math.Max(8, cardX));
        Canvas.SetTop(LoupeCard, Math.Max(8, cardY));
        LoupeCard.Visibility = Visibility.Visible;
    }

    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (PickedColor is not null)
        {
            try { System.Windows.Clipboard.SetText(PickedColor.Hex); } catch { }
            DialogResult = true;
        }
        Close();
    }

    private void RootGrid_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        PickedColor = null;
        DialogResult = false;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            PickedColor = null;
            DialogResult = false;
            Close();
        }
    }
}
