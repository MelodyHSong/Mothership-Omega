using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Mothership.Capture;

/// <summary>
/// Zero-dependency native Windows GDI+ screen capture &amp; wallpaper lookup helpers.
/// </summary>
public static class ScreenCaptureHelper
{
    private const int SpiGetDeskWallpaper = 0x0073;

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(int uAction, int uParam, StringBuilder lpvParam, int fuWinIni);

    public static Rectangle GetVirtualScreenBounds()
    {
        return System.Windows.Forms.SystemInformation.VirtualScreen;
    }

    public static Bitmap CaptureVirtualDesktopBitmap()
    {
        var bounds = GetVirtualScreenBounds();
        return CaptureRegionBitmap(bounds);
    }

    public static Bitmap CapturePrimaryScreenBitmap()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return CaptureRegionBitmap(bounds);
    }

    public static Bitmap CaptureRegionBitmap(Rectangle rect)
    {
        int w = Math.Max(1, rect.Width);
        int h = Math.Max(1, rect.Height);
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var gfx = Graphics.FromImage(bmp);
        gfx.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
        return bmp;
    }

    public static BitmapSource ToFrozenBitmapSource(Bitmap bmp)
    {
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
    }

    public static BitmapSource CropBitmapSource(BitmapSource source, Int32Rect rect)
    {
        int x = Math.Clamp(rect.X, 0, Math.Max(0, source.PixelWidth - 1));
        int y = Math.Clamp(rect.Y, 0, Math.Max(0, source.PixelHeight - 1));
        int w = Math.Clamp(rect.Width, 1, Math.Max(1, source.PixelWidth - x));
        int h = Math.Clamp(rect.Height, 1, Math.Max(1, source.PixelHeight - y));
        var cropped = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
        cropped.Freeze();
        return cropped;
    }

    public static void SaveAsPng(BitmapSource source, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(source));
        using var fs = File.Create(path);
        enc.Save(fs);
    }

    public static string? GetActiveWallpaperPath()
    {
        try
        {
            var sb = new StringBuilder(512);
            if (SystemParametersInfo(SpiGetDeskWallpaper, sb.Capacity, sb, 0))
            {
                var path = sb.ToString().TrimEnd('\0').Trim();
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    return path;
            }
        }
        catch { }
        return null;
    }

    public static BitmapSource? LoadImageFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }
}
