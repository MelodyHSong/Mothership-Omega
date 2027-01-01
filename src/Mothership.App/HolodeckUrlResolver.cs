using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mothership.App;

public enum HolodeckMediaKind
{
    YouTube,
    Twitch,
    Vimeo,
    Streamable,
    SoundCloud,
    DirectVideo,
    DirectAudio,
    LocalVideo,
    LocalAudio,
    WebPage,
}

public enum HolodeckLoopMode
{
    Off,
    Track,
    Queue,
}

public sealed class HolodeckMediaItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];
    public required string OriginalUrl { get; init; }
    public string Title { get; set; } = "";
    public HolodeckMediaKind Kind { get; init; }
    public string VideoId { get; init; } = "";
    public string PlaylistId { get; init; } = "";
    public int StartSeconds { get; init; }
    public string EmbedUrl { get; init; } = "";
    public string SourceLabel { get; init; } = "Web";
    public bool IsFavorite { get; set; }
    public DateTime WatchedAtUtc { get; set; } = DateTime.UtcNow;

    public string FormatWatchedAgo()
    {
        if (WatchedAtUtc == default) return "";
        var span = DateTime.UtcNow - WatchedAtUtc;
        if (span.TotalMinutes < 1) return "just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 2) return "yesterday";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return WatchedAtUtc.ToLocalTime().ToString("MMM d");
    }
}

public sealed record HolodeckPlaybackSnapshot(
    bool IsActive,
    bool IsPlaying,
    string Title,
    string SourceLabel,
    bool HasPrev,
    bool HasNext);

/// <summary>
/// VRChat-style link resolver for Møthership Ω Holodeck:
/// Supports YouTube (watch/youtu.be/shorts/live/playlists), Twitch (channels/VODs),
/// Vimeo, Streamable, SoundCloud, direct media URLs (.mp4/.webm/.mp3), local files, and arbitrary web URLs.
/// </summary>
public static partial class HolodeckUrlResolver
{
    public const string PlayerHost = "mothership.holodeck";
    public const string LocalMediaHost = "mothership.localmedia";

    private static readonly HttpClient OEmbedHttp = new() { Timeout = TimeSpan.FromSeconds(4) };

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".webm", ".mkv", ".mov", ".m4v", ".ogv",
    };

    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac",
    };

    public static HolodeckMediaItem? Resolve(string? rawInput)
    {
        if (string.IsNullOrWhiteSpace(rawInput))
            return null;

        var input = rawInput.Trim().Trim('"');

        // 1. Local file path (dragged from Explorer or opened from disk)
        if (File.Exists(input))
        {
            var ext = Path.GetExtension(input);
            var fileName = Path.GetFileName(input);
            var kind = AudioExts.Contains(ext) ? HolodeckMediaKind.LocalAudio : HolodeckMediaKind.LocalVideo;
            return new HolodeckMediaItem
            {
                OriginalUrl = Path.GetFullPath(input),
                Title = Path.GetFileNameWithoutExtension(fileName),
                Kind = kind,
                SourceLabel = kind == HolodeckMediaKind.LocalAudio ? "Local Audio" : "Local Video",
            };
        }

        // Auto-prepend https:// for bare domain URLs like "youtu.be/..." or "twitch.tv/..."
        if (!input.Contains("://", StringComparison.Ordinal))
        {
            if (input.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ||
                input.Contains(".com", StringComparison.OrdinalIgnoreCase) ||
                input.Contains(".tv", StringComparison.OrdinalIgnoreCase) ||
                input.Contains("youtu.be", StringComparison.OrdinalIgnoreCase) ||
                input.Contains(".org", StringComparison.OrdinalIgnoreCase) ||
                input.Contains(".net", StringComparison.OrdinalIgnoreCase))
            {
                input = "https://" + input;
            }
            else
            {
                return null;
            }
        }

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (host.StartsWith("m.", StringComparison.Ordinal)) host = host[2..];

        // 2. YouTube (youtube.com, music.youtube.com, youtu.be)
        if (host is "youtube.com" or "music.youtube.com" or "youtu.be" or "youtube-nocookie.com")
        {
            var (vid, listId, startSec) = ExtractYouTubeIds(uri, host);
            if (!string.IsNullOrEmpty(vid) || !string.IsNullOrEmpty(listId))
            {
                return new HolodeckMediaItem
                {
                    OriginalUrl = uri.AbsoluteUri,
                    Title = !string.IsNullOrEmpty(vid) ? $"YouTube ({vid})" : $"YouTube Playlist",
                    Kind = HolodeckMediaKind.YouTube,
                    VideoId = vid,
                    PlaylistId = listId,
                    StartSeconds = startSec,
                    EmbedUrl = !string.IsNullOrEmpty(vid)
                        ? $"https://www.youtube.com/embed/{vid}?autoplay=1&enablejsapi=1&rel=0"
                        : $"https://www.youtube.com/embed/videoseries?list={listId}&autoplay=1&enablejsapi=1",
                    SourceLabel = host == "music.youtube.com" ? "YT Music" : "YouTube",
                };
            }
        }

        // 3. Twitch (channels & VODs)
        if (host is "twitch.tv" or "go.twitch.tv")
        {
            var segs = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs.Length >= 2 && segs[0].Equals("videos", StringComparison.OrdinalIgnoreCase))
            {
                var vod = segs[1];
                return new HolodeckMediaItem
                {
                    OriginalUrl = uri.AbsoluteUri,
                    Title = $"Twitch VOD #{vod}",
                    Kind = HolodeckMediaKind.Twitch,
                    VideoId = vod,
                    EmbedUrl = $"https://player.twitch.tv/?video={Uri.EscapeDataString(vod)}&parent={PlayerHost}&autoplay=true",
                    SourceLabel = "Twitch",
                };
            }
            if (segs.Length >= 1 && !segs[0].Equals("directory", StringComparison.OrdinalIgnoreCase))
            {
                var ch = segs[0];
                return new HolodeckMediaItem
                {
                    OriginalUrl = uri.AbsoluteUri,
                    Title = $"Twitch — {ch}",
                    Kind = HolodeckMediaKind.Twitch,
                    VideoId = ch,
                    EmbedUrl = $"https://player.twitch.tv/?channel={Uri.EscapeDataString(ch)}&parent={PlayerHost}&autoplay=true",
                    SourceLabel = "Twitch",
                };
            }
        }

        // 4. Vimeo
        if (host == "vimeo.com")
        {
            var m = VimeoIdRegex().Match(uri.AbsolutePath);
            if (m.Success)
            {
                var id = m.Groups[1].Value;
                return new HolodeckMediaItem
                {
                    OriginalUrl = uri.AbsoluteUri,
                    Title = $"Vimeo #{id}",
                    Kind = HolodeckMediaKind.Vimeo,
                    VideoId = id,
                    EmbedUrl = $"https://player.vimeo.com/video/{id}?autoplay=1",
                    SourceLabel = "Vimeo",
                };
            }
        }

        // 5. Streamable
        if (host == "streamable.com")
        {
            var seg = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (!string.IsNullOrEmpty(seg))
            {
                return new HolodeckMediaItem
                {
                    OriginalUrl = uri.AbsoluteUri,
                    Title = $"Streamable ({seg})",
                    Kind = HolodeckMediaKind.Streamable,
                    VideoId = seg,
                    EmbedUrl = $"https://streamable.com/e/{Uri.EscapeDataString(seg)}?autoplay=1",
                    SourceLabel = "Streamable",
                };
            }
        }

        // 6. SoundCloud
        if (host == "soundcloud.com")
        {
            return new HolodeckMediaItem
            {
                OriginalUrl = uri.AbsoluteUri,
                Title = $"SoundCloud — {uri.AbsolutePath.Trim('/')}",
                Kind = HolodeckMediaKind.SoundCloud,
                EmbedUrl = $"https://w.soundcloud.com/player/?url={Uri.EscapeDataString(uri.AbsoluteUri)}&color=%235ED6C6&auto_play=true&visual=true",
                SourceLabel = "SoundCloud",
            };
        }

        // 7. Direct Video / Audio URL
        var urlExt = Path.GetExtension(uri.AbsolutePath);
        if (VideoExts.Contains(urlExt))
        {
            var leaf = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri.AbsolutePath));
            return new HolodeckMediaItem
            {
                OriginalUrl = uri.AbsoluteUri,
                Title = string.IsNullOrWhiteSpace(leaf) ? host : leaf,
                Kind = HolodeckMediaKind.DirectVideo,
                EmbedUrl = uri.AbsoluteUri,
                SourceLabel = "Direct Video",
            };
        }
        if (AudioExts.Contains(urlExt))
        {
            var leaf = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(uri.AbsolutePath));
            return new HolodeckMediaItem
            {
                OriginalUrl = uri.AbsoluteUri,
                Title = string.IsNullOrWhiteSpace(leaf) ? host : leaf,
                Kind = HolodeckMediaKind.DirectAudio,
                EmbedUrl = uri.AbsoluteUri,
                SourceLabel = "Direct Audio",
            };
        }

        // 8. Arbitrary web URL (direct page mode)
        return new HolodeckMediaItem
        {
            OriginalUrl = uri.AbsoluteUri,
            Title = host,
            Kind = HolodeckMediaKind.WebPage,
            EmbedUrl = uri.AbsoluteUri,
            SourceLabel = host,
        };
    }

    public static async Task<string?> TryFetchFriendlyTitleAsync(HolodeckMediaItem item, CancellationToken ct = default)
    {
        if (item.Kind is not (HolodeckMediaKind.YouTube or HolodeckMediaKind.Vimeo or HolodeckMediaKind.SoundCloud))
            return null;

        try
        {
            var oembedUrl = item.Kind switch
            {
                HolodeckMediaKind.YouTube => $"https://www.youtube.com/oembed?url={Uri.EscapeDataString(item.OriginalUrl)}&format=json",
                HolodeckMediaKind.Vimeo => $"https://vimeo.com/api/oembed.json?url={Uri.EscapeDataString(item.OriginalUrl)}",
                HolodeckMediaKind.SoundCloud => $"https://soundcloud.com/oembed?format=json&url={Uri.EscapeDataString(item.OriginalUrl)}",
                _ => null,
            };
            if (oembedUrl is null) return null;

            using var resp = await OEmbedHttp.GetAsync(oembedUrl, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("title", out var tEl))
            {
                var title = tEl.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(title))
                    return title;
            }
        }
        catch { }

        return null;
    }

    private static (string VideoId, string PlaylistId, int StartSeconds) ExtractYouTubeIds(Uri uri, string host)
    {
        var query = ParseQuery(uri.Query);
        query.TryGetValue("list", out var listId);
        int startSec = ParseTimeParam(query.TryGetValue("t", out var tVal) ? tVal : (query.TryGetValue("start", out var sVal) ? sVal : null));

        if (host == "youtu.be")
        {
            var id = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return (SanitizeId(id), SanitizeId(listId ?? ""), startSec);
        }

        var path = uri.AbsolutePath.Trim('/');
        if (query.TryGetValue("v", out var qv) && !string.IsNullOrWhiteSpace(qv))
            return (SanitizeId(qv), SanitizeId(listId ?? ""), startSec);

        var segs = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segs.Length >= 2 && segs[0] is "shorts" or "live" or "embed" or "v")
            return (SanitizeId(segs[1]), SanitizeId(listId ?? ""), startSec);

        return ("", SanitizeId(listId ?? ""), startSec);
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var trimmed = query.TrimStart('?');
        if (string.IsNullOrEmpty(trimmed)) return map;
        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            var k = Uri.UnescapeDataString(pair[..eq]);
            var v = Uri.UnescapeDataString(pair[(eq + 1)..]);
            map[k] = v;
        }
        return map;
    }

    private static int ParseTimeParam(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        if (int.TryParse(raw.TrimEnd('s', 'S'), out var plain)) return Math.Max(0, plain);

        int total = 0;
        var m = TimeStampRegex().Match(raw);
        if (m.Success)
        {
            if (int.TryParse(m.Groups["h"].Value, out var h)) total += h * 3600;
            if (int.TryParse(m.Groups["m"].Value, out var min)) total += min * 60;
            if (int.TryParse(m.Groups["s"].Value, out var s)) total += s;
        }
        return total;
    }

    private static string SanitizeId(string s) =>
        Regex.Replace(s.Trim(), @"[^A-Za-z0-9_\-]", "");

    [GeneratedRegex(@"^/(?:video/|channels/[^/]+/|groups/[^/]+/videos/)?(\d+)")]
    private static partial Regex VimeoIdRegex();

    [GeneratedRegex(@"(?:(?<h>\d+)h)?(?:(?<m>\d+)m)?(?:(?<s>\d+)s)?", RegexOptions.IgnoreCase)]
    private static partial Regex TimeStampRegex();
}
