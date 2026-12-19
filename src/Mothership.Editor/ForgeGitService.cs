using System.Diagnostics;
using System.IO;
using System.Text;

namespace Mothership.Editor;

public sealed record GitChangedFile(
    string RelativePath,
    string FullPath,
    string IndexStatus,
    string WorkTreeStatus)
{
    public bool IsStaged => IndexStatus is not (" " or "?" or "");
    public bool IsUntracked => IndexStatus == "?" && WorkTreeStatus == "?";
    public string Badge => IsUntracked ? "?" : (WorkTreeStatus != " " ? WorkTreeStatus : IndexStatus);
    public string FileName => Path.GetFileName(RelativePath);
    public string FolderHint => Path.GetDirectoryName(RelativePath)?.Replace('\\', '/') ?? "";
}

public sealed record GitCommitInfo(
    string ShortHash,
    string Subject,
    string RelativeDate);

public sealed record GitRepoSnapshot(
    bool IsGitRepo,
    string RepoRoot,
    string BranchName,
    List<string> LocalBranches,
    int StashCount,
    List<GitChangedFile> ChangedFiles,
    Dictionary<string, string> BadgeByFullPath,
    List<GitCommitInfo> RecentCommits);

public sealed record WorkspaceFileItem(
    string FileName,
    string RelativePath,
    string FullPath);

/// <summary>
/// Non-blocking Git CLI bridge for Forge's live Git viewer, status badges,
/// unified diffs, commit history inspection, and quick stage/commit actions.
/// </summary>
public static class ForgeGitService
{
    public static async Task<GitRepoSnapshot> GetRepoSnapshotAsync(string folderPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return EmptySnapshot();

        var rootRes = await RunGitAsync(folderPath, "rev-parse --show-toplevel", ct);
        if (!rootRes.Success || string.IsNullOrWhiteSpace(rootRes.StdOut))
            return EmptySnapshot();

        var repoRoot = rootRes.StdOut.Trim().Replace('/', '\\');
        var branchRes = await RunGitAsync(repoRoot, "rev-parse --abbrev-ref HEAD", ct);
        var branch = branchRes.Success && !string.IsNullOrWhiteSpace(branchRes.StdOut)
            ? branchRes.StdOut.Trim()
            : "HEAD";

        var statusRes = await RunGitAsync(repoRoot, "status --porcelain=v1 -uall", ct);
        var changed = new List<GitChangedFile>();
        var badges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (statusRes.Success && !string.IsNullOrEmpty(statusRes.StdOut))
        {
            foreach (var rawLine in statusRes.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (rawLine.Length < 4) continue;
                var idx = rawLine[0].ToString();
                var wt = rawLine[1].ToString();
                var rel = rawLine[3..].Trim();

                // Handle renames ("old -> new") and quoted paths
                if (rel.Contains(" -> ", StringComparison.Ordinal))
                    rel = rel[(rel.IndexOf(" -> ", StringComparison.Ordinal) + 4)..];
                rel = rel.Trim('"').Replace('/', '\\');

                var full = Path.GetFullPath(Path.Combine(repoRoot, rel));
                var item = new GitChangedFile(rel, full, idx, wt);
                changed.Add(item);
                badges[full] = item.Badge;
            }
        }

        var logRes = await RunGitAsync(repoRoot, "log -n 15 --pretty=format:%h|%s|%ar", ct);
        var commits = new List<GitCommitInfo>();
        if (logRes.Success && !string.IsNullOrEmpty(logRes.StdOut))
        {
            foreach (var line in logRes.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split('|');
                if (parts.Length >= 3)
                    commits.Add(new GitCommitInfo(parts[0], parts[1], parts[2]));
            }
        }

        var branchesRes = await RunGitAsync(repoRoot, "branch --format=%(refname:short)", ct);
        var localBranches = new List<string>();
        if (branchesRes.Success && !string.IsNullOrWhiteSpace(branchesRes.StdOut))
        {
            foreach (var b in branchesRes.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = b.Trim();
                if (!string.IsNullOrEmpty(trimmed) && !localBranches.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                    localBranches.Add(trimmed);
            }
        }
        if (!string.IsNullOrWhiteSpace(branch) && !localBranches.Contains(branch, StringComparer.OrdinalIgnoreCase))
            localBranches.Insert(0, branch);

        var stashRes = await RunGitAsync(repoRoot, "stash list", ct);
        int stashCount = stashRes.Success && !string.IsNullOrWhiteSpace(stashRes.StdOut)
            ? stashRes.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Length
            : 0;

        return new GitRepoSnapshot(true, repoRoot, branch, localBranches, stashCount, changed, badges, commits);
    }

    public static async Task<string> GetFileDiffAsync(string repoRoot, string fullPath, bool isUntracked = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(repoRoot) || string.IsNullOrWhiteSpace(fullPath))
            return "No diff available.";

        if (isUntracked && File.Exists(fullPath))
        {
            try
            {
                var info = new FileInfo(fullPath);
                if (info.Length > 512 * 1024)
                    return $"+++ Untracked file ({info.Length / 1024:N0} KB — too large for inline diff preview)";
                var lines = await File.ReadAllLinesAsync(fullPath, ct);
                var sb = new StringBuilder();
                sb.AppendLine($"diff --git a/{Path.GetFileName(fullPath)} b/{Path.GetFileName(fullPath)}");
                sb.AppendLine("new file (untracked)");
                sb.AppendLine($"@@ -0,0 +1,{lines.Length} @@");
                foreach (var l in lines.Take(500))
                    sb.Append('+').AppendLine(l);
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"Could not preview untracked file: {ex.Message}";
            }
        }

        var rel = Path.GetRelativePath(repoRoot, fullPath).Replace('\\', '/');
        var unstaged = await RunGitAsync(repoRoot, $"diff -- \"{rel}\"", ct);
        var staged = await RunGitAsync(repoRoot, $"diff --cached -- \"{rel}\"", ct);

        var combined = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(staged.StdOut))
        {
            combined.AppendLine("# ── STAGED CHANGES ────────────────────────────────────────");
            combined.AppendLine(staged.StdOut.TrimEnd());
        }
        if (!string.IsNullOrWhiteSpace(unstaged.StdOut))
        {
            if (combined.Length > 0) combined.AppendLine();
            combined.AppendLine("# ── WORKING TREE CHANGES ──────────────────────────────────");
            combined.AppendLine(unstaged.StdOut.TrimEnd());
        }

        return combined.Length > 0
            ? combined.ToString()
            : $"No working-tree or staged diff for '{rel}' (clean against HEAD).";
    }

    public static async Task<string> GetCommitPatchAsync(string repoRoot, string shortHash, CancellationToken ct = default)
    {
        var res = await RunGitAsync(repoRoot, $"show --stat --patch --max-count=1 {shortHash}", ct);
        if (!res.Success) return $"Could not load commit {shortHash}: {res.StdErr}";
        var txt = res.StdOut;
        return txt.Length > 80_000 ? txt[..80_000] + "\n\n... [diff truncated at 80 KB] ..." : txt;
    }

    public static Task<(bool Success, string StdOut, string StdErr)> StageFileAsync(string repoRoot, string relativePath) =>
        RunGitAsync(repoRoot, $"add -- \"{relativePath.Replace('\\', '/')}\"");

    public static Task<(bool Success, string StdOut, string StdErr)> UnstageFileAsync(string repoRoot, string relativePath) =>
        RunGitAsync(repoRoot, $"reset HEAD -- \"{relativePath.Replace('\\', '/')}\"");

    public static Task<(bool Success, string StdOut, string StdErr)> StageAllAsync(string repoRoot) =>
        RunGitAsync(repoRoot, "add -A");

    public static Task<(bool Success, string StdOut, string StdErr)> CommitAsync(string repoRoot, string message)
    {
        var escaped = message.Replace("\"", "\\\"");
        return RunGitAsync(repoRoot, $"commit -m \"{escaped}\"");
    }

    public static Task<(bool Success, string StdOut, string StdErr)> CheckoutBranchAsync(string repoRoot, string branchName)
    {
        var safe = branchName.Trim().Replace("\"", "");
        return RunGitAsync(repoRoot, $"checkout \"{safe}\"");
    }

    public static Task<(bool Success, string StdOut, string StdErr)> CreateBranchAsync(string repoRoot, string branchName)
    {
        var safe = branchName.Trim().Replace("\"", "");
        return RunGitAsync(repoRoot, $"checkout -b \"{safe}\"");
    }

    public static Task<(bool Success, string StdOut, string StdErr)> PullAsync(string repoRoot) =>
        RunGitAsync(repoRoot, "pull --ff-only");

    public static Task<(bool Success, string StdOut, string StdErr)> PushAsync(string repoRoot) =>
        RunGitAsync(repoRoot, "push");

    public static Task<(bool Success, string StdOut, string StdErr)> StashPushAsync(string repoRoot, string? message = null)
    {
        if (string.IsNullOrWhiteSpace(message))
            return RunGitAsync(repoRoot, "stash push -u");
        var escaped = message.Trim().Replace("\"", "\\\"");
        return RunGitAsync(repoRoot, $"stash push -u -m \"{escaped}\"");
    }

    public static Task<(bool Success, string StdOut, string StdErr)> StashPopAsync(string repoRoot) =>
        RunGitAsync(repoRoot, "stash pop");

    public static Task<List<WorkspaceFileItem>> CollectWorkspaceFilesAsync(
        string rootDir,
        bool includeHidden = false,
        int maxFiles = 3000,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var results = new List<WorkspaceFileItem>();
            if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
                return results;

            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".git", "bin", "obj", "node_modules", "__pycache__", ".vs", "dist", "build", ".venv", "venv"
            };

            var stack = new Stack<string>();
            stack.Push(Path.GetFullPath(rootDir));

            while (stack.Count > 0 && results.Count < maxFiles && !ct.IsCancellationRequested)
            {
                var dir = stack.Pop();
                IEnumerable<string> subDirs;
                IEnumerable<string> files;
                try
                {
                    subDirs = Directory.EnumerateDirectories(dir);
                    files = Directory.EnumerateFiles(dir);
                }
                catch
                {
                    continue;
                }

                foreach (var f in files)
                {
                    if (results.Count >= maxFiles) break;
                    var name = Path.GetFileName(f);
                    if (!includeHidden && name.StartsWith('.')) continue;
                    var rel = Path.GetRelativePath(rootDir, f).Replace('\\', '/');
                    results.Add(new WorkspaceFileItem(name, rel, f));
                }

                foreach (var sub in subDirs)
                {
                    var name = Path.GetFileName(sub);
                    if (!includeHidden && (skip.Contains(name) || name.StartsWith('.')))
                        continue;
                    stack.Push(sub);
                }
            }

            return results;
        }, ct);
    }

    private static GitRepoSnapshot EmptySnapshot() =>
        new(false, "", "", [], 0, [], new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), []);

    private static async Task<(bool Success, string StdOut, string StdErr)> RunGitAsync(
        string workingDirectory,
        string arguments,
        CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, "", "git executable not found.");

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode == 0, await stdoutTask, await stderrTask);
        }
        catch (Exception ex)
        {
            return (false, "", ex.Message);
        }
    }
}
