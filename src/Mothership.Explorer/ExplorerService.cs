using System.IO;
using Mothership.Core;

namespace Mothership.Explorer;

public static class ExplorerService
{
    public static List<ExplorerEntry> ListDirectory(string path, MothershipDatabase? db = null)
    {
        var entries = new List<ExplorerEntry>();
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return entries;

        var tags = db is not null ? db.GetTagsInFolder(path) : new Dictionary<string, ItemTagRecord>();

        var opts = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.System,
        };

        var di = new DirectoryInfo(path);

        try
        {
            foreach (var sub in di.EnumerateDirectories("*", opts).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                var entry = new ExplorerEntry
                {
                    Name = sub.Name,
                    FullPath = sub.FullName,
                    IsDirectory = true,
                    Extension = "",
                    TypeLabel = "Folder",
                    SizeBytes = -1,
                    SizeDisplay = "",
                    ModifiedLocal = sub.LastWriteTime,
                    ModifiedDisplay = sub.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                    Icon = ShellIconCache.GetIcon(sub.FullName, isDirectory: true),
                    IsHidden = (sub.Attributes & FileAttributes.Hidden) != 0,
                };
                ApplyTag(entry, tags);
                entries.Add(entry);
            }

            foreach (var fi in di.EnumerateFiles("*", opts).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                var ext = fi.Extension;
                var entry = new ExplorerEntry
                {
                    Name = fi.Name,
                    FullPath = fi.FullName,
                    IsDirectory = false,
                    Extension = ext,
                    TypeLabel = string.IsNullOrEmpty(ext) ? "File" : $"{ext.TrimStart('.').ToUpperInvariant()} File",
                    SizeBytes = fi.Length,
                    SizeDisplay = FormatSize(fi.Length),
                    ModifiedLocal = fi.LastWriteTime,
                    ModifiedDisplay = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                    Icon = ShellIconCache.GetIcon(fi.FullName, isDirectory: false),
                    IsHidden = (fi.Attributes & FileAttributes.Hidden) != 0,
                };
                ApplyTag(entry, tags);
                entries.Add(entry);
            }
        }
        catch
        {
            // Return whatever entries were readable
        }

        return entries;
    }

    private static void ApplyTag(ExplorerEntry entry, Dictionary<string, ItemTagRecord> tags)
    {
        var key = entry.FullPath.Trim().TrimEnd('\\', '/').ToLowerInvariant();
        if (tags.TryGetValue(key, out var rec))
        {
            entry.TagName = rec.TagName;
            entry.TagColor = rec.TagColor;
            entry.TagBrush = CozyTagPresets.ToFrozenBrush(rec.TagColor);
        }
    }

    public static List<BreadcrumbPart> BuildBreadcrumbs(string path)
    {
        var parts = new List<BreadcrumbPart>();
        if (string.IsNullOrWhiteSpace(path))
            return parts;

        var di = new DirectoryInfo(path);
        var stack = new Stack<BreadcrumbPart>();
        while (di is not null)
        {
            var label = string.IsNullOrEmpty(di.Name) ? di.FullName : di.Name.TrimEnd('\\');
            stack.Push(new BreadcrumbPart(label, di.FullName));
            di = di.Parent;
        }
        while (stack.Count > 0)
            parts.Add(stack.Pop());

        return parts;
    }

    public static List<FavoriteItem> LoadFavorites()
    {
        var items = new List<FavoriteItem>();

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        AddIfExists(items, "Quick Access", "Home", userProfile);
        AddIfExists(items, "Quick Access", "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        AddIfExists(items, "Quick Access", "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddIfExists(items, "Quick Access", "Downloads", Path.Combine(userProfile, "Downloads"));

        foreach (var proj in WorkspaceDataLoader.LoadDockedProjects())
        {
            if (Directory.Exists(proj.Path))
                items.Add(new FavoriteItem("Docked", proj.Name, proj.Path));
        }

        foreach (var drv in DriveInfo.GetDrives())
        {
            try
            {
                if (!drv.IsReady) continue;
                var label = string.IsNullOrWhiteSpace(drv.VolumeLabel) ? drv.Name.TrimEnd('\\') : $"{drv.VolumeLabel} ({drv.Name.TrimEnd('\\')})";
                var free = FormatSize(drv.AvailableFreeSpace);
                items.Add(new FavoriteItem("Drives", label, drv.RootDirectory.FullName, $"{free} free"));
            }
            catch { }
        }

        return items;
    }

    private static void AddIfExists(List<FavoriteItem> list, string group, string label, string path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            list.Add(new FavoriteItem(group, label, path));
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "";
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.0} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.0} MB";
        if (bytes >= 1L << 10) return $"{bytes / (double)(1L << 10):0.0} KB";
        return $"{bytes} B";
    }
}
