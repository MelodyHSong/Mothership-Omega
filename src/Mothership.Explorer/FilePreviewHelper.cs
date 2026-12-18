using System.IO;
using System.Text;
using System.Windows.Media.Imaging;

namespace Mothership.Explorer;

public static class FilePreviewHelper
{
    private const int MaxTextBytes = 48 * 1024;

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".webp", ".tif", ".tiff",
    };

    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ps1", ".psm1", ".psd1", ".py", ".cs", ".csproj", ".sln", ".xaml", ".xml",
        ".json", ".yaml", ".yml", ".toml", ".ini", ".cfg", ".conf", ".md", ".txt",
        ".bat", ".cmd", ".sh", ".log", ".csv", ".tsv", ".js", ".ts", ".jsx", ".tsx",
        ".html", ".htm", ".css", ".scss", ".sql", ".gitignore", ".editorconfig", ".env",
        ".manifest", ".props", ".targets", ".reg",
    };

    public static FilePreviewResult BuildPreview(ExplorerEntry entry)
    {
        try
        {
            if (entry.IsDirectory)
            {
                int dirs = 0, files = 0;
                try
                {
                    dirs = Directory.EnumerateDirectories(entry.FullPath).Count();
                    files = Directory.EnumerateFiles(entry.FullPath).Count();
                }
                catch { }

                var meta = $"Folder  •  {dirs} subfolder(s), {files} file(s)\nModified: {entry.ModifiedLocal:yyyy-MM-dd HH:mm}\nPath: {entry.FullPath}";
                return new FilePreviewResult(PreviewKind.Folder, entry.Name, "Directory", meta);
            }

            var fi = new FileInfo(entry.FullPath);
            if (!fi.Exists)
                return new FilePreviewResult(PreviewKind.None, entry.Name, "Not found", entry.FullPath);

            var baseMeta = $"{entry.TypeLabel}  •  {entry.SizeDisplay}\nModified: {fi.LastWriteTime:yyyy-MM-dd HH:mm:ss}\nCreated:  {fi.CreationTime:yyyy-MM-dd HH:mm:ss}";

            if (ImageExts.Contains(fi.Extension))
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 380;
                    bmp.UriSource = new Uri(fi.FullName, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();

                    var imgMeta = $"{baseMeta}\nPreview: {bmp.PixelWidth}×{bmp.PixelHeight} px";
                    return new FilePreviewResult(PreviewKind.Image, entry.Name, "Image Preview", imgMeta, ImagePreview: bmp);
                }
                catch
                {
                    return new FilePreviewResult(PreviewKind.Binary, entry.Name, entry.TypeLabel, baseMeta);
                }
            }

            bool isText = TextExts.Contains(fi.Extension) ||
                          fi.Name.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) ||
                          fi.Name.Equals("README", StringComparison.OrdinalIgnoreCase);

            if (isText)
            {
                var buffer = new byte[(int)Math.Min(MaxTextBytes, fi.Length)];
                using (var fs = new FileStream(fi.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int read = fs.Read(buffer, 0, buffer.Length);
                    var text = Encoding.UTF8.GetString(buffer, 0, read);
                    if (fi.Length > MaxTextBytes)
                        text += $"\n\n... [Preview truncated at {MaxTextBytes / 1024} KB of {entry.SizeDisplay}]";
                    return new FilePreviewResult(PreviewKind.Text, entry.Name, entry.TypeLabel, baseMeta, TextContent: text);
                }
            }

            return new FilePreviewResult(PreviewKind.Binary, entry.Name, entry.TypeLabel, baseMeta);
        }
        catch (Exception ex)
        {
            return new FilePreviewResult(PreviewKind.None, entry.Name, "Preview unavailable", ex.Message);
        }
    }
}
