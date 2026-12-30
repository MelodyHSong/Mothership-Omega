using System.IO;

namespace Mothership.Explorer;

public sealed record TransferSummary(
    int Succeeded,
    int Skipped,
    List<string> Errors,
    List<ExplorerUndoItem> Transferred);

/// <summary>
/// Safe Windows file/folder drag-and-drop transfer logic:
/// - Standard Windows volume semantics (Move on same volume, Copy across volumes; Ctrl=Copy, Shift=Move)
/// - Guards against dropping a folder into itself or any of its own descendants
/// - Handles cross-volume folder moves (copy + delete) and clean copy collision renaming
/// </summary>
public static class ExplorerTransferHelper
{
    public static bool IsSameVolume(string pathA, string pathB)
    {
        var rootA = Path.GetPathRoot(Path.GetFullPath(pathA));
        var rootB = Path.GetPathRoot(Path.GetFullPath(pathB));
        return !string.IsNullOrEmpty(rootA) &&
               rootA.Equals(rootB, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSameOrDescendant(string candidateParentDir, string sourceDir)
    {
        var normSource = Path.GetFullPath(sourceDir).TrimEnd('\\') + "\\";
        var normTarget = Path.GetFullPath(candidateParentDir).TrimEnd('\\') + "\\";
        return normTarget.StartsWith(normSource, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanDropPathsIntoFolder(IEnumerable<string> sourcePaths, string destDir, bool isCopy)
    {
        if (string.IsNullOrWhiteSpace(destDir) || !Directory.Exists(destDir))
            return false;

        var normDest = Path.GetFullPath(destDir).TrimEnd('\\');
        foreach (var raw in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            bool isDir = Directory.Exists(raw);
            bool isFile = !isDir && File.Exists(raw);
            if (!isDir && !isFile) continue;

            if (isDir && IsSameOrDescendant(normDest, raw))
                continue;

            var parent = Path.GetDirectoryName(Path.GetFullPath(raw))?.TrimEnd('\\');
            if (!isCopy && string.Equals(parent, normDest, StringComparison.OrdinalIgnoreCase))
                continue;

            return true;
        }
        return false;
    }

    public static TransferSummary TransferPaths(IEnumerable<string> sourcePaths, string destDir, bool move)
    {
        int ok = 0;
        int skipped = 0;
        var errors = new List<string>();
        var transferred = new List<ExplorerUndoItem>();

        if (string.IsNullOrWhiteSpace(destDir) || !Directory.Exists(destDir))
        {
            errors.Add($"Destination folder not found: {destDir}");
            return new TransferSummary(0, 0, errors, transferred);
        }

        var normDest = Path.GetFullPath(destDir).TrimEnd('\\');

        foreach (var raw in sourcePaths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var src = Path.GetFullPath(raw);
            bool isDir = Directory.Exists(src);
            bool isFile = !isDir && File.Exists(src);
            if (!isDir && !isFile)
            {
                skipped++;
                continue;
            }

            // Guard against moving/copying a folder into itself or a child of itself
            if (isDir && IsSameOrDescendant(normDest, src))
            {
                skipped++;
                continue;
            }

            var name = Path.GetFileName(src.TrimEnd('\\'));
            var parent = Path.GetDirectoryName(src.TrimEnd('\\'))?.TrimEnd('\\');
            bool sameFolder = string.Equals(parent, normDest, StringComparison.OrdinalIgnoreCase);

            if (move && sameFolder)
            {
                skipped++;
                continue;
            }

            var targetPath = Path.Combine(normDest, name);
            if (!move && (File.Exists(targetPath) || Directory.Exists(targetPath)))
            {
                targetPath = MakeUniqueCopyPath(normDest, name, isDir);
            }
            else if (move && (File.Exists(targetPath) || Directory.Exists(targetPath)))
            {
                errors.Add($"Skipped '{name}': already exists in destination.");
                skipped++;
                continue;
            }

            try
            {
                if (isDir)
                {
                    if (move)
                    {
                        if (IsSameVolume(src, targetPath))
                        {
                            Directory.Move(src, targetPath);
                        }
                        else
                        {
                            CopyDirectoryRecursive(src, targetPath);
                            Directory.Delete(src, recursive: true);
                        }
                    }
                    else
                    {
                        CopyDirectoryRecursive(src, targetPath);
                    }
                }
                else
                {
                    if (move)
                        File.Move(src, targetPath, overwrite: false);
                    else
                        File.Copy(src, targetPath, overwrite: false);
                }
                ok++;
                transferred.Add(new ExplorerUndoItem(src, targetPath, isDir));
            }
            catch (Exception ex)
            {
                errors.Add($"{name}: {ex.Message}");
            }
        }

        return new TransferSummary(ok, skipped, errors, transferred);
    }

    public static string MakeUniqueCopyPath(string destDir, string name, bool isDir)
    {
        var stem = isDir ? name : Path.GetFileNameWithoutExtension(name);
        var ext = isDir ? "" : Path.GetExtension(name);

        for (int i = 1; i < 1000; i++)
        {
            var suffix = i == 1 ? " - Copy" : $" - Copy ({i})";
            var candidate = Path.Combine(destDir, $"{stem}{suffix}{ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }
        return Path.Combine(destDir, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    public static void CopyDirectoryRecursive(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: false);
        foreach (var sub in Directory.GetDirectories(sourceDir))
            CopyDirectoryRecursive(sub, Path.Combine(destDir, Path.GetFileName(sub)));
    }
}
