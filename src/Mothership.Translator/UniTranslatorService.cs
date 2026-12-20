using System.ComponentModel;
using System.IO;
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

/// <summary>
/// Native .NET 10 port of Melody's UniTranslator with Unicode script heuristics,
/// Google Translate auto-detection, filename sanitization, Dry-Run preview,
/// conflict checking, and 1-click batch undo.
/// </summary>
public static class UniTranslatorService
{
    private static readonly HttpClient Http = CreateClient();

    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly Dictionary<string, string> LangLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ja"] = "Japanese",
        ["zh-cn"] = "Chinese",
        ["zh-tw"] = "Chinese",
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
        ["en"] = "English",
        ["auto"] = "Auto",
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MothershipOmega/1.1");
        return client;
    }

    public static string GetLanguageLabel(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "Unknown";
        return LangLabels.TryGetValue(code.Trim(), out var label) ? label : code.ToUpperInvariant();
    }

    /// <summary>Fast offline Unicode script heuristic for instant filtering before/alongside remote detection.</summary>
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
        if (hasCjk) return "zh-cn";
        if (hasCyrillic) return "ru";
        if (hasArabic) return "ar";
        if (hasThai) return "th";
        if (hasGreek) return "el";
        return null;
    }

    public static string SanitizeBaseName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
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

    public static async Task<(string TranslatedText, string DetectedCode)> TranslateTextAsync(
        string text,
        string targetLangCode,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ("", "unknown");

        var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl={Uri.EscapeDataString(targetLangCode)}&dt=t&q={Uri.EscapeDataString(text)}";
        using var resp = await Http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct);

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

        string detected = "unknown";
        if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
            detected = root[2].GetString() ?? "unknown";

        var hint = DetectScriptHint(text);
        if (detected == "unknown" && hint is not null)
            detected = hint;

        return (sb.ToString().Trim(), detected);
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
            // Custom extension list e.g. "zip" or "zip, png, mp3"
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
        IProgress<(int Done, int Total, string CurrentName)>? progress = null,
        CancellationToken ct = default)
    {
        var targets = DiscoverTargets(rootDir, scopeMode, customExtensions);
        var results = new List<TranslationPreviewItem>(targets.Count);
        var filterNorm = (sourceFilter ?? "all").Trim().ToLowerInvariant();
        bool filterAll = string.IsNullOrWhiteSpace(filterNorm) || filterNorm.StartsWith("all");

        int done = 0;
        foreach (var (fullPath, isDir) in targets)
        {
            if (ct.IsCancellationRequested) break;

            string originalName = Path.GetFileName(fullPath);
            string ext = isDir ? "" : Path.GetExtension(originalName);
            string baseName = isDir ? originalName : Path.GetFileNameWithoutExtension(originalName);
            string parentDir = Path.GetDirectoryName(fullPath) ?? rootDir;

            done++;
            progress?.Report((done, targets.Count, originalName));

            // Fast script skip when user explicitly filters for a non-Latin script (e.g. Japanese/Chinese/Korean/Russian)
            var scriptHint = DetectScriptHint(baseName);
            if (!filterAll && filterNorm is "japanese" or "chinese" or "korean" or "russian" or "arabic" or "thai")
            {
                bool matchesScript = filterNorm switch
                {
                    "japanese" => scriptHint is "ja" or "zh-cn", // Kanji-only Japanese titles share CJK range
                    "chinese" => scriptHint is "zh-cn",
                    "korean" => scriptHint is "ko",
                    "russian" => scriptHint is "ru",
                    "arabic" => scriptHint is "ar",
                    "thai" => scriptHint is "th",
                    _ => true,
                };
                if (!matchesScript)
                    continue;
            }

            try
            {
                var (translated, detectedCode) = await TranslateTextAsync(baseName, targetLangCode, ct);
                string detectedLabel = GetLanguageLabel(detectedCode);

                if (!filterAll &&
                    !detectedLabel.Contains(filterNorm, StringComparison.OrdinalIgnoreCase) &&
                    !detectedCode.Equals(filterNorm, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string cleanBase = SanitizeBaseName(translated);
                if (string.IsNullOrWhiteSpace(cleanBase))
                    cleanBase = baseName;

                string proposedFull = isDir ? cleanBase : $"{cleanBase}{ext}";
                bool unchanged = string.Equals(originalName, proposedFull, StringComparison.OrdinalIgnoreCase);

                string candidatePath = Path.Combine(parentDir, proposedFull);
                bool conflict = !unchanged && (File.Exists(candidatePath) || Directory.Exists(candidatePath));

                var item = new TranslationPreviewItem
                {
                    IsDirectory = isDir,
                    ParentDirectory = parentDir,
                    FullPath = fullPath,
                    OriginalName = originalName,
                    OriginalBaseName = baseName,
                    Extension = ext,
                    DetectedCode = detectedCode.ToUpperInvariant(),
                    DetectedLabel = detectedLabel,
                    ProposedBaseName = cleanBase,
                    IsSelected = !unchanged && !conflict,
                    Status = unchanged ? "Unchanged" : (conflict ? "Conflict" : "Ready"),
                };
                results.Add(item);

                // Gentle rate-limit politeness for large folders
                if (done < targets.Count)
                    await Task.Delay(90, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                results.Add(new TranslationPreviewItem
                {
                    IsDirectory = isDir,
                    ParentDirectory = parentDir,
                    FullPath = fullPath,
                    OriginalName = originalName,
                    OriginalBaseName = baseName,
                    Extension = ext,
                    DetectedCode = "ERR",
                    DetectedLabel = "Error",
                    ProposedBaseName = baseName,
                    IsSelected = false,
                    Status = $"Error: {ex.Message}",
                });
            }
        }

        return results;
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
