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
    private const int MaxThumbCacheEntries = 320;

    // Extensions whose icons are stored per-file (shortcuts, executables, cursors, Steam/web .url files, installers)
    private static readonly HashSet<string> PerFileIconExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".ico", ".lnk", ".url", ".cur", ".ani", ".scr", ".msi", ".appref-ms", ".website", ".pif",
    };

    private static readonly HashSet<string> ThumbImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff",
    };

    // Dedicated lightweight STA worker for IShellItemImageFactory HD icon/thumbnail extraction
    private static readonly BlockingCollection<(string Path, int SizePx, CancellationToken Ct, TaskCompletionSource<ImageSource?> Tcs)> StaQueue = new();
    private static readonly Thread StaWorker;

    static ShellIconCache()
    {
        StaWorker = new Thread(RunStaWorkerLoop)
        {
            IsBackground = true,
            Name = "Mothership.ShellImageWorker",
        };
        StaWorker.SetApartmentState(ApartmentState.STA);
        StaWorker.Start();
    }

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
        var cacheKey = $"img|{fullPath}|{modifiedLocal.Ticks}|{decodeWidth}";
        if (ThumbCache.TryGetValue(cacheKey, out var cached))
            return Task.FromResult(cached);

        return Task.Run<ImageSource?>(() =>
        {
            if (ct.IsCancellationRequested || !File.Exists(fullPath))
                return null;
            try
            {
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

                CacheThumb(cacheKey, bmp);
                return bmp;
            }
            catch
            {
                return null;
            }
        }, ct);
    }

    /// <summary>
    /// Loads a razor-sharp 192x192 Windows Shell HD icon or native shell thumbnail (for folders, .url, .lnk, .exe, .afdesign, videos, etc.)
    /// asynchronously on the STA shell worker with bounded LRU caching.
    /// </summary>
    public static Task<ImageSource?> LoadHighResShellImageAsync(
        string fullPath,
        bool isDirectory,
        DateTime modifiedLocal,
        int sizePx = 192,
        CancellationToken ct = default)
    {
        var iconKey = BuildIconKey(fullPath, isDirectory);
        // Per-file unique entries include modified ticks so edited shortcuts/files refresh cleanly;
        // shared extension/folder icons reuse one cached HD image!
        bool isPerFile = iconKey.Equals(fullPath, StringComparison.OrdinalIgnoreCase);
        var cacheKey = isPerFile
            ? $"sh|{fullPath}|{modifiedLocal.Ticks}|{sizePx}"
            : $"sh|{iconKey}|{sizePx}";

        if (ThumbCache.TryGetValue(cacheKey, out var cached))
            return Task.FromResult(cached);

        var tcs = new TaskCompletionSource<ImageSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        StaQueue.Add((fullPath, sizePx, ct, tcs));
        return tcs.Task.ContinueWith(t =>
        {
            var img = t.IsCompletedSuccessfully ? t.Result : null;
            if (img is not null)
                CacheThumb(cacheKey, img);
            return img;
        }, TaskContinuationOptions.ExecuteSynchronously);
    }

    private static void RunStaWorkerLoop()
    {
        foreach (var (path, sizePx, ct, tcs) in StaQueue.GetConsumingEnumerable())
        {
            if (ct.IsCancellationRequested)
            {
                tcs.TrySetResult(null);
                continue;
            }

            try
            {
                var res = ShellInteropService.ExtractShellImagePixels(path, sizePx);
                if (res is null)
                {
                    tcs.TrySetResult(null);
                    continue;
                }

                var (pixels, w, h, hasAlpha) = res.Value;
                var format = hasAlpha ? PixelFormats.Bgra32 : PixelFormats.Bgr32;
                var bmp = BitmapSource.Create(w, h, 96, 96, format, null, pixels, w * 4);
                bmp.Freeze();
                tcs.TrySetResult(bmp);
            }
            catch
            {
                tcs.TrySetResult(null);
            }
        }
    }

    private static void CacheThumb(string key, ImageSource bmp)
    {
        if (ThumbCache.TryAdd(key, bmp))
        {
            ThumbOrder.Enqueue(key);
            while (ThumbCache.Count > MaxThumbCacheEntries && ThumbOrder.TryDequeue(out var evict))
                ThumbCache.TryRemove(evict, out _);
        }
    }

    internal static string BuildIconKey(string fullPath, bool isDirectory)
    {
        if (isDirectory)
        {
            // Folders with a desktop.ini (e.g. Desktop, Documents, Pictures, Downloads, custom game folders) have custom icons
            try
            {
                if (File.Exists(Path.Combine(fullPath, "desktop.ini")))
                    return fullPath;
            }
            catch { }
            return "<DIR>";
        }

        var ext = Path.GetExtension(fullPath);
        if (PerFileIconExts.Contains(ext))
            return fullPath;

        return string.IsNullOrEmpty(ext) ? "<FILE>" : ext;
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
