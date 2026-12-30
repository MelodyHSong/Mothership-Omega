using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Mothership.Core;

public sealed record UpdateCheckResult(
    bool CheckedSuccessfully,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string Message,
    string? InstallerDownloadUrl = null,
    string? InstallerFileName = null,
    long InstallerSizeBytes = 0,
    string? PortableDownloadUrl = null,
    string? ReleaseNotes = null);

public sealed record UpdateDownloadProgress(long BytesDownloaded, long TotalBytes)
{
    public double Percent => TotalBytes > 0 ? Math.Clamp(BytesDownloaded * 100.0 / TotalBytes, 0, 100) : 0;
}

/// <summary>
/// Quiet GitHub Releases update checker, streaming installer downloader, and safe self-updater for Møthership Ω.
/// Gracefully handles offline mode, private repositories, installed upgrades, and portable builds.
/// </summary>
public static class UpdateCheckService
{
    public const string DefaultRepoSlug = "MelodyHSong/Mothership-Omega";
    private static readonly HttpClient ApiHttp = CreateClient(TimeSpan.FromSeconds(7));
    private static readonly HttpClient DownloadHttp = CreateClient(TimeSpan.FromMinutes(10));

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var c = new HttpClient { Timeout = timeout };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MothershipOmega-Updater/1.4");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string GetCurrentVersionString()
    {
        var ver = Assembly.GetEntryAssembly()?.GetName().Version;
        if (ver is null) return "1.3.0";
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    public static bool IsInstalledBuild()
    {
        try
        {
            var baseDir = AppContext.BaseDirectory;
            return File.Exists(Path.Combine(baseDir, "unins000.exe"));
        }
        catch
        {
            return false;
        }
    }

    public static async Task<UpdateCheckResult> CheckLatestAsync(string repoSlug = DefaultRepoSlug, CancellationToken ct = default)
    {
        var currentStr = GetCurrentVersionString();
        var fallbackUrl = $"https://github.com/{repoSlug}/releases";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repoSlug}/releases/latest");
            AttachOptionalAuthToken(req);

            using var resp = await ApiHttp.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var statusNote = (int)resp.StatusCode == 404
                    ? $"v{currentStr} active (private or unpublished release channel)"
                    : $"v{currentStr} active (GitHub returned HTTP {(int)resp.StatusCode})";
                return new UpdateCheckResult(false, false, currentStr, currentStr, fallbackUrl, statusNote);
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseReleaseJson(json, currentStr, fallbackUrl);
        }
        catch
        {
            return new UpdateCheckResult(false, false, currentStr, currentStr, fallbackUrl, $"v{currentStr} active (offline — unable to reach GitHub)");
        }
    }

    public static UpdateCheckResult ParseReleaseJson(string json, string currentVersion, string fallbackUrl)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "").Trim() : "";
        var htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? fallbackUrl) : fallbackUrl;
        var cleanLatest = tag.TrimStart('v', 'V').Trim();
        var notes = root.TryGetProperty("body", out var bodyEl) ? SummarizeReleaseNotes(bodyEl.GetString()) : null;

        string? installerUrl = null;
        string? installerName = null;
        long installerSize = 0;
        string? portableUrl = null;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                var dlUrl = asset.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? "") : "";
                var size = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out var sz) ? sz : 0L;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl)) continue;

                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    installerUrl = dlUrl;
                    installerName = name;
                    installerSize = size;
                }
                else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                         name.Contains("Portable", StringComparison.OrdinalIgnoreCase))
                {
                    portableUrl = dlUrl;
                }
            }
        }

        if (Version.TryParse(NormalizeVer(currentVersion), out var curV) &&
            Version.TryParse(NormalizeVer(cleanLatest), out var latV) &&
            latV > curV)
        {
            return new UpdateCheckResult(
                CheckedSuccessfully: true,
                UpdateAvailable: true,
                CurrentVersion: currentVersion,
                LatestVersion: cleanLatest,
                ReleaseUrl: htmlUrl,
                Message: $"✦ Update available: v{cleanLatest} (you have v{currentVersion})",
                InstallerDownloadUrl: installerUrl,
                InstallerFileName: installerName,
                InstallerSizeBytes: installerSize,
                PortableDownloadUrl: portableUrl,
                ReleaseNotes: notes);
        }

        return new UpdateCheckResult(
            CheckedSuccessfully: true,
            UpdateAvailable: false,
            CurrentVersion: currentVersion,
            LatestVersion: string.IsNullOrWhiteSpace(cleanLatest) ? currentVersion : cleanLatest,
            ReleaseUrl: htmlUrl,
            Message: $"✓ Up to date (v{currentVersion})",
            InstallerDownloadUrl: installerUrl,
            InstallerFileName: installerName,
            InstallerSizeBytes: installerSize,
            PortableDownloadUrl: portableUrl,
            ReleaseNotes: notes);
    }

    /// <summary>
    /// Streams the Windows installer .exe to %TEMP%\MothershipOmega-Updates\ with real progress and atomic rename.
    /// </summary>
    public static async Task<string> DownloadInstallerAsync(
        UpdateCheckResult update,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.InstallerDownloadUrl))
            throw new InvalidOperationException("No Windows installer asset was found on this release.");

        var updatesDir = Path.Combine(Path.GetTempPath(), "MothershipOmega-Updates");
        Directory.CreateDirectory(updatesDir);

        var safeFileName = string.IsNullOrWhiteSpace(update.InstallerFileName)
            ? $"MothershipOmega-Setup-v{update.LatestVersion}.exe"
            : Path.GetFileName(update.InstallerFileName);

        var finalPath = Path.Combine(updatesDir, safeFileName);
        var partPath = finalPath + ".part";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, update.InstallerDownloadUrl);
            AttachOptionalAuthToken(req);

            using var resp = await DownloadHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long total = resp.Content.Headers.ContentLength ?? update.InstallerSizeBytes;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using (var dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long downloaded = 0;
                long lastReported = 0;
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    downloaded += read;
                    if (downloaded - lastReported >= 65536 || downloaded == total)
                    {
                        lastReported = downloaded;
                        progress?.Report(new UpdateDownloadProgress(downloaded, total));
                    }
                }
                progress?.Report(new UpdateDownloadProgress(downloaded, Math.Max(total, downloaded)));
            }

            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(partPath, finalPath);
            return finalPath;
        }
        catch
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Launches the downloaded Inno Setup installer to cleanly upgrade Møthership Ω and automatically relaunch it
    /// once installation completes. Caller should close the app immediately after this returns true.
    /// </summary>
    public static bool LaunchSelfUpdater(string installerExePath, bool silentUpgradeIfInstalled = true)
    {
        if (string.IsNullOrWhiteSpace(installerExePath) || !File.Exists(installerExePath))
            return false;

        bool isInstalled = IsInstalledBuild();
        var currentExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "MothershipCommandDeck.exe");

        if (isInstalled && silentUpgradeIfInstalled)
        {
            // Write a tiny pure-ASCII handoff script that waits for our PID to exit, runs Inno Setup silently
            // (preserving install path, tasks, and all %LOCALAPPDATA%\MothershipOmega user data), and relaunches!
            var updatesDir = Path.GetDirectoryName(installerExePath) ?? Path.GetTempPath();
            var cmdPath = Path.Combine(updatesDir, "apply-update.cmd");
            int pid = Environment.ProcessId;

            var script = $"""
                @echo off
                setlocal
                :waitloop
                tasklist /FI "PID eq {pid}" 2>nul | find /I "{pid}" >nul
                if %ERRORLEVEL%==0 (
                    timeout /t 1 /nobreak >nul
                    goto waitloop
                )
                "{installerExePath}" /SP- /SILENT /CLOSEAPPLICATIONS /SUPPRESSMSGBOXES /NORESTART
                if exist "{currentExe}" (
                    start "" "{currentExe}"
                )
                del /f /q "%~f0" >nul 2>&1
                """;

            File.WriteAllText(cmdPath, script.Replace("\r\n", "\n").Replace("\n", "\r\n"), Encoding.ASCII);

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{cmdPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }

        // Portable or non-installed build: launch the Setup wizard interactively so the user can choose install folder
        Process.Start(new ProcessStartInfo
        {
            FileName = installerExePath,
            UseShellExecute = true,
        });
        return true;
    }

    private static void AttachOptionalAuthToken(HttpRequestMessage req)
    {
        var token = Environment.GetEnvironmentVariable("MOTHERSHIP_GITHUB_TOKEN")
                 ?? Environment.GetEnvironmentVariable("GH_TOKEN");
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.Trim());
    }

    private static string? SummarizeReleaseNotes(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return null;
        var lines = rawBody
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim().TrimStart('#', '-', '*', ' '))
            .Where(l => l.Length > 4)
            .Take(2)
            .ToArray();
        if (lines.Length == 0) return null;
        var joined = string.Join("  •  ", lines);
        return joined.Length > 150 ? joined[..147] + "..." : joined;
    }

    private static string NormalizeVer(string s)
    {
        var dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        var parts = s.Split('.');
        return parts.Length == 2 ? $"{s}.0" : s;
    }
}
