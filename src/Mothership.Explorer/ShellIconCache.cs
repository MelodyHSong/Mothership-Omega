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
    private static readonly ConcurrentDictionary<string, ImageSource?> SmallCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, ImageSource?> LargeCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, ImageSource?> ThumbCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<string> ThumbOrder = new();
    private const int MaxThumbCacheEntries = 260;

    private static readonly HashSet<string> ThumbImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff",
    };

    public static bool IsThumbnailImage(string extension) =>
        !string.IsNullOrEmpty(extension) && ThumbImageExts.Contains(extension);

    public static ImageSource? GetIcon(string fullPath, bool isDirectory)
    {
        var key = BuildIconKey(fullPath, isDirectory);
        return SmallCache.GetOrAdd(key, _ => ExtractFrozenIcon(fullPath, isDirectory, large: false));
    }

    public static ImageSource? GetLargeIcon(string fullPath, bool isDirectory)
    {
        var key = BuildIconKey(fullPath, isDirectory);
        return LargeCache.GetOrAdd(key, _ => ExtractFrozenIcon(fullPath, isDirectory, large: true));
    }

    public static Task<ImageSource?> LoadThumbnailAsync(string fullPath, DateTime modifiedLocal, int decodeWidth = 220, CancellationToken ct = default)
    {
        var cacheKey = $"{fullPath}|{modifiedLocal.Ticks}|{decodeWidth}";
        if (ThumbCache.TryGetValue(cacheKey, out var cached))
            return Task.FromResult(cached);

        return Task.Run<ImageSource?>(() =>
        {
            if (ct.IsCancellationRequested || !File.Exists(fullPath))
                return null;
            try
            {
                // Skip huge files (> 30 MB) to keep Grid View snappy
                var fi = new FileInfo(fullPath);
                if (fi.Length == 0 || fi.Length > 30L * 1024 * 1024)
                    return null;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.DecodePixelWidth = decodeWidth;
                bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();

                if (ThumbCache.TryAdd(cacheKey, bmp))
                {
                    ThumbOrder.Enqueue(cacheKey);
                    while (ThumbCache.Count > MaxThumbCacheEntries && ThumbOrder.TryDequeue(out var evict))
                        ThumbCache.TryRemove(evict, out _);
                }

                return bmp;
            }
            catch
            {
                return null;
            }
        }, ct);
    }

    private static string BuildIconKey(string fullPath, bool isDirectory)
    {
        var ext = isDirectory ? "<DIR>" : Path.GetExtension(fullPath);
        return (!isDirectory && ext is ".exe" or ".ico" or ".lnk")
            ? fullPath
            : (string.IsNullOrEmpty(ext) ? "<FILE>" : ext);
    }

    private static ImageSource? ExtractFrozenIcon(string path, bool isDirectory, bool large)
    {
        nint hIcon = 0;
        try
        {
            hIcon = large
                ? ShellInteropService.ExtractLargeIconHandle(path, isDirectory)
                : ShellInteropService.ExtractSmallIconHandle(path, isDirectory);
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
