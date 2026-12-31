using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Mothership.Core;

namespace Mothership.Explorer;

/// <summary>
/// Full Windows File Explorer operations:
/// - New Folder / New File creation with collision-safe naming & starter templates
/// - Safe Rename (case-only rename support, validation, SQLite Color Tag migration)
/// - Native Windows Shell Clipboard interop (FileDrop + Preferred DropEffect)
/// - Permanent Delete (Shift+Delete) & per-tab Undo execution
/// </summary>
public static class ExplorerFileOps
{
    private const string PreferredDropEffectFormat = "Preferred DropEffect";
    private const int DropEffectMove = 2;
    private const int DropEffectCopy = 5;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static string? ValidateEntryName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Name cannot be empty.";

        var name = rawName.Trim();
        if (name is "." or "..")
            return "Invalid reserved name.";

        if (name.EndsWith('.'))
            return "Windows names cannot end with a period.";

        var invalid = Path.GetInvalidFileNameChars();
        if (name.IndexOfAny(invalid) >= 0)
            return "Name contains invalid characters (\\ / : * ? \" < > |).";

        var stem = Path.GetFileNameWithoutExtension(name);
        if (ReservedDeviceNames.Contains(stem))
            return $"'{stem}' is a reserved Windows device name.";

        return null;
    }

    public static string MakeUniquePath(string directory, string desiredName, bool isDirectory)
    {
        var clean = desiredName.Trim();
        var candidate = Path.Combine(directory, clean);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
            return candidate;

        var stem = isDirectory ? clean : Path.GetFileNameWithoutExtension(clean);
        var ext = isDirectory ? "" : Path.GetExtension(clean);
        // Preserve dotfiles like ".gitignore" -> ".gitignore (2)"
        if (!isDirectory && string.IsNullOrEmpty(stem) && clean.StartsWith('.'))
        {
            stem = clean;
            ext = "";
        }

        for (int i = 2; i < 1000; i++)
        {
            var next = Path.Combine(directory, $"{stem} ({i}){ext}");
            if (!File.Exists(next) && !Directory.Exists(next))
                return next;
        }

        return Path.Combine(directory, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    public static string CreateNewFolder(string directory, string baseName = "New Folder")
    {
        var err = ValidateEntryName(baseName);
        if (err is not null)
            throw new ArgumentException(err, nameof(baseName));

        var target = MakeUniquePath(directory, baseName, isDirectory: true);
        Directory.CreateDirectory(target);
        return target;
    }

    public static string CreateNewFile(string directory, string fileName, string? initialContent = null)
    {
        var err = ValidateEntryName(fileName);
        if (err is not null)
            throw new ArgumentException(err, nameof(fileName));

        var target = MakeUniquePath(directory, fileName, isDirectory: false);
        var ext = Path.GetExtension(target).ToLowerInvariant();
        var content = initialContent ?? GetStarterTemplate(ext, Path.GetFileNameWithoutExtension(target));

        // Use UTF-8 with BOM for PowerShell scripts so Windows PowerShell 5.1 always parses cleanly.
        var encoding = ext is ".ps1" or ".psm1"
            ? new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)
            : new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        File.WriteAllText(target, content, encoding);
        return target;
    }

    public static string GetStarterTemplate(string ext, string stem) => ext.ToLowerInvariant() switch
    {
        ".md" => $"# {stem}\n\n",
        ".json" => "{\n  \n}\n",
        ".ps1" => $"# {stem}.ps1\n\n",
        ".py" => $"# {stem}.py\n\n",
        ".html" => $"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="UTF-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{stem}</title>
            </head>
            <body>
              <h1>{stem}</h1>
            </body>
            </html>
            """,
        _ => "",
    };

    public static string RenameEntry(string fullPath, string newName, MothershipDatabase? db = null)
    {
        var err = ValidateEntryName(newName);
        if (err is not null)
            throw new ArgumentException(err, nameof(newName));

        var trimmed = newName.Trim();
        var src = Path.GetFullPath(fullPath).TrimEnd('\\');
        bool isDir = Directory.Exists(src);
        bool isFile = !isDir && File.Exists(src);
        if (!isDir && !isFile)
            throw new FileNotFoundException("Item no longer exists.", src);

        var parent = Path.GetDirectoryName(src)
            ?? throw new InvalidOperationException("Cannot rename a root drive.");

        var currentName = Path.GetFileName(src);
        if (string.Equals(currentName, trimmed, StringComparison.Ordinal))
            return src;

        var dest = Path.Combine(parent, trimmed);
        bool caseOnly = string.Equals(currentName, trimmed, StringComparison.OrdinalIgnoreCase);

        if (!caseOnly && (File.Exists(dest) || Directory.Exists(dest)))
            throw new IOException($"An item named '{trimmed}' already exists in this folder.");

        if (caseOnly)
        {
            var tempPath = Path.Combine(parent, $"__mship_rename_{Guid.NewGuid():N}");
            if (isDir)
            {
                Directory.Move(src, tempPath);
                Directory.Move(tempPath, dest);
            }
            else
            {
                File.Move(src, tempPath);
                File.Move(tempPath, dest);
            }
        }
        else
        {
            if (isDir)
                Directory.Move(src, dest);
            else
                File.Move(src, dest);
        }

        db?.MigrateItemTagPath(src, dest);
        return dest;
    }

    public static (int Deleted, List<string> Errors) PermanentDelete(IEnumerable<string> paths)
    {
        int deleted = 0;
        var errors = new List<string>();

        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var full = Path.GetFullPath(raw).TrimEnd('\\');
            try
            {
                if (Directory.Exists(full))
                {
                    ClearReadOnlyRecursive(full);
                    Directory.Delete(full, recursive: true);
                    deleted++;
                }
                else if (File.Exists(full))
                {
                    var attrs = File.GetAttributes(full);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(full, attrs & ~FileAttributes.ReadOnly);
                    File.Delete(full);
                    deleted++;
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(full)}: {ex.Message}");
            }
        }

        return (deleted, errors);
    }

    private static void ClearReadOnlyRecursive(string dir)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var a = File.GetAttributes(f);
                    if ((a & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(f, a & ~FileAttributes.ReadOnly);
                }
                catch { }
            }
        }
        catch { }
    }

    // ------------------------------------------------------------------
    // NATIVE WINDOWS SHELL CLIPBOARD (FileDrop + Preferred DropEffect)
    // ------------------------------------------------------------------
    public static bool SetWindowsClipboardFiles(IEnumerable<string> paths, bool isCut)
    {
        var valid = paths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (valid.Length == 0) return false;

        try
        {
            var data = new DataObject();
            var sc = new StringCollection();
            sc.AddRange(valid);
            data.SetFileDropList(sc);
            data.SetData(PreferredDropEffectFormat, new MemoryStream(BitConverter.GetBytes(isCut ? DropEffectMove : DropEffectCopy)));
            Clipboard.SetDataObject(data, copy: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static (string[] Paths, bool IsCut) GetWindowsClipboardFiles()
    {
        try
        {
            var data = Clipboard.GetDataObject();
            if (data is null || !data.GetDataPresent(DataFormats.FileDrop))
                return ([], false);

            if (data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
                return ([], false);

            bool isCut = false;
            if (data.GetDataPresent(PreferredDropEffectFormat))
            {
                var raw = data.GetData(PreferredDropEffectFormat);
                if (raw is MemoryStream ms && ms.Length >= 4)
                {
                    var buf = new byte[4];
                    ms.Position = 0;
                    _ = ms.Read(buf, 0, 4);
                    int effect = BitConverter.ToInt32(buf, 0);
                    isCut = (effect & DropEffectMove) != 0;
                }
                else if (raw is byte[] bytes && bytes.Length >= 4)
                {
                    int effect = BitConverter.ToInt32(bytes, 0);
                    isCut = (effect & DropEffectMove) != 0;
                }
            }

            return (files, isCut);
        }
        catch
        {
            return ([], false);
        }
    }

    public static bool HasWindowsClipboardFiles()
    {
        try { return Clipboard.ContainsFileDropList(); }
        catch { return false; }
    }

    public static void ClearWindowsClipboard()
    {
        try { Clipboard.Clear(); }
        catch { }
    }

    // ------------------------------------------------------------------
    // UNDO EXECUTION (Create, Rename, Move, Copy)
    // ------------------------------------------------------------------
    public static (bool Ok, string Message, List<string> SelectPaths) ExecuteUndo(
        ExplorerUndoRecord record,
        MothershipDatabase? db = null)
    {
        var selectPaths = new List<string>();
        var errors = new List<string>();
        int reversed = 0;

        switch (record.Kind)
        {
            case ExplorerUndoKind.Rename:
                foreach (var item in record.Items)
                {
                    try
                    {
                        var origName = Path.GetFileName(item.SourcePath.TrimEnd('\\'));
                        if ((File.Exists(item.TargetPath) || Directory.Exists(item.TargetPath)) && !string.IsNullOrEmpty(origName))
                        {
                            var restored = RenameEntry(item.TargetPath, origName, db);
                            selectPaths.Add(restored);
                            reversed++;
                        }
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
                break;

            case ExplorerUndoKind.Move:
                foreach (var item in record.Items)
                {
                    try
                    {
                        var origParent = Path.GetDirectoryName(item.SourcePath.TrimEnd('\\'));
                        if (string.IsNullOrEmpty(origParent) || !Directory.Exists(origParent))
                            continue;
                        if (!File.Exists(item.TargetPath) && !Directory.Exists(item.TargetPath))
                            continue;
                        if (File.Exists(item.SourcePath) || Directory.Exists(item.SourcePath))
                        {
                            errors.Add($"Cannot restore '{Path.GetFileName(item.SourcePath)}': target already exists.");
                            continue;
                        }

                        if (item.IsDirectory)
                        {
                            if (ExplorerTransferHelper.IsSameVolume(item.TargetPath, item.SourcePath))
                                Directory.Move(item.TargetPath, item.SourcePath);
                            else
                            {
                                ExplorerTransferHelper.CopyDirectoryRecursive(item.TargetPath, item.SourcePath);
                                Directory.Delete(item.TargetPath, recursive: true);
                            }
                        }
                        else
                        {
                            File.Move(item.TargetPath, item.SourcePath);
                        }

                        db?.MigrateItemTagPath(item.TargetPath, item.SourcePath);
                        selectPaths.Add(item.SourcePath);
                        reversed++;
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
                break;

            case ExplorerUndoKind.Copy:
                foreach (var item in record.Items)
                {
                    try
                    {
                        if (item.IsDirectory && Directory.Exists(item.TargetPath))
                        {
                            ClearReadOnlyRecursive(item.TargetPath);
                            Directory.Delete(item.TargetPath, recursive: true);
                            reversed++;
                        }
                        else if (!item.IsDirectory && File.Exists(item.TargetPath))
                        {
                            File.Delete(item.TargetPath);
                            reversed++;
                        }
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
                break;

            case ExplorerUndoKind.Create:
                foreach (var item in record.Items)
                {
                    try
                    {
                        if (item.IsDirectory && Directory.Exists(item.TargetPath))
                        {
                            // Only remove directly if empty to never silently destroy user-added contents
                            if (!Directory.EnumerateFileSystemEntries(item.TargetPath).Any())
                            {
                                Directory.Delete(item.TargetPath, recursive: false);
                                reversed++;
                            }
                            else
                            {
                                errors.Add($"Skipped '{Path.GetFileName(item.TargetPath)}': folder is no longer empty.");
                            }
                        }
                        else if (!item.IsDirectory && File.Exists(item.TargetPath))
                        {
                            File.Delete(item.TargetPath);
                            reversed++;
                        }
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
                break;
        }

        if (reversed > 0 && errors.Count == 0)
            return (true, $"Undid {record.Description}", selectPaths);

        if (reversed > 0)
            return (true, $"Partially undid {record.Description} ({errors.Count} notice(s))", selectPaths);

        return (false, errors.Count > 0 ? string.Join(" • ", errors) : $"Nothing to undo for {record.Description}", selectPaths);
    }

    // ------------------------------------------------------------------
    // PHASE 2: BUILT-IN ZIP COMPRESSION / EXTRACTION, OPEN WITH & FOLDER SIZE
    // ------------------------------------------------------------------
    public static Task<string> CompressToZipAsync(IEnumerable<string> paths, string destDir, CancellationToken ct = default)
    {
        var items = paths
            .Where(p => !string.IsNullOrWhiteSpace(p) && (File.Exists(p) || Directory.Exists(p)))
            .Select(p => Path.GetFullPath(p).TrimEnd('\\'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (items.Count == 0)
            throw new ArgumentException("No valid files or folders selected to compress.");

        var baseName = items.Count == 1
            ? (Directory.Exists(items[0]) ? Path.GetFileName(items[0]) : Path.GetFileNameWithoutExtension(items[0]))
            : "Archive";
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Archive";

        var zipPath = MakeUniquePath(destDir, $"{baseName}.zip", isDirectory: false);

        return Task.Run(() =>
        {
            using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                if (File.Exists(item))
                {
                    archive.CreateEntryFromFile(item, Path.GetFileName(item), CompressionLevel.Optimal);
                }
                else if (Directory.Exists(item))
                {
                    var rootName = Path.GetFileName(item);
                    var dirOpts = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true };
                    bool anyEntry = false;
                    foreach (var file in Directory.EnumerateFiles(item, "*", dirOpts))
                    {
                        ct.ThrowIfCancellationRequested();
                        var rel = Path.GetRelativePath(item, file).Replace('\\', '/');
                        archive.CreateEntryFromFile(file, $"{rootName}/{rel}", CompressionLevel.Optimal);
                        anyEntry = true;
                    }
                    if (!anyEntry)
                        archive.CreateEntry($"{rootName}/");
                }
            }
            return zipPath;
        }, ct);
    }

    public static Task<(string DestFolder, int ExtractedCount)> ExtractZipAsync(
        string zipPath,
        string targetDirectory,
        bool createSubfolder,
        CancellationToken ct = default)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("ZIP archive not found.", zipPath);

        var destRoot = createSubfolder
            ? MakeUniquePath(targetDirectory, Path.GetFileNameWithoutExtension(zipPath) is { Length: > 0 } s ? s : "Extracted", isDirectory: true)
            : targetDirectory;

        return Task.Run(() =>
        {
            Directory.CreateDirectory(destRoot);
            var fullRoot = Path.GetFullPath(destRoot).TrimEnd('\\') + "\\";
            int count = 0;

            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(entry.FullName)) continue;

                var destPath = Path.GetFullPath(Path.Combine(destRoot, entry.FullName));
                // Zip-Slip guard
                if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(destPath);
                    continue;
                }

                var parent = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);

                var finalPath = File.Exists(destPath)
                    ? MakeUniquePath(parent ?? destRoot, Path.GetFileName(destPath), isDirectory: false)
                    : destPath;

                entry.ExtractToFile(finalPath, overwrite: false);
                count++;
            }

            return (destRoot, count);
        }, ct);
    }

    public static void ShowOpenWithDialog(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL \"{filePath}\"")
            {
                UseShellExecute = true,
            });
        }
        catch { }
    }

    public static Task<(long TotalBytes, int FileCount, int FolderCount)> ComputeFolderSizeAsync(
        string folderPath,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            long bytes = 0;
            int files = 0;
            int folders = 0;
            if (!Directory.Exists(folderPath))
                return (0L, 0, 0);

            var stack = new Stack<string>();
            stack.Push(folderPath);
            var opts = new EnumerationOptions { IgnoreInaccessible = true, ReturnSpecialDirectories = false };

            while (stack.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                var cur = stack.Pop();
                try
                {
                    foreach (var f in new DirectoryInfo(cur).EnumerateFiles("*", opts))
                    {
                        ct.ThrowIfCancellationRequested();
                        bytes += f.Length;
                        files++;
                    }
                    foreach (var d in new DirectoryInfo(cur).EnumerateDirectories("*", opts))
                    {
                        ct.ThrowIfCancellationRequested();
                        if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        folders++;
                        stack.Push(d.FullName);
                    }
                }
                catch { }
            }

            return (bytes, files, folders);
        }, ct);
    }

    // ------------------------------------------------------------------
    // PHASE 3: %ENV% & ~ PATH EXPANSION
    // ------------------------------------------------------------------
    public static string ExpandUserPath(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return "";

        var s = rawInput.Trim().Trim('"');
        if (s.Equals("shell:startup", StringComparison.OrdinalIgnoreCase))
            return Environment.GetFolderPath(Environment.SpecialFolder.Startup);

        if (s == "~" || s.StartsWith("~\\", StringComparison.Ordinal) || s.StartsWith("~/", StringComparison.Ordinal))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            s = s.Length == 1 ? home : Path.Combine(home, s[2..].Replace('/', '\\'));
        }

        s = Environment.ExpandEnvironmentVariables(s);
        return s.Replace('/', '\\');
    }

    // ------------------------------------------------------------------
    // v1.6 PHASE 1: BATCH FILE RENAMER & ASYNC SHA-256 / MD5 CHECKSUMS
    // ------------------------------------------------------------------
    public sealed record BatchRenameOptions(
        string FindText = "",
        string ReplaceText = "",
        bool UseRegex = false,
        bool CaseSensitive = false,
        string Prefix = "",
        string Suffix = "",
        string NumberMode = "None",       // None | Suffix | Prefix | Replace
        int StartNumber = 1,
        int NumberPad = 3,
        string NumberSeparator = "_",
        string CaseMode = "Keep",         // Keep | Lower | Upper | Title | Snake | Kebab
        string SpaceMode = "Keep",        // Keep | Underscore | Hyphen | Strip
        bool IncludeExtension = false);

    public sealed record BatchRenamePlanItem(
        string OriginalPath,
        string OriginalName,
        string ProposedName,
        string TargetPath,
        bool IsDirectory,
        bool IsChanged,
        bool HasError,
        string Status);

    public static List<BatchRenamePlanItem> BuildBatchRenamePlan(
        IEnumerable<ExplorerEntry> entries,
        BatchRenameOptions opt)
    {
        var list = entries.ToList();
        var results = new List<BatchRenamePlanItem>(list.Count);
        var sourceSet = list.Select(e => Path.GetFullPath(e.FullPath).TrimEnd('\\'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Regex? compiledRegex = null;
        string? regexError = null;
        if (opt.UseRegex && !string.IsNullOrEmpty(opt.FindText))
        {
            try
            {
                var rxOpts = opt.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;
                compiledRegex = new Regex(opt.FindText, rxOpts, TimeSpan.FromMilliseconds(250));
            }
            catch (Exception ex)
            {
                regexError = $"Invalid regex: {ex.Message}";
            }
        }

        int seq = opt.StartNumber;
        var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in list)
        {
            var src = Path.GetFullPath(entry.FullPath).TrimEnd('\\');
            var parent = Path.GetDirectoryName(src) ?? "";
            string stem = entry.IsDirectory || opt.IncludeExtension
                ? entry.Name
                : Path.GetFileNameWithoutExtension(entry.Name);
            string ext = entry.IsDirectory || opt.IncludeExtension
                ? ""
                : Path.GetExtension(entry.Name);

            if (regexError is not null)
            {
                results.Add(new BatchRenamePlanItem(src, entry.Name, entry.Name, src, entry.IsDirectory, false, true, regexError));
                continue;
            }

            string work = stem;

            // 1. Find & Replace
            if (!string.IsNullOrEmpty(opt.FindText))
            {
                if (compiledRegex is not null)
                    work = compiledRegex.Replace(work, opt.ReplaceText ?? "");
                else
                    work = work.Replace(opt.FindText, opt.ReplaceText ?? "",
                        opt.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }

            // 2. Spaces cleanup
            work = opt.SpaceMode switch
            {
                "Underscore" => Regex.Replace(work.Trim(), @"\s+", "_"),
                "Hyphen" => Regex.Replace(work.Trim(), @"\s+", "-"),
                "Strip" => Regex.Replace(work, @"\s+", ""),
                _ => work,
            };

            // 3. Case transform
            work = opt.CaseMode switch
            {
                "Lower" => work.ToLowerInvariant(),
                "Upper" => work.ToUpperInvariant(),
                "Title" => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(work.ToLowerInvariant()),
                "Snake" => Regex.Replace(work.Trim(), @"[\s\-]+", "_").ToLowerInvariant(),
                "Kebab" => Regex.Replace(work.Trim(), @"[\s_]+", "-").ToLowerInvariant(),
                _ => work,
            };

            // 4. Prefix & Suffix
            work = $"{opt.Prefix}{work}{opt.Suffix}";

            // 5. Sequential numbering
            string numStr = seq.ToString().PadLeft(Math.Clamp(opt.NumberPad, 1, 6), '0');
            seq++;
            work = opt.NumberMode switch
            {
                "Suffix" => $"{work}{opt.NumberSeparator}{numStr}",
                "Prefix" => $"{numStr}{opt.NumberSeparator}{work}",
                "Replace" => string.IsNullOrEmpty(opt.Prefix) && string.IsNullOrEmpty(opt.Suffix)
                    ? numStr
                    : $"{opt.Prefix}{numStr}{opt.Suffix}",
                _ => work,
            };

            string proposed = (work + ext).Trim();
            string target = string.IsNullOrEmpty(parent) ? proposed : Path.Combine(parent, proposed);
            bool changed = !string.Equals(entry.Name, proposed, StringComparison.Ordinal);

            string? err = ValidateEntryName(proposed);
            if (err is null && !seenTargets.Add(target))
                err = "Duplicate target name in batch";
            if (err is null && changed && !sourceSet.Contains(target) && (File.Exists(target) || Directory.Exists(target)))
                err = "Already exists on disk";

            string status = err is not null
                ? $"⚠ {err}"
                : (changed ? "✓ Ready" : "— Unchanged");

            results.Add(new BatchRenamePlanItem(src, entry.Name, proposed, target, entry.IsDirectory, changed, err is not null, status));
        }

        return results;
    }

    public static (List<ExplorerUndoItem> Applied, List<string> Errors) ApplyBatchRename(
        IReadOnlyList<BatchRenamePlanItem> plan,
        MothershipDatabase? db = null)
    {
        var toApply = plan.Where(p => p.IsChanged && !p.HasError).ToList();
        var applied = new List<ExplorerUndoItem>();
        var errors = new List<string>();
        if (toApply.Count == 0) return (applied, errors);

        // Two-pass staging rename prevents collisions on swaps or case-only renames (e.g., 1->2, 2->3)
        var staged = new List<(BatchRenamePlanItem Item, string TempPath)>();
        foreach (var item in toApply)
        {
            var parent = Path.GetDirectoryName(item.OriginalPath) ?? "";
            var tmp = Path.Combine(parent, $"__mship_bren_{Guid.NewGuid():N}");
            try
            {
                if (item.IsDirectory) Directory.Move(item.OriginalPath, tmp);
                else File.Move(item.OriginalPath, tmp);
                staged.Add((item, tmp));
            }
            catch (Exception ex)
            {
                errors.Add($"{item.OriginalName}: {ex.Message}");
            }
        }

        foreach (var (item, tmp) in staged)
        {
            try
            {
                if (item.IsDirectory) Directory.Move(tmp, item.TargetPath);
                else File.Move(tmp, item.TargetPath);
                db?.MigrateItemTagPath(item.OriginalPath, item.TargetPath);
                applied.Add(new ExplorerUndoItem(item.OriginalPath, item.TargetPath, item.IsDirectory));
            }
            catch (Exception ex)
            {
                errors.Add($"{item.OriginalName} → {item.ProposedName}: {ex.Message}");
                // Best-effort rollback of this single staged entry
                try
                {
                    if (item.IsDirectory && Directory.Exists(tmp)) Directory.Move(tmp, item.OriginalPath);
                    else if (!item.IsDirectory && File.Exists(tmp)) File.Move(tmp, item.OriginalPath);
                }
                catch { }
            }
        }

        return (applied, errors);
    }

    public sealed record FileChecksumResult(string Sha256, string Md5, long SizeBytes);

    public static Task<FileChecksumResult> ComputeChecksumsAsync(string filePath, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (!File.Exists(filePath))
                throw new FileNotFoundException("File not found.", filePath);

            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 131072);
            var buf = new byte[131072];
            long total = 0;
            int read;
            while ((read = fs.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                sha.AppendData(buf, 0, read);
                md5.AppendData(buf, 0, read);
                total += read;
            }
            return new FileChecksumResult(
                Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant(),
                Convert.ToHexString(md5.GetHashAndReset()).ToLowerInvariant(),
                total);
        }, ct);
    }
}
