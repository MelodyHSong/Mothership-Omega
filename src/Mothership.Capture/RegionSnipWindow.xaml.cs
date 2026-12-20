using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mothership.Capture;

public partial class RegionSnipWindow : Window
{
    private readonly BitmapSource _frozenDesktop;
    private readonly double _scaleX;
    private readonly double _scaleY;
    private bool _dragging;
    private Point _startPt;

    public BitmapSource? CapturedRegion { get; private set; }

    public RegionSnipWindow(BitmapSource frozenDesktop, System.Drawing.Rectangle virtualBounds)
    {
        InitializeComponent();
        _frozenDesktop = frozenDesktop;
        BackdropImage.Source = frozenDesktop;

        // Convert physical virtual screen bounds to WPF DIPs dynamically when loaded
        Loaded += (_, _) =>
        {
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            Left = virtualBounds.Left * m.M11;
            Top = virtualBounds.Top * m.M22;
            Width = virtualBounds.Width * m.M11;
            Height = virtualBounds.Height * m.M22;
        };

        var primaryDpi = VisualTreeHelper.GetDpi(this);
        _scaleX = primaryDpi.DpiScaleX;
        _scaleY = primaryDpi.DpiScaleY;
        Left = virtualBounds.Left / _scaleX;
        Top = virtualBounds.Top / _scaleY;
        Width = virtualBounds.Width / _scaleX;
        Height = virtualBounds.Height / _scaleY;
    }

    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _startPt = e.GetPosition(OverlayCanvas);
        Canvas.SetLeft(SelectionRect, _startPt.X);
        Canvas.SetTop(SelectionRect, _startPt.Y);
        SelectionRect.Width = 0;
        SelectionRect.Height = 0;
        SelectionRect.Visibility = Visibility.Visible;
        DimPill.Visibility = Visibility.Visible;
        RootGrid.CaptureMouse();
    }

    private void RootGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = e.GetPosition(OverlayCanvas);
        double x = Math.Min(_startPt.X, cur.X);
        double y = Math.Min(_startPt.Y, cur.Y);
        double w = Math.Abs(cur.X - _startPt.X);
        double h = Math.Abs(cur.Y - _startPt.Y);

        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = w;
        SelectionRect.Height = h;

        int pxW = (int)Math.Round(w * (_frozenDesktop.PixelWidth / Math.Max(1.0, ActualWidth)));
        int pxH = (int)Math.Round(h * (_frozenDesktop.PixelHeight / Math.Max(1.0, ActualHeight)));
        TxtDims.Text = $"{pxW} × {pxH} px";
        Canvas.SetLeft(DimPill, x);
        Canvas.SetTop(DimPill, Math.Max(8, y - 28));
    }

    private void RootGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        RootGrid.ReleaseMouseCapture();

        double x = Canvas.GetLeft(SelectionRect);
        double y = Canvas.GetTop(SelectionRect);
        double w = SelectionRect.Width;
        double h = SelectionRect.Height;

        if (w >= 4 && h >= 4 && ActualWidth > 0 && ActualHeight > 0)
        {
            double rx = _frozenDesktop.PixelWidth / ActualWidth;
            double ry = _frozenDesktop.PixelHeight / ActualHeight;
            var crop = new Int32Rect(
                (int)Math.Round(x * rx),
                (int)Math.Round(y * ry),
                Math.Max(1, (int)Math.Round(w * rx)),
                Math.Max(1, (int)Math.Round(h * ry)));
            CapturedRegion = ScreenCaptureHelper.CropBitmapSource(_frozenDesktop, crop);
            DialogResult = true;
        }
        else
        {
            DialogResult = false;
        }
        Close();
    }

    private void RootGrid_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}
