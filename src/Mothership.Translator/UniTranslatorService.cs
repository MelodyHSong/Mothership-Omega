using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mothership.Translator;

public sealed class TranslationPreviewItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _proposedBaseName = "";
    private string _status = "Ready";

    public bool IsDirectory { get; init; }
    public string TypeGlyph => IsDirectory ? "📁" : "📄";
    public required string ParentDirectory { get; init; }
    public required string FullPath { get; init; }
    public required string OriginalName { get; init; }
    public required string OriginalBaseName { get; init; }
    public required string Extension { get; init; }
    public required string DetectedCode { get; init; }
    public required string DetectedLabel { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public string ProposedBaseName
    {
        get => _proposedBaseName;
        set
        {
            var sanitized = UniTranslatorService.SanitizeBaseName(value);
            if (_proposedBaseName != sanitized)
            {
                _proposedBaseName = sanitized;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ProposedFullName));
            }
        }
    }

    public string ProposedFullName => IsDirectory ? _proposedBaseName : $"{_proposedBaseName}{Extension}";

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? prop = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
}

public sealed record RenameRecord(string OldFullPath, string NewFullPath, bool IsDirectory);

public sealed record TranslationBatchResult(int Renamed, int Skipped, int Conflicts, int Errors, List<RenameRecord> Applied);

public sealed record LanguageOption(string Code, string Name)
{
    public override string ToString() => Code == "auto" ? Name : $"{Name} ({Code})";
}

public sealed record TextTranslationResult(
    string TranslatedText,
    string DetectedCode,
    string DetectedLabel,
    string Romanization,
    string ProviderUsed,
    double ElapsedMs);

/// <summary>
/// Native .NET 10 port of Melody's UniTranslator with Unicode script heuristics,
/// batched Google Translate with automatic HTTP 429 circuit-breaker, automatic MyMemory API fallback,
/// filename sanitization, Dry-Run preview, conflict checking, and 1-click batch undo.
/// </summary>
public static class UniTranslatorService
{
    private static readonly HttpClient Http = CreateClient();
    private static DateTime _googleCooldownUntilUtc = DateTime.MinValue;

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static readonly IReadOnlyList<LanguageOption> SupportedLanguages =
    [
        new("auto", "Auto-Detect"),
        new("en", "English"),
        new("ja", "Japanese"),
        new("es", "Spanish"),
        new("zh-CN", "Chinese (Simplified)"),
        new("zh-TW", "Chinese (Traditional)"),
        new("ko", "Korean"),
        new("fr", "French"),
        new("de", "German"),
        new("pt", "Portuguese"),
        new("it", "Italian"),
        new("ru", "Russian"),
        new("ar", "Arabic"),
        new("hi", "Hindi"),
        new("th", "Thai"),
        new("vi", "Vietnamese"),
        new("nl", "Dutch"),
        new("pl", "Polish"),
        new("tr", "Turkish"),
        new("sv", "Swedish"),
        new("uk", "Ukrainian"),
        new("el", "Greek"),
    ];

    private static readonly Dictionary<string, string> LangLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ja"] = "Japanese",
        ["zh-cn"] = "Chinese (Simplified)",
        ["zh-tw"] = "Chinese (Traditional)",
        ["zh"] = "Chinese",
        ["ko"] = "Korean",
        ["es"] = "Spanish",
        ["de"] = "German",
        ["fr"] = "French",
        ["ru"] = "Russian",
        ["it"] = "Italian",
        ["pt"] = "Portuguese",
        ["nl"] = "Dutch",
        ["pl"] = "Polish",
        ["ar"] = "Arabic",
        ["th"] = "Thai",
        ["hi"] = "Hindi",
        ["vi"] = "Vietnamese",
        ["tr"] = "Turkish",
        ["sv"] = "Swedish",
        ["uk"] = "Ukrainian",
        ["el"] = "Greek",
        ["en"] = "English",
        ["auto"] = "Auto",
    };

    private static readonly Dictionary<string, string> FilterNameToIso = new(StringComparer.OrdinalIgnoreCase)
    {
        ["japanese"] = "ja",
        ["chinese"] = "zh-CN",
        ["korean"] = "ko",
        ["spanish"] = "es",
        ["german"] = "de",
        ["french"] = "fr",
        ["russian"] = "ru",
        ["italian"] = "it",
        ["portuguese"] = "pt",
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        return client;
    }

    public static string GetLanguageLabel(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "Unknown";
        return LangLabels.TryGetValue(code.Trim(), out var label) ? label : code.ToUpperInvariant();
    }

    public static bool IsPureAscii(string text)
    {
        foreach (char c in text)
        {
            if (c > 0x7F) return false;
        }
        return true;
    }

    /// <summary>Fast offline Unicode script heuristic for instant filtering & MyMemory langpair accuracy.</summary>
    public static string? DetectScriptHint(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool hasKana = false, hasCjk = false, hasHangul = false, hasCyrillic = false, hasArabic = false, hasThai = false, hasGreek = false;

        foreach (char ch in text)
        {
            if ((ch >= '\u3040' && ch <= '\u30FF') || (ch >= '\u31F0' && ch <= '\u31FF')) hasKana = true;
            else if (ch >= '\uAC00' && ch <= '\uD7AF') hasHangul = true;
            else if (ch >= '\u4E00' && ch <= '\u9FFF') hasCjk = true;
            else if (ch >= '\u0400' && ch <= '\u04FF') hasCyrillic = true;
            else if (ch >= '\u0600' && ch <= '\u06FF') hasArabic = true;
            else if (ch >= '\u0E00' && ch <= '\u0E7F') hasThai = true;
            else if (ch >= '\u0370' && ch <= '\u03FF') hasGreek = true;
        }

        if (hasKana) return "ja";
        if (hasHangul) return "ko";
        if (hasCjk) return "zh-CN";
        if (hasCyrillic) return "ru";
        if (hasArabic) return "ar";
        if (hasThai) return "th";
        if (hasGreek) return "el";
        return null;
    }

    public static string SanitizeBaseName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var decoded = WebUtility.HtmlDecode(raw);
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(decoded.Length);
        foreach (char c in decoded)
        {
            if (Array.IndexOf(invalid, c) >= 0) continue;
            if (char.IsControl(c)) continue;
            sb.Append(c);
        }

        var cleaned = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.');
        if (ReservedWindowsNames.Contains(cleaned))
            cleaned += "_";
        return cleaned;
    }

    /// <summary>
    /// Resilient translation: tries Google Translate (unless on 429 cooldown), and seamlessly
    /// falls back to MyMemory API when Google throttles.
    /// </summary>
    public static async Task<(string TranslatedText, string DetectedCode)> TranslateTextAsync(
        string text,
        string targetLangCode,
        string? sourceHintIso = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ("", "unknown");

        var scriptHint = DetectScriptHint(text);
        string srcIso = !string.IsNullOrWhiteSpace(sourceHintIso) ? sourceHintIso : (scriptHint ?? "auto");

        // Tier 1: Google Translate (if not currently in 429 cooldown)
        if (DateTime.UtcNow >= _googleCooldownUntilUtc)
        {
            try
            {
                var gUrl = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(srcIso)}&tl={Uri.EscapeDataString(targetLangCode)}&dt=t&q={Uri.EscapeDataString(text)}";
                using var resp = await Http.GetAsync(gUrl, ct);
                if (resp.StatusCode == HttpStatusCode.TooManyRequests || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    // Trip circuit breaker for 10 minutes so we immediately switch to MyMemory without stalling
                    _googleCooldownUntilUtc = DateTime.UtcNow.AddMinutes(10);
                }
                else if (resp.IsSuccessStatusCode)
                {
                    var json = await resp.Content.ReadAsStringAsync(ct);
                    var (tr, det) = ParseGoogleSingleJson(json, scriptHint);
                    if (!string.IsNullOrWhiteSpace(tr))
                        return (tr, det);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                // Fall through cleanly to MyMemory
            }
        }

        // Tier 2: MyMemory REST API (supports explicit ISO hints like ja|en or autodetect|en)
        string mmSource = srcIso.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "autodetect" : srcIso;
        if (mmSource.Equals(targetLangCode, StringComparison.OrdinalIgnoreCase))
            return (text, mmSource);

        var mmUrl = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text)}&langpair={Uri.EscapeDataString(mmSource)}|{Uri.EscapeDataString(targetLangCode)}";
        using var mmResp = await Http.GetAsync(mmUrl, ct);
        mmResp.EnsureSuccessStatusCode();
        var mmJson = await mmResp.Content.ReadAsStringAsync(ct);

        using var doc = JsonDocument.Parse(mmJson);
        var root = doc.RootElement;
        string translated = text;
        string detected = mmSource == "autodetect" ? (scriptHint ?? "auto") : mmSource;

        if (root.TryGetProperty("responseData", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            if (data.TryGetProperty("translatedText", out var tt) && tt.ValueKind == JsonValueKind.String)
                translated = WebUtility.HtmlDecode(tt.GetString() ?? text).Trim();
            if (data.TryGetProperty("detectedLanguage", out var dl) && dl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(dl.GetString()))
                detected = dl.GetString()!;
        }

        return (translated, detected);
    }

    private static (string Translated, string Detected) ParseGoogleSingleJson(string json, string? scriptHint)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var sb = new StringBuilder();
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array)
        {
            foreach (var seg in root[0].EnumerateArray())
            {
                if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                    sb.Append(seg[0].GetString());
            }
        }

        string detected = scriptHint ?? "unknown";
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
        {
            var gDet = root[2].GetString();
            if (!string.IsNullOrWhiteSpace(gDet))
                detected = gDet;
        }

        return (WebUtility.HtmlDecode(sb.ToString()).Trim(), detected);
    }

    /// <summary>
    /// Full multi-paragraph text translation with paragraph-preserving chunking, optional Romanization/Pronunciation
    /// (Romaji / Pinyin / Hangul romanization via dt=rm), and automatic Google -> MyMemory failover.
    /// </summary>
    public static async Task<TextTranslationResult> TranslateDocumentTextAsync(
        string text,
        string sourceLangCode,
        string targetLangCode,
        CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(text))
            return new TextTranslationResult("", "auto", "Auto", "", "None", 0);

        string srcIso = string.IsNullOrWhiteSpace(sourceLangCode) ? "auto" : sourceLangCode.Trim();
        string tgtIso = string.IsNullOrWhiteSpace(targetLangCode) ? "en" : targetLangCode.Trim();

        if (!srcIso.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
            srcIso.Equals(tgtIso, StringComparison.OrdinalIgnoreCase))
        {
            return new TextTranslationResult(text, srcIso, GetLanguageLabel(srcIso), "", "Direct", sw.Elapsed.TotalMilliseconds);
        }

        // Preserve paragraph structure while staying well inside API chunk limits
        var chunks = SplitIntoParagraphChunks(text, maxChars: 1300);
        var outParts = new List<string>(chunks.Count);
        var romParts = new List<string>();
        string detected = srcIso.Equals("auto", StringComparison.OrdinalIgnoreCase) ? (DetectScriptHint(text) ?? "auto") : srcIso;
        string provider = "Google";

        foreach (var chunk in chunks)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(chunk))
            {
                outParts.Add(chunk);
                continue;
            }

            var (tr, det, rom, prov) = await TranslateChunkRichAsync(chunk, srcIso, tgtIso, ct);
            outParts.Add(tr);
            if (!string.IsNullOrWhiteSpace(rom)) romParts.Add(rom);
            if (!string.IsNullOrWhiteSpace(det) && !det.Equals("unknown", StringComparison.OrdinalIgnoreCase))
                detected = det;
            provider = prov;
        }

        sw.Stop();
        var combined = string.Join("\n\n", outParts);
        var romCombined = string.Join("  ", romParts.Where(r => !string.IsNullOrWhiteSpace(r)));
        return new TextTranslationResult(
            TranslatedText: combined,
            DetectedCode: detected,
            DetectedLabel: GetLanguageLabel(detected),
            Romanization: romCombined,
            ProviderUsed: provider,
            ElapsedMs: sw.Elapsed.TotalMilliseconds);
    }

    public static List<string> SplitIntoParagraphChunks(string text, int maxChars = 1300)
    {
        var normalized = text.Replace("\r\n", "\n").Replace("\r", "\n");
        var paragraphs = normalized.Split(["\n\n"], StringSplitOptions.None);
        var chunks = new List<string>();
        var current = new StringBuilder();

        foreach (var para in paragraphs)
        {
            if (para.Length > maxChars)
            {
                if (current.Length > 0)
                {
                    chunks.Add(current.ToString());
                    current.Clear();
                }
                // Split oversized paragraph on line/sentence boundaries
                int pos = 0;
                while (pos < para.Length)
                {
                    int take = Math.Min(maxChars, para.Length - pos);
                    if (pos + take < para.Length)
                    {
                        int splitAt = para.LastIndexOfAny(['\n', '.', '。', '!', '?', ' '], pos + take - 1, Math.Min(take, 260));
                        if (splitAt > pos) take = splitAt - pos + 1;
                    }
                    chunks.Add(para.Substring(pos, take));
                    pos += take;
                }
                continue;
            }

            if (current.Length > 0 && current.Length + 2 + para.Length > maxChars)
            {
                chunks.Add(current.ToString());
                current.Clear();
            }

            if (current.Length > 0) current.Append("\n\n");
            current.Append(para);
        }

        if (current.Length > 0)
            chunks.Add(current.ToString());

        return chunks;
    }

    private static async Task<(string Translated, string Detected, string Romanization, string Provider)> TranslateChunkRichAsync(
        string chunk,
        string srcIso,
        string tgtIso,
        CancellationToken ct)
    {
        var scriptHint = DetectScriptHint(chunk);
        string effectiveSrc = srcIso.Equals("auto", StringComparison.OrdinalIgnoreCase) ? (scriptHint ?? "auto") : srcIso;

        if (DateTime.UtcNow >= _googleCooldownUntilUtc)
        {
            try
            {
                var gUrl = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(effectiveSrc)}&tl={Uri.EscapeDataString(tgtIso)}&dt=t&dt=rm";
                using var body = new FormUrlEncodedContent([new KeyValuePair<string, string>("q", chunk)]);
                using var resp = await Http.PostAsync(gUrl, body, ct);
                if (resp.StatusCode == HttpStatusCode.TooManyRequests || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    _googleCooldownUntilUtc = DateTime.UtcNow.AddMinutes(10);
                }
                else if (resp.IsSuccessStatusCode)
                {
                    var json = await resp.Content.ReadAsStringAsync(ct);
                    var (tr, det, rom) = ParseGoogleRichJson(json, scriptHint);
                    if (!string.IsNullOrWhiteSpace(tr))
                        return (tr, det, rom, "Google");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Fallback: MyMemory (<= 450 chars per request)
        var subParts = chunk.Length <= 450 ? [chunk] : SplitIntoParagraphChunks(chunk, maxChars: 420);
        var sb = new StringBuilder();
        string mmDet = effectiveSrc;
        foreach (var part in subParts)
        {
            var (t, d) = await TranslateTextAsync(part, tgtIso, effectiveSrc, ct);
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(t);
            if (!string.IsNullOrWhiteSpace(d)) mmDet = d;
        }
        return (sb.ToString(), mmDet, "", "MyMemory");
    }

    private static (string Translated, string Detected, string Romanization) ParseGoogleRichJson(string json, string? scriptHint)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var sb = new StringBuilder();
        var rom = new StringBuilder();

        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0 && root[0].ValueKind == JsonValueKind.Array)
        {
            foreach (var seg in root[0].EnumerateArray())
            {
                if (seg.ValueKind != JsonValueKind.Array) continue;
                int len = seg.GetArrayLength();
                if (len > 0 && seg[0].ValueKind == JsonValueKind.String)
                    sb.Append(seg[0].GetString());
                // Google dt=rm returns transliteration in index 2 (target romaji) or index 3 (source romaji)
                if (len > 2 && seg[2].ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(seg[2].GetString()))
                    rom.Append(seg[2].GetString());
                else if (len > 3 && seg[3].ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(seg[3].GetString()))
                    rom.Append(seg[3].GetString());
            }
        }

        string detected = scriptHint ?? "unknown";
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
        {
            var gDet = root[2].GetString();
            if (!string.IsNullOrWhiteSpace(gDet))
                detected = gDet;
        }

        return (WebUtility.HtmlDecode(sb.ToString()).Trim(), detected, WebUtility.HtmlDecode(rom.ToString()).Trim());
    }

    public static List<(string FullPath, bool IsDirectory)> DiscoverTargets(
        string rootDir,
        string scopeMode,
        string customExtensions)
    {
        var items = new List<(string FullPath, bool IsDirectory)>();
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir))
            return items;

        var mode = (scopeMode ?? "Folders").Trim();
        if (mode.Equals("Folders", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var d in Directory.EnumerateDirectories(rootDir))
                items.Add((d, true));
        }
        else if (mode.Equals("All Files", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var f in Directory.EnumerateFiles(rootDir))
                items.Add((f, false));
        }
        else if (mode.Equals("All Items", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var d in Directory.EnumerateDirectories(rootDir))
                items.Add((d, true));
            foreach (var f in Directory.EnumerateFiles(rootDir))
                items.Add((f, false));
        }
        else
        {
            var exts = (customExtensions ?? "")
                .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
                .Select(e => "." + e.Trim().TrimStart('.').ToLowerInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var f in Directory.EnumerateFiles(rootDir))
            {
                if (exts.Count == 0 || exts.Contains(Path.GetExtension(f)))
                    items.Add((f, false));
            }
        }

        return items.OrderBy(i => !i.IsDirectory).ThenBy(i => Path.GetFileName(i.FullPath), StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static async Task<List<TranslationPreviewItem>> BuildPreviewAsync(
        string rootDir,
        string scopeMode,
        string customExtensions,
        string sourceFilter,
        string targetLangCode,
        bool skipPureAscii = true,
        IProgress<(int Done, int Total, string CurrentName)>? progress = null,
        CancellationToken ct = default)
    {
        var targets = DiscoverTargets(rootDir, scopeMode, customExtensions);
        var results = new List<TranslationPreviewItem>(targets.Count);
        var filterNorm = (sourceFilter ?? "all").Trim().ToLowerInvariant();
        bool filterAll = string.IsNullOrWhiteSpace(filterNorm) || filterNorm.StartsWith("all");
        FilterNameToIso.TryGetValue(filterNorm, out var explicitIso);

        // Pre-filter items so we never waste API calls on pure-ASCII names when skipping ASCII
        var workList = new List<(string FullPath, bool IsDirectory, string OriginalName, string BaseName, string Ext, string ParentDir, string? ScriptHint)>();

        foreach (var (fullPath, isDir) in targets)
        {
            string originalName = Path.GetFileName(fullPath);
            string ext = isDir ? "" : Path.GetExtension(originalName);
            string baseName = isDir ? originalName : Path.GetFileNameWithoutExtension(originalName);
            string parentDir = Path.GetDirectoryName(fullPath) ?? rootDir;
            var scriptHint = DetectScriptHint(baseName);

            if (skipPureAscii && IsPureAscii(baseName))
                continue;

            if (!filterAll && filterNorm is "japanese" or "chinese" or "korean" or "russian" or "arabic" or "thai")
            {
                bool matchesScript = filterNorm switch
                {
                    "japanese" => scriptHint is "ja" or "zh-CN",
                    "chinese" => scriptHint is "zh-CN",
                    "korean" => scriptHint is "ko",
                    "russian" => scriptHint is "ru",
                    "arabic" => scriptHint is "ar",
                    "thai" => scriptHint is "th",
                    _ => true,
                };
                if (!matchesScript)
                    continue;
            }

            workList.Add((fullPath, isDir, originalName, baseName, ext, parentDir, scriptHint));
        }

        int done = 0;
        foreach (var entry in workList)
        {
            if (ct.IsCancellationRequested) break;
            done++;
            progress?.Report((done, workList.Count, entry.OriginalName));

            try
            {
                string? sourceHint = explicitIso ?? entry.ScriptHint;
                var (translated, detectedCode) = await TranslateTextAsync(entry.BaseName, targetLangCode, sourceHint, ct);
                string detectedLabel = GetLanguageLabel(detectedCode);

                if (!filterAll &&
                    !detectedLabel.Contains(filterNorm, StringComparison.OrdinalIgnoreCase) &&
                    !detectedCode.Equals(filterNorm, StringComparison.OrdinalIgnoreCase) &&
                    !(explicitIso is not null && detectedCode.StartsWith(explicitIso, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string cleanBase = SanitizeBaseName(translated);
                if (string.IsNullOrWhiteSpace(cleanBase))
                    cleanBase = entry.BaseName;

                string proposedFull = entry.IsDirectory ? cleanBase : $"{cleanBase}{entry.Ext}";
                bool unchanged = string.Equals(entry.OriginalName, proposedFull, StringComparison.OrdinalIgnoreCase);

                string candidatePath = Path.Combine(entry.ParentDir, proposedFull);
                bool conflict = !unchanged && (File.Exists(candidatePath) || Directory.Exists(candidatePath));

                results.Add(new TranslationPreviewItem
                {
                    IsDirectory = entry.IsDirectory,
                    ParentDirectory = entry.ParentDir,
                    FullPath = entry.FullPath,
                    OriginalName = entry.OriginalName,
                    OriginalBaseName = entry.BaseName,
                    Extension = entry.Ext,
                    DetectedCode = detectedCode.ToUpperInvariant(),
                    DetectedLabel = detectedLabel,
                    ProposedBaseName = cleanBase,
                    IsSelected = !unchanged && !conflict,
                    Status = unchanged ? "Unchanged" : (conflict ? "Conflict" : "Ready"),
                });

                if (done < workList.Count)
                    await Task.Delay(120, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                results.Add(new TranslationPreviewItem
                {
                    IsDirectory = entry.IsDirectory,
                    ParentDirectory = entry.ParentDir,
                    FullPath = entry.FullPath,
                    OriginalName = entry.OriginalName,
                    OriginalBaseName = entry.BaseName,
                    Extension = entry.Ext,
                    DetectedCode = "ERR",
                    DetectedLabel = "Error",
                    ProposedBaseName = entry.BaseName,
                    IsSelected = false,
                    Status = $"Error: {ex.Message}",
                });
            }
        }

        // Surface Ready items first so translations are immediately visible at the top
        return results
            .OrderByDescending(r => r.IsSelected)
            .ThenBy(r => r.Status == "Unchanged" ? 1 : 0)
            .ToList();
    }

    public static TranslationBatchResult ApplyRenames(IEnumerable<TranslationPreviewItem> items)
    {
        int renamed = 0, skipped = 0, conflicts = 0, errors = 0;
        var applied = new List<RenameRecord>();

        foreach (var item in items)
        {
            if (!item.IsSelected)
            {
                skipped++;
                continue;
            }

            string newFullName = item.ProposedFullName;
            if (string.IsNullOrWhiteSpace(item.ProposedBaseName) ||
                string.Equals(item.OriginalName, newFullName, StringComparison.Ordinal))
            {
                item.Status = "Unchanged";
                item.IsSelected = false;
                skipped++;
                continue;
            }

            string targetPath = Path.Combine(item.ParentDirectory, newFullName);
            bool caseOnlyChange = string.Equals(item.FullPath, targetPath, StringComparison.OrdinalIgnoreCase);

            if (!caseOnlyChange && (File.Exists(targetPath) || Directory.Exists(targetPath)))
            {
                item.Status = "Conflict (exists)";
                item.IsSelected = false;
                conflicts++;
                continue;
            }

            try
            {
                if (item.IsDirectory)
                {
                    if (caseOnlyChange)
                    {
                        var hop = Path.Combine(item.ParentDirectory, $"__mship_hop_{Guid.NewGuid():N}");
                        Directory.Move(item.FullPath, hop);
                        Directory.Move(hop, targetPath);
                    }
                    else
                    {
                        Directory.Move(item.FullPath, targetPath);
                    }
                }
                else
                {
                    if (caseOnlyChange)
                    {
                        var hop = Path.Combine(item.ParentDirectory, $"__mship_hop_{Guid.NewGuid():N}{item.Extension}");
                        File.Move(item.FullPath, hop);
                        File.Move(hop, targetPath);
                    }
                    else
                    {
                        File.Move(item.FullPath, targetPath);
                    }
                }

                applied.Add(new RenameRecord(item.FullPath, targetPath, item.IsDirectory));
                item.Status = "Renamed ✓";
                item.IsSelected = false;
                renamed++;
            }
            catch (Exception ex)
            {
                item.Status = $"Error: {ex.Message}";
                errors++;
            }
        }

        return new TranslationBatchResult(renamed, skipped, conflicts, errors, applied);
    }

    public static (int Restored, int Errors) UndoBatch(IEnumerable<RenameRecord> records)
    {
        int restored = 0, errors = 0;
        foreach (var rec in records.Reverse())
        {
            try
            {
                if (rec.IsDirectory && Directory.Exists(rec.NewFullPath) && !Directory.Exists(rec.OldFullPath))
                {
                    Directory.Move(rec.NewFullPath, rec.OldFullPath);
                    restored++;
                }
                else if (!rec.IsDirectory && File.Exists(rec.NewFullPath) && !File.Exists(rec.OldFullPath))
                {
                    File.Move(rec.NewFullPath, rec.OldFullPath);
                    restored++;
                }
            }
            catch
            {
                errors++;
            }
        }
        return (restored, errors);
    }
}
