using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Mothership.Win32;

namespace Mothership.App;

public static class AppIconCache
{
    private static readonly ConcurrentDictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? GetIcon(string appUserModelId, int size = 36)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId))
            return null;

        return Cache.GetOrAdd(appUserModelId, id =>
        {
            nint hBitmap = AppIconExtractor.TryExtractAppHBitmap(id, size);
            if (hBitmap == 0) return null;
            try
            {
                var bmp = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(size, size));
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
            finally
            {
                AppIconExtractor.DeleteObject(hBitmap);
            }
        });
    }
}
