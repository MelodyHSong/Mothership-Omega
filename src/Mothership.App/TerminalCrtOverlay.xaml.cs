using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mothership.Core;
using Mothership.Win32;

namespace Mothership.App;

/// <summary>
/// Click-through owned transparent overlay that renders CRT scanlines, phosphor vignette/glow,
/// and an optional faint PNG watermark directly over the embedded ConPTY terminal viewport.
/// </summary>
public partial class TerminalCrtOverlay : Window
{
    public TerminalCrtOverlay()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        DesktopWidgetWin32.SetWidgetClickThroughOnly(hwnd, clickThrough: true);
    }

    public void ApplySettings(AppearanceSettings appearance, ThemeDefinition theme)
    {
        // Scanlines & phosphor bloom tint
        var crtOn = appearance.TerminalRetroCrt;
        ScanlinesRect.Visibility = crtOn ? Visibility.Visible : Visibility.Collapsed;
        ScanlinesRect.Opacity = Math.Clamp(appearance.TerminalScanlineOpacity, 0.0, 0.65);

        PhosphorRim.Visibility = crtOn ? Visibility.Visible : Visibility.Collapsed;
        PhosphorRim.Opacity = Math.Clamp(appearance.TerminalPhosphorGlow, 0.0, 0.65);

        var accent = ThemeResourceManager.ParseColor(theme.Accents.Primary, "#5ED6C6");
        GlowCenterStop.Color = Color.FromArgb(34, accent.R, accent.G, accent.B);

        // Optional PNG watermark on terminal glass
        bool showWm = appearance.WatermarkEnabled && appearance.WatermarkOnTerminal;
        var wmPath = appearance.ResolveWatermarkPath();
        if (showWm && File.Exists(wmPath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(wmPath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                WatermarkImg.Source = bmp;
                WatermarkImg.Width = Math.Clamp(appearance.WatermarkSize * 0.8, 80, 420);
                WatermarkImg.Height = WatermarkImg.Width;
                WatermarkImg.Opacity = Math.Clamp(appearance.WatermarkOpacity, 0.02, 0.35);
                ApplyAlignment(appearance.WatermarkAlignment);
                WatermarkImg.Visibility = Visibility.Visible;
            }
            catch
            {
                WatermarkImg.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            WatermarkImg.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyAlignment(string alignment)
    {
        switch (alignment)
        {
            case "Center":
                WatermarkImg.HorizontalAlignment = HorizontalAlignment.Center;
                WatermarkImg.VerticalAlignment = VerticalAlignment.Center;
                break;
            case "TopRight":
                WatermarkImg.HorizontalAlignment = HorizontalAlignment.Right;
                WatermarkImg.VerticalAlignment = VerticalAlignment.Top;
                break;
            default:
                WatermarkImg.HorizontalAlignment = HorizontalAlignment.Right;
                WatermarkImg.VerticalAlignment = VerticalAlignment.Bottom;
                break;
        }
    }

    public void SyncBoundsToElement(FrameworkElement target, bool shouldShow)
    {
        if (!shouldShow || !target.IsVisible || target.ActualWidth < 40 || target.ActualHeight < 40 || Owner is null || !Owner.IsVisible || Owner.WindowState == WindowState.Minimized)
        {
            if (IsVisible) Hide();
            return;
        }

        try
        {
            // Leave room at the top for the TabControl tab strip header (~38px) so tabs stay crisp
            const double topInset = 42;
            const double sideInset = 10;
            double h = target.ActualHeight - topInset - sideInset;
            double w = target.ActualWidth - sideInset * 2;
            if (h < 30 || w < 30)
            {
                if (IsVisible) Hide();
                return;
            }

            var topLeftPx = target.PointToScreen(new Point(sideInset, topInset));
            var botRightPx = target.PointToScreen(new Point(sideInset + w, topInset + h));
            int px = (int)Math.Round(topLeftPx.X);
            int py = (int)Math.Round(topLeftPx.Y);
            int pw = Math.Max(10, (int)Math.Round(botRightPx.X - topLeftPx.X));
            int ph = Math.Max(10, (int)Math.Round(botRightPx.Y - topLeftPx.Y));

            if (!IsVisible)
                Show();

            var hwnd = new WindowInteropHelper(this).EnsureHandle();
            DesktopWidgetWin32.PositionOwnedOverlay(hwnd, px, py, pw, ph);
        }
        catch
        {
            // Ignore transient layout states during window transitions
        }
    }
}
