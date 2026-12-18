using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Mothership.Snooper;

public sealed record SnooperFileEntry(
    int Rank,
    string Name,
    string Extension,
    string Directory,
    string FullPath,
    long SizeBytes)
{
    public string FormattedSize => SnooperEngine.FormatBytes(SizeBytes);
}

public sealed record SnooperFolderEntry(
    int Rank,
    string FullPath,
    long SizeBytes,
    double SharePercent)
{
    public string FormattedSize => SnooperEngine.FormatBytes(SizeBytes);
    public string ShareText => $"{SharePercent:0.0}%";
}

public sealed record SnooperExtensionEntry(
    string Extension,
    int FileCount,
    long TotalBytes,
    double SharePercent)
{
    public string FormattedSize => SnooperEngine.FormatBytes(TotalBytes);
    public string ShareText => $"{SharePercent:0.0}%";
}

public sealed record StorageScanProgress(
    long FilesScanned,
    long FoldersScanned,
    long TotalBytes,
    double ElapsedSeconds,
    double FilesPerSecond,
    string CurrentDirectory);

public sealed record StorageScanResult(
    string TargetPath,
    List<SnooperFileEntry> TopFiles,
    List<SnooperFolderEntry> TopFolders,
    List<SnooperExtensionEntry> ExtensionBreakdown,
    long TotalFiles,
    long TotalFolders,
    long TotalBytes,
    double DurationSeconds,
    bool WasCancelled);

public sealed record SnooperSearchEntry(
    int Rank,
    double Relevance,
    string Name,
    string Extension,
    string Directory,
    string FullPath,
    long SizeBytes)
{
    public string RelevanceText => $"{Relevance * 100.0:0.0}%";
    public string FormattedSize => SnooperEngine.FormatBytes(SizeBytes);
}

public sealed record SearchScanProgress(
    long FoldersScanned,
    long FilesChecked,
    int MatchesFound,
    double ElapsedSeconds,
    string CurrentDirectory);

public sealed record SearchScanResult(
    string TargetPath,
    string Query,
    string ExtensionFilter,
    List<SnooperSearchEntry> Results,
    int TotalMatches,
    long TotalFolders,
    long TotalFilesChecked,
    double DurationSeconds,
    bool WasCancelled);

public sealed record DirectoryTreeResult(
    string TargetPath,
    string TreeText,
    int DirectoryCount,
    int FileCount,
    int PermissionDeniedCount,
    double DurationSeconds,
    bool WasCancelled);

public sealed record DriveSummary(
    string RootPath,
    string DisplayLabel,
    long TotalBytes,
    long UsedBytes,
    long FreeBytes,
    double UsedPercent);

/// <summary>
/// Native .NET 10 high-speed engines for Stellar Snooper:
/// 1) Non-blocking Storage Space Analyzer (Top Files, Top Folders, Extension Breakdown)
/// 2) Relevance-Ranked File Searcher (Sequence-similarity + substring scoring)
/// 3) Visual ASCII Directory Tree Mapper (├──, └──, │   )
/// 4) JSON / CSV / TXT Report Exporters
/// </summary>
public static class SnooperEngine
{
    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1L << 40) return $"{bytes / (double)(1L << 40):0.00} TB";
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.00} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.00} MB";
        if (bytes >= 1L << 10) return $"{bytes / (double)(1L << 10):0.00} KB";
        return $"{bytes} B";
    }

    public static List<DriveSummary> GetReadyDrives()
    {
        var list = new List<DriveSummary>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady) continue;
                long total = Math.Max(1, d.TotalSize);
                long free = Math.Max(0, d.AvailableFreeSpace);
                long used = Math.Max(0, total - free);
                double pct = used * 100.0 / total;
                var vol = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.Name.TrimEnd('\\') : $"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})";
                list.Add(new DriveSummary(d.Name, $"{vol} • {FormatBytes(free)} free", total, used, free, pct));
            }
            catch { }
        }
        return list;
    }

    public static DriveSummary? TryGetDriveForPath(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrWhiteSpace(root)) return null;
            var d = new DriveInfo(root);
            if (!d.IsReady) return null;
            long total = Math.Max(1, d.TotalSize);
            long free = Math.Max(0, d.AvailableFreeSpace);
            long used = Math.Max(0, total - free);
            double pct = used * 100.0 / total;
            var vol = string.IsNullOrWhiteSpace(d.VolumeLabel) ? d.Name.TrimEnd('\\') : $"{d.VolumeLabel} ({d.Name.TrimEnd('\\')})";
            return new DriveSummary(d.Name, vol, total, used, free, pct);
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------
    // 1. STORAGE SPACE ANALYZER
    // ------------------------------------------------------------------
    public static Task<StorageScanResult> ScanStorageAsync(
        string targetPath,
        int topFilesLimit = 50,
        int topFoldersLimit = 30,
        bool includeHidden = true,
        IProgress<StorageScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var normRoot = Path.GetFullPath(targetPath).TrimEnd('\\');
            if (normRoot.EndsWith(':')) normRoot += "\\";
            var rootKey = normRoot.TrimEnd('\\');

            var sw = Stopwatch.StartNew();
            var topFilesHeap = new PriorityQueue<(string Name, string Ext, string Dir, string Path, long Size), long>();
            var folderSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var extStats = new Dictionary<string, (int Count, long Bytes)>(StringComparer.OrdinalIgnoreCase);

            long filesScanned = 0;
            long foldersScanned = 0;
            long totalBytes = 0;
            long lastReportMs = 0;

            var stack = new Stack<string>();
            if (Directory.Exists(normRoot))
                stack.Push(normRoot);

            var fileOpts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = false,
                AttributesToSkip = includeHidden
                    ? FileAttributes.ReparsePoint
                    : (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System),
            };

            while (stack.Count > 0 && !ct.IsCancellationRequested)
            {
                var currentDir = stack.Pop();
                foldersScanned++;
                long directBytes = 0;

                try
                {
                    var di = new DirectoryInfo(currentDir);
                    foreach (var fi in di.EnumerateFiles("*", fileOpts))
                    {
                        if (ct.IsCancellationRequested) break;
                        long len;
                        try { len = fi.Length; } catch { continue; }

                        filesScanned++;
                        directBytes += len;
                        totalBytes += len;

                        var ext = string.IsNullOrEmpty(fi.Extension) ? "[No Ext]" : fi.Extension.ToLowerInvariant();
                        if (extStats.TryGetValue(ext, out var curExt))
                            extStats[ext] = (curExt.Count + 1, curExt.Bytes + len);
                        else
                            extStats[ext] = (1, len);

                        if (topFilesHeap.Count < topFilesLimit)
                        {
                            topFilesHeap.Enqueue((fi.Name, ext, currentDir, fi.FullName, len), len);
                        }
                        else if (topFilesHeap.TryPeek(out _, out var minLen) && len > minLen)
                        {
                            topFilesHeap.DequeueEnqueue((fi.Name, ext, currentDir, fi.FullName, len), len);
                        }
                    }

                    // Roll direct bytes upward to target root
                    if (directBytes > 0)
                    {
                        var cur = currentDir;
                        while (!string.IsNullOrEmpty(cur))
                        {
                            folderSizes[cur] = folderSizes.TryGetValue(cur, out var prev) ? prev + directBytes : directBytes;
                            if (cur.TrimEnd('\\').Equals(rootKey, StringComparison.OrdinalIgnoreCase))
                                break;
                            var parent = Path.GetDirectoryName(cur);
                            if (string.IsNullOrEmpty(parent) || parent.Equals(cur, StringComparison.OrdinalIgnoreCase))
                                break;
                            cur = parent;
                        }
                    }

                    foreach (var sub in di.EnumerateDirectories("*", fileOpts))
                    {
                        if (ct.IsCancellationRequested) break;
                        // Avoid NTFS symlink/junction cycles
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        stack.Push(sub.FullName);
                    }
                }
                catch
                {
                    // Skip inaccessible folders gracefully
                }

                if (progress is not null && sw.ElapsedMilliseconds - lastReportMs >= 90)
                {
                    lastReportMs = sw.ElapsedMilliseconds;
                    double secs = Math.Max(0.001, sw.Elapsed.TotalSeconds);
                    progress.Report(new StorageScanProgress(
                        filesScanned,
                        foldersScanned,
                        totalBytes,
                        secs,
                        filesScanned / secs,
                        currentDir));
                }
            }

            sw.Stop();
            double duration = Math.Max(0.001, sw.Elapsed.TotalSeconds);

            var topFilesRaw = new List<(string Name, string Ext, string Dir, string Path, long Size)>(topFilesHeap.Count);
            while (topFilesHeap.Count > 0) topFilesRaw.Add(topFilesHeap.Dequeue());
            topFilesRaw.Sort((a, b) => b.Size.CompareTo(a.Size));
            var topFiles = topFilesRaw
                .Select((x, i) => new SnooperFileEntry(i + 1, x.Name, x.Ext, x.Dir, x.Path, x.Size))
                .ToList();

            double denom = Math.Max(1.0, totalBytes);
            var topFolders = folderSizes
                .OrderByDescending(kv => kv.Value)
                .Take(topFoldersLimit)
                .Select((kv, i) => new SnooperFolderEntry(i + 1, kv.Key, kv.Value, kv.Value * 100.0 / denom))
                .ToList();

            var extBreakdown = extStats
                .OrderByDescending(kv => kv.Value.Bytes)
                .Take(40)
                .Select(kv => new SnooperExtensionEntry(kv.Key, kv.Value.Count, kv.Value.Bytes, kv.Value.Bytes * 100.0 / denom))
                .ToList();

            return new StorageScanResult(
                normRoot,
                topFiles,
                topFolders,
                extBreakdown,
                filesScanned,
                foldersScanned,
                totalBytes,
                duration,
                ct.IsCancellationRequested);
        }, CancellationToken.None);
    }

    // ------------------------------------------------------------------
    // 2. RELEVANCE-RANKED FILE SEARCHER
    // ------------------------------------------------------------------
    public static Task<SearchScanResult> SearchFilesAsync(
        string targetPath,
        string query,
        string extensionFilter = "ANY",
        int? limit = 100,
        IProgress<SearchScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var normRoot = Path.GetFullPath(targetPath);
            var q = (query ?? "").Trim().ToLowerInvariant();
            var cleanExt = (extensionFilter ?? "ANY").Trim().TrimStart('.').ToLowerInvariant();
            bool anyExt = string.IsNullOrEmpty(cleanExt) || cleanExt == "any" || cleanExt == "*";

            var sw = Stopwatch.StartNew();
            var rawMatches = new List<(double Score, string Name, string Ext, string Dir, string Path, long Size)>();
            long foldersScanned = 0;
            long filesChecked = 0;
            long lastReportMs = 0;

            var stack = new Stack<string>();
            if (Directory.Exists(normRoot)) stack.Push(normRoot);

            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = false,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };

            while (stack.Count > 0 && !ct.IsCancellationRequested)
            {
                var currentDir = stack.Pop();
                foldersScanned++;

                try
                {
                    var di = new DirectoryInfo(currentDir);
                    foreach (var fi in di.EnumerateFiles("*", opts))
                    {
                        if (ct.IsCancellationRequested) break;
                        filesChecked++;

                        var fileExt = fi.Extension.TrimStart('.').ToLowerInvariant();
                        if (!anyExt && !fileExt.Equals(cleanExt, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var lowerName = fi.Name.ToLowerInvariant();
                        if (!string.IsNullOrEmpty(q) && !lowerName.Contains(q, StringComparison.Ordinal))
                            continue;

                        long len = 0;
                        try { len = fi.Length; } catch { }

                        double rel = string.IsNullOrEmpty(q) ? 1.0 : ComputeSequenceRatio(q, lowerName);
                        var displayExt = string.IsNullOrEmpty(fi.Extension) ? "[No Ext]" : fi.Extension.ToLowerInvariant();
                        rawMatches.Add((rel, fi.Name, displayExt, currentDir, fi.FullName, len));
                    }

                    foreach (var sub in di.EnumerateDirectories("*", opts))
                    {
                        if (ct.IsCancellationRequested) break;
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        stack.Push(sub.FullName);
                    }
                }
                catch { }

                if (progress is not null && sw.ElapsedMilliseconds - lastReportMs >= 90)
                {
                    lastReportMs = sw.ElapsedMilliseconds;
                    progress.Report(new SearchScanProgress(
                        foldersScanned,
                        filesChecked,
                        rawMatches.Count,
                        Math.Max(0.001, sw.Elapsed.TotalSeconds),
                        currentDir));
                }
            }

            sw.Stop();
            IEnumerable<(double Score, string Name, string Ext, string Dir, string Path, long Size)> ordered =
                !string.IsNullOrEmpty(q)
                    ? rawMatches.OrderByDescending(x => x.Score).ThenByDescending(x => x.Size)
                    : rawMatches.OrderByDescending(x => x.Size);

            if (limit.HasValue && limit.Value > 0)
                ordered = ordered.Take(limit.Value);

            var results = ordered
                .Select((x, i) => new SnooperSearchEntry(i + 1, x.Score, x.Name, x.Ext, x.Dir, x.Path, x.Size))
                .ToList();

            return new SearchScanResult(
                normRoot,
                query ?? "",
                anyExt ? "ANY" : "." + cleanExt,
                results,
                rawMatches.Count,
                foldersScanned,
                filesChecked,
                Math.Max(0.001, sw.Elapsed.TotalSeconds),
                ct.IsCancellationRequested);
        }, CancellationToken.None);
    }

    /// <summary>
    /// Fast LCS-based similarity ratio matching Python difflib.SequenceMatcher.ratio() semantics (0.0 .. 1.0).
    /// </summary>
    public static double ComputeSequenceRatio(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0.0;
        if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return 1.0;

        int n = a.Length;
        int m = b.Length;
        // Guard very long filenames
        if (n > 128) a = a[..128];
        if (m > 128) b = b[..128];
        n = a.Length;
        m = b.Length;

        var prev = new int[m + 1];
        var curr = new int[m + 1];
        for (int i = 1; i <= n; i++)
        {
            char ca = a[i - 1];
            for (int j = 1; j <= m; j++)
            {
                curr[j] = ca == b[j - 1]
                    ? prev[j - 1] + 1
                    : Math.Max(prev[j], curr[j - 1]);
            }
            (prev, curr) = (curr, prev);
            Array.Clear(curr);
        }

        int lcs = prev[m];
        return Math.Clamp((2.0 * lcs) / (n + m), 0.0, 1.0);
    }

    // ------------------------------------------------------------------
    // 3. VISUAL ASCII DIRECTORY TREE MAPPER
    // ------------------------------------------------------------------
    public static Task<DirectoryTreeResult> MapDirectoryAsync(
        string startPath,
        int? maxDepth = 3,
        bool ignoreHidden = true,
        bool foldersOnly = false,
        IProgress<(int Dirs, int Files)>? progress = null,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var normStart = Path.GetFullPath(startPath);
            var sb = new StringBuilder(8192);
            sb.AppendLine($"☆ Directory Map for: {normStart}");
            sb.AppendLine();

            int dirCount = 0;
            int fileCount = 0;
            int deniedCount = 0;

            void Walk(string current, string indent, int depth)
            {
                if (ct.IsCancellationRequested) return;
                if (maxDepth.HasValue && depth > maxDepth.Value) return;

                List<(string Name, string FullPath, bool IsDir)> entries;
                try
                {
                    var di = new DirectoryInfo(current);
                    entries = [];
                    foreach (var sub in di.EnumerateDirectories())
                    {
                        if (ignoreHidden && (sub.Name.StartsWith('.') || (sub.Attributes & FileAttributes.Hidden) != 0))
                            continue;
                        entries.Add((sub.Name, sub.FullName, true));
                    }
                    if (!foldersOnly)
                    {
                        foreach (var fi in di.EnumerateFiles())
                        {
                            if (ignoreHidden && (fi.Name.StartsWith('.') || (fi.Attributes & FileAttributes.Hidden) != 0))
                                continue;
                            entries.Add((fi.Name, fi.FullName, false));
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    deniedCount++;
                    sb.AppendLine($"{indent}└── [Permission Denied]");
                    return;
                }
                catch (Exception ex)
                {
                    sb.AppendLine($"{indent}└── [Error: {ex.Message}]");
                    return;
                }

                entries.Sort((x, y) =>
                {
                    int cmp = y.IsDir.CompareTo(x.IsDir);
                    return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(x.Name, y.Name);
                });

                for (int i = 0; i < entries.Count; i++)
                {
                    if (ct.IsCancellationRequested) break;
                    var (name, fullPath, isDir) = entries[i];
                    bool isLast = i == entries.Count - 1;
                    var connector = isLast ? "└── " : "├── ";

                    if (isDir)
                    {
                        dirCount++;
                        sb.AppendLine($"{indent}{connector}{name}/");
                    }
                    else
                    {
                        fileCount++;
                        sb.AppendLine($"{indent}{connector}{name}");
                    }

                    if (progress is not null && (dirCount + fileCount) % 80 == 0)
                        progress.Report((dirCount, fileCount));

                    if (isDir)
                    {
                        var extIndent = isLast ? "    " : "│   ";
                        // Guard against reparse point loops
                        try
                        {
                            if ((File.GetAttributes(fullPath) & FileAttributes.ReparsePoint) == 0)
                                Walk(fullPath, indent + extIndent, depth + 1);
                        }
                        catch { }
                    }
                }
            }

            Walk(normStart, "", 1);
            sw.Stop();

            return new DirectoryTreeResult(
                normStart,
                sb.ToString(),
                dirCount,
                fileCount,
                deniedCount,
                Math.Max(0.001, sw.Elapsed.TotalSeconds),
                ct.IsCancellationRequested);
        }, CancellationToken.None);
    }

    // ------------------------------------------------------------------
    // 4. REPORT EXPORTERS (JSON / CSV / TXT)
    // ------------------------------------------------------------------
    public static void ExportStorageReport(StorageScanResult result, string destPath)
    {
        var ext = Path.GetExtension(destPath).ToLowerInvariant();
        if (ext == ".json")
        {
            var json = JsonSerializer.Serialize(new
            {
                tool = "Møthership Ω — Stellar Snooper",
                timestamp = DateTime.Now.ToString("O"),
                target = result.TargetPath,
                total_files = result.TotalFiles,
                total_folders = result.TotalFolders,
                total_bytes = result.TotalBytes,
                total_formatted = FormatBytes(result.TotalBytes),
                duration_seconds = Math.Round(result.DurationSeconds, 3),
                top_files = result.TopFiles,
                top_folders = result.TopFolders,
                extensions = result.ExtensionBreakdown,
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(destPath, json, Encoding.UTF8);
        }
        else if (ext == ".csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Category,Rank,NameOrPath,Extension,SizeBytes,FormattedSize,DirectoryOrShare");
            foreach (var f in result.TopFiles)
                sb.AppendLine($"File,{f.Rank},{Csv(f.Name)},{Csv(f.Extension)},{f.SizeBytes},{Csv(f.FormattedSize)},{Csv(f.Directory)}");
            foreach (var d in result.TopFolders)
                sb.AppendLine($"Folder,{d.Rank},{Csv(d.FullPath)},,{d.SizeBytes},{Csv(d.FormattedSize)},{Csv(d.ShareText)}");
            File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
        }
        else
        {
            var sb = new StringBuilder();
            sb.AppendLine($"☆ Stellar Snooper Storage Report — {result.TargetPath}");
            sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss} | Files: {result.TotalFiles:N0} | Total: {FormatBytes(result.TotalBytes)} | Duration: {result.DurationSeconds:0.00}s");
            sb.AppendLine(new string('=', 96));
            sb.AppendLine("TOP LARGEST FILES:");
            foreach (var f in result.TopFiles)
                sb.AppendLine($"  #{f.Rank,-3} {f.FormattedSize,10}  {f.Name,-34}  {f.Directory}");
            sb.AppendLine();
            sb.AppendLine("TOP LARGEST FOLDERS:");
            foreach (var d in result.TopFolders)
                sb.AppendLine($"  #{d.Rank,-3} {d.FormattedSize,10} ({d.ShareText,5})  {d.FullPath}");
            File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
        }
    }

    public static void ExportSearchResults(SearchScanResult result, string destPath)
    {
        var ext = Path.GetExtension(destPath).ToLowerInvariant();
        if (ext == ".json")
        {
            var json = JsonSerializer.Serialize(new
            {
                tool = "Møthership Ω — Stellar Snooper Search",
                timestamp = DateTime.Now.ToString("O"),
                target = result.TargetPath,
                query = result.Query,
                extension = result.ExtensionFilter,
                total_matches = result.TotalMatches,
                duration_seconds = Math.Round(result.DurationSeconds, 3),
                results = result.Results,
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(destPath, json, Encoding.UTF8);
        }
        else if (ext == ".csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Rank,Relevance,FileName,Extension,SizeBytes,FormattedSize,FullPath");
            foreach (var r in result.Results)
                sb.AppendLine($"{r.Rank},{Csv(r.RelevanceText)},{Csv(r.Name)},{Csv(r.Extension)},{r.SizeBytes},{Csv(r.FormattedSize)},{Csv(r.FullPath)}");
            File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
        }
        else
        {
            var sb = new StringBuilder();
            sb.AppendLine($"☆ Stellar Snooper Search Results for '{(string.IsNullOrWhiteSpace(result.Query) ? "*" : result.Query)}' in {result.TargetPath}");
            sb.AppendLine($"Matches: {result.TotalMatches:N0} (showing {result.Results.Count}) | Duration: {result.DurationSeconds:0.00}s");
            sb.AppendLine(new string('=', 96));
            foreach (var r in result.Results)
                sb.AppendLine($"  #{r.Rank,-3} {r.RelevanceText,6}  {r.FormattedSize,10}  {r.Name,-32}  {r.FullPath}");
            File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
        }
    }

    public static void ExportTreeReport(DirectoryTreeResult result, string destPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Stellar Snooper Directory Map");
        sb.AppendLine($"# Target: {result.TargetPath}");
        sb.AppendLine($"# Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"# Directories: {result.DirectoryCount:N0} | Files: {result.FileCount:N0} | Duration: {result.DurationSeconds:0.00}s");
        sb.AppendLine(new string('=', 80));
        sb.AppendLine();
        sb.AppendLine(result.TreeText);
        File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
    }

    private static string Csv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}
