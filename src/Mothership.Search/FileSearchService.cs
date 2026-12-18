using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Mothership.Core;

namespace Mothership.Search;

public sealed record FileSearchHit(string Name, string FullPath, string ParentDir, bool IsDirectory, string Source);

/// <summary>
/// Instant file search engine: integrates with Voidtools Everything (via Everything64.dll SDK or es.exe)
/// when installed &amp; running, with a fast non-blocking native C# background index as automatic fallback.
/// </summary>
public sealed class FileSearchService
{
    private static readonly HashSet<string> SkipDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "node_modules", "bin", "obj", ".vs", ".venv", "venv", "__pycache__", ".pytest_cache", "packages",
    };

    private readonly Lock _sync = new();
    private List<FileSearchHit> _localIndex = [];
    private string? _esExePath;
    private bool _everythingDllAvailable;

    public string ActiveBackend => _everythingDllAvailable
        ? "Everything SDK"
        : (_esExePath is not null ? "Everything CLI" : $"Local Index ({IndexedCount} files)");

    public int IndexedCount
    {
        get { lock (_sync) return _localIndex.Count; }
    }

    public FileSearchService()
    {
        DetectEverything();
    }

    private void DetectEverything()
    {
        // 1. Check if Everything64.dll SDK is available next to app or in Everything install folder
        var dllCandidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Everything64.dll"),
            Path.Combine(MothershipPaths.Root, "Everything64.dll"),
            @"C:\Program Files\Everything\Everything64.dll",
            @"C:\Program Files\Everything 1.5a\Everything64.dll",
        };
        foreach (var dll in dllCandidates)
        {
            if (File.Exists(dll) && NativeLibrary.TryLoad(dll, out _))
            {
                _everythingDllAvailable = true;
                break;
            }
        }

        // 2. Check if es.exe (Everything CLI) is available
        var esCandidates = new List<string>
        {
            @"C:\Program Files\Everything\es.exe",
            @"C:\Program Files\Everything 1.5a\es.exe",
        };
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var d in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            esCandidates.Add(Path.Combine(d, "es.exe"));

        _esExePath = esCandidates.FirstOrDefault(File.Exists);
    }

    public Task WarmupIndexAsync(int maxEntries = 20000, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Docked workspaces & Mothership home
            roots.Add(MothershipPaths.Root);
            foreach (var p in WorkspaceDataLoader.LoadDockedProjects())
            {
                if (Directory.Exists(p.Path))
                    roots.Add(p.Path);
            }

            // Parent "Codebase" folder if present
            var appsDir = Directory.GetParent(MothershipPaths.Root);
            var codebaseDir = appsDir?.Parent;
            if (codebaseDir is not null && codebaseDir.Exists)
                roots.Add(codebaseDir.FullName);

            // Standard user folders
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var d in new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(user, "Downloads"),
            })
            {
                if (Directory.Exists(d))
                    roots.Add(d);
            }

            // Deduplicate nested roots (keep outermost root so we don't index twice)
            var prunedRoots = roots
                .OrderBy(r => r.Length)
                .Aggregate(new List<string>(), (acc, r) =>
                {
                    if (!acc.Any(existing => r.StartsWith(existing.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
                        acc.Add(r);
                    return acc;
                });

            var hits = new List<FileSearchHit>(4096);
            var opts = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                ReturnSpecialDirectories = false,
                AttributesToSkip = FileAttributes.System | FileAttributes.Hidden,
            };

            var stack = new Stack<(string Dir, int Depth)>();
            foreach (var r in prunedRoots)
                stack.Push((r, 0));

            while (stack.Count > 0 && hits.Count < maxEntries && !ct.IsCancellationRequested)
            {
                var (dir, depth) = stack.Pop();
                if (depth > 6) continue;

                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(dir, "*", opts))
                    {
                        var name = Path.GetFileName(sub);
                        if (SkipDirs.Contains(name)) continue;
                        hits.Add(new FileSearchHit(name, sub, dir, IsDirectory: true, Source: "LocalIndex"));
                        if (hits.Count >= maxEntries) break;
                        stack.Push((sub, depth + 1));
                    }

                    foreach (var file in Directory.EnumerateFiles(dir, "*", opts))
                    {
                        var name = Path.GetFileName(file);
                        hits.Add(new FileSearchHit(name, file, dir, IsDirectory: false, Source: "LocalIndex"));
                        if (hits.Count >= maxEntries) break;
                    }
                }
                catch { }
            }

            lock (_sync)
                _localIndex = hits;
        }, ct);
    }

    public List<FileSearchHit> Search(string query, int limit = 12)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
            return [];

        // Try Everything CLI first if available and running
        if (_esExePath is not null)
        {
            var evHits = TryQueryEverythingCli(query.Trim(), limit);
            if (evHits is { Count: > 0 })
                return evHits;
        }

        // Fast in-memory fuzzy match against local index
        List<FileSearchHit> snapshot;
        lock (_sync)
            snapshot = _localIndex;

        if (snapshot.Count == 0)
            return [];

        var scored = new List<(FileSearchHit Hit, double Score)>();
        foreach (var item in snapshot)
        {
            var s = FuzzyMatcher.Score(query, item.Name);
            if (s > 15.0)
                scored.Add((item, s));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Hit.Name.Length)
            .Take(limit)
            .Select(x => x.Hit)
            .ToList();
    }

    private List<FileSearchHit>? TryQueryEverythingCli(string query, int limit)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _esExePath!,
                Arguments = $"-n {limit} \"{query.Replace("\"", "")}\"",
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            if (!proc.WaitForExit(350))
            {
                try { proc.Kill(); } catch { }
                return null;
            }
            if (proc.ExitCode != 0) return null;

            var results = new List<FileSearchHit>();
            while (!proc.StandardOutput.EndOfStream)
            {
                var line = proc.StandardOutput.ReadLine()?.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                var isDir = Directory.Exists(line);
                results.Add(new FileSearchHit(
                    Path.GetFileName(line),
                    line,
                    Path.GetDirectoryName(line) ?? "",
                    isDir,
                    "Everything"));
            }
            return results;
        }
        catch
        {
            return null;
        }
    }
}
