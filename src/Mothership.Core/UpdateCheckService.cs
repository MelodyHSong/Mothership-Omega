using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace Mothership.Core;

public sealed record UpdateCheckResult(
    bool CheckedSuccessfully,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseUrl,
    string Message);

/// <summary>
/// Quiet, zero-nag GitHub Releases update checker for Møthership Ω.
/// Gracefully handles offline mode and private repositories.
/// </summary>
public static class UpdateCheckService
{
    public const string DefaultRepoSlug = "MelodyHSong/Mothership-Omega";
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MothershipOmega/1.3");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string GetCurrentVersionString()
    {
        var ver = Assembly.GetEntryAssembly()?.GetName().Version;
        if (ver is null) return "1.3.0";
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    public static async Task<UpdateCheckResult> CheckLatestAsync(string repoSlug = DefaultRepoSlug, CancellationToken ct = default)
    {
        var currentStr = GetCurrentVersionString();
        var fallbackUrl = $"https://github.com/{repoSlug}/releases";

        try
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{repoSlug}/releases/latest", ct);
            if (!resp.IsSuccessStatusCode)
            {
                var statusNote = (int)resp.StatusCode == 404
                    ? $"v{currentStr} active (private or unpublished release channel)"
                    : $"v{currentStr} active (GitHub returned HTTP {(int)resp.StatusCode})";
                return new UpdateCheckResult(false, false, currentStr, currentStr, fallbackUrl, statusNote);
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "").Trim() : "";
            var htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? fallbackUrl) : fallbackUrl;
            var cleanLatest = tag.TrimStart('v', 'V').Trim();

            if (Version.TryParse(NormalizeVer(currentStr), out var curV) &&
                Version.TryParse(NormalizeVer(cleanLatest), out var latV) &&
                latV > curV)
            {
                return new UpdateCheckResult(
                    CheckedSuccessfully: true,
                    UpdateAvailable: true,
                    CurrentVersion: currentStr,
                    LatestVersion: cleanLatest,
                    ReleaseUrl: htmlUrl,
                    Message: $"✦ Update available: v{cleanLatest} (you have v{currentStr})");
            }

            return new UpdateCheckResult(
                CheckedSuccessfully: true,
                UpdateAvailable: false,
                CurrentVersion: currentStr,
                LatestVersion: string.IsNullOrWhiteSpace(cleanLatest) ? currentStr : cleanLatest,
                ReleaseUrl: htmlUrl,
                Message: $"✓ Up to date (v{currentStr})");
        }
        catch
        {
            return new UpdateCheckResult(false, false, currentStr, currentStr, fallbackUrl, $"v{currentStr} active (offline — unable to reach GitHub)");
        }
    }

    private static string NormalizeVer(string s)
    {
        var dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        var parts = s.Split('.');
        return parts.Length == 2 ? $"{s}.0" : s;
    }
}
