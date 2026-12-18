using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mothership.Win32;

namespace Mothership.Explorer;

public static class ShellIconCache
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? GetIcon(string fullPath, bool isDirectory)
    {
        var ext = isDirectory ? "<DIR>" : Path.GetExtension(fullPath);
        // .exe, .ico, and .lnk have unique per-file icons; other extensions share a cached icon
        var key = (!isDirectory && ext is ".exe" or ".ico" or ".lnk")
            ? fullPath
            : (string.IsNullOrEmpty(ext) ? "<FILE>" : ext);

        return Cache.GetOrAdd(key, _ => ExtractFrozenIcon(fullPath, isDirectory));
    }

    private static ImageSource? ExtractFrozenIcon(string path, bool isDirectory)
    {
        nint hIcon = 0;
        try
        {
            hIcon = ShellInteropService.ExtractSmallIconHandle(path, isDirectory);
            if (hIcon == 0)
                return null;

            var bmp = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hIcon != 0)
                ShellInteropService.ReleaseIconHandle(hIcon);
        }
    }
}
