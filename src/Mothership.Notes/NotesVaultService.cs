using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mothership.Core;

namespace Mothership.Notes;

public sealed class StellarNoteItem
{
    public string FullPath { get; init; } = "";
    public string FileName { get; init; } = "";
    public string Title { get; init; } = "";
    public string Preview { get; init; } = "";
    public bool IsPinned { get; set; }
    public DateTime LastModified { get; init; }
    public string FormattedDate => LastModified.ToString("MMM dd, HH:mm");
}

internal sealed class StellarMetadataModel
{
    [JsonPropertyName("pinned")]
    public List<string> Pinned { get; set; } = [];
}

/// <summary>
/// Manages the Journal / Stellar Notes vault (.md / .markdown / .txt / .note) with full
/// compatibility for standalone StellarNotes (.stellar_metadata.json pinned catalog).
/// </summary>
public sealed class NotesVaultService
{
    private static readonly string[] SupportedExtensions = [".md", ".markdown", ".txt", ".note"];
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly MothershipDatabase? _db;
    private StellarMetadataModel _metadata = new();

    public string VaultDirectory { get; private set; }
    private string MetadataPath => Path.Combine(VaultDirectory, ".stellar_metadata.json");

    public NotesVaultService(MothershipDatabase? db = null)
    {
        _db = db;
        VaultDirectory = ResolveVaultDirectory(db);
        Directory.CreateDirectory(VaultDirectory);
        LoadMetadata();
    }

    public static string ResolveVaultDirectory(MothershipDatabase? db = null)
    {
        var saved = db?.GetSetting("stellar_notes_vault", "");
        if (!string.IsNullOrWhiteSpace(saved) && Directory.Exists(saved))
            return saved;

        // Default to writable Møthership Ω user notes vault (%LOCALAPPDATA%\MothershipOmega\notes)
        return Path.Combine(MothershipPaths.AppDataDir, "notes");
    }

    /// <summary>
    /// Seeds a clean controls &amp; usage guide on first launch when the Journal vault is empty.
    /// </summary>
    public string EnsureDefaultGuideNote()
    {
        Directory.CreateDirectory(VaultDirectory);
        var existing = ListNotes();
        if (existing.Count > 0)
            return existing[0].FullPath;

        var guidePath = Path.Combine(VaultDirectory, "Journal_Guide.md");
        const string guideContent = """
            # ☆ Journal — Controls & Quick Guide

            Welcome to **Journal**, your built-in Markdown & plain-text notebook inside **Møthership Ω**.
            Every edit auto-saves smoothly as you type, and every note in your vault is instantly searchable from the `Alt + Space` Launcher.

            ---

            ## Keyboard Shortcuts

            | Shortcut | Action |
            | :--- | :--- |
            | `Ctrl + N` | Create a new Journal entry |
            | `Ctrl + S` | Save current entry immediately |
            | `Ctrl + F` | Focus the real-time note search box |
            | `Ctrl + P` | Pin or unpin the current entry to the top |
            | `Ctrl + D` | Delete the current entry |
            | `Ctrl + Space` | Start or stop **Read Aloud** voice narration |

            ---

            ## Toolbar & Controls

            - **`+ New`** — Creates a timestamped `.md` entry inside your active vault folder.
            - **`Save`** — Forces an immediate write to disk (auto-save also runs automatically ~0.6s after you pause typing).
            - **`☆ Pin`** — Stars important notes so they always stay pinned at the top of the left list. Toggle **`☆ Pinned`** beside the search box to filter pinned notes only.
            - **`🔊 Read Aloud`** — Narrates the current entry (or highlighted selection) using Windows voices. Pick your voice and playback speed (`0.7×`–`1.6×`) in the bottom bar.
            - **`Open...` / `Export...`** — Open any external `.md`, `.markdown`, `.txt`, or `.note` file without moving it, or export a copy anywhere.
            - **`📁 Vault`** *(top-right)* — Switch which folder Journal reads and saves notes from (for example, an Obsidian, OneDrive, or cloud-synced folder).

            ---

            ## Explorer & Command Tips

            - Right-click any `.md`, `.txt`, or `.note` file in **Explorer** → **☆ Open in Journal**.
            - Open Journal anytime from the terminal with `mship journal` or `mship notes`.
            - Feel free to edit or delete this guide once you're comfortable!
            """;

        File.WriteAllText(guidePath, guideContent.TrimStart() + Environment.NewLine, new UTF8Encoding(false));
        if (!_metadata.Pinned.Contains("Journal_Guide.md", StringComparer.OrdinalIgnoreCase))
        {
            _metadata.Pinned.Add("Journal_Guide.md");
            SaveMetadata();
        }
        return guidePath;
    }

    public void SetVaultDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);
        VaultDirectory = path;
        _db?.SetSetting("stellar_notes_vault", path);
        LoadMetadata();
    }

    public static bool IsSupportedNoteFile(string path)
    {
        var ext = Path.GetExtension(path);
        return SupportedExtensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public void LoadMetadata()
    {
        try
        {
            if (File.Exists(MetadataPath))
            {
                var parsed = JsonSerializer.Deserialize<StellarMetadataModel>(File.ReadAllText(MetadataPath), JsonOpts);
                if (parsed is not null)
                {
                    _metadata = parsed;
                    _metadata.Pinned ??= [];
                    return;
                }
            }
        }
        catch { }
        _metadata = new StellarMetadataModel();
    }

    public void SaveMetadata()
    {
        try
        {
            Directory.CreateDirectory(VaultDirectory);
            File.WriteAllText(MetadataPath, JsonSerializer.Serialize(_metadata, JsonOpts), new UTF8Encoding(false));
        }
        catch { }
    }

    public bool IsPinned(string fullPath)
    {
        var fileName = Path.GetFileName(fullPath);
        return _metadata.Pinned.Contains(fileName, StringComparer.OrdinalIgnoreCase);
    }

    public bool TogglePin(string fullPath)
    {
        var fileName = Path.GetFileName(fullPath);
        var idx = _metadata.Pinned.FindIndex(p => p.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        bool nowPinned;
        if (idx >= 0)
        {
            _metadata.Pinned.RemoveAt(idx);
            nowPinned = false;
        }
        else
        {
            _metadata.Pinned.Add(fileName);
            nowPinned = true;
        }
        SaveMetadata();
        return nowPinned;
    }

    public List<StellarNoteItem> ListNotes(string? searchQuery = null, bool pinnedOnly = false)
    {
        LoadMetadata();
        var items = new List<StellarNoteItem>();
        if (!Directory.Exists(VaultDirectory))
            return items;

        var q = searchQuery?.Trim() ?? "";

        foreach (var path in Directory.EnumerateFiles(VaultDirectory))
        {
            var name = Path.GetFileName(path);
            if (name.StartsWith('.') || !IsSupportedNoteFile(path))
                continue;

            var (title, preview, fullText) = ExtractMetadata(path);
            bool pinned = _metadata.Pinned.Contains(name, StringComparer.OrdinalIgnoreCase);

            if (pinnedOnly && !pinned)
                continue;

            if (!string.IsNullOrEmpty(q) &&
                !title.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !preview.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !fullText.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            items.Add(new StellarNoteItem
            {
                FullPath = path,
                FileName = name,
                Title = title,
                Preview = preview,
                IsPinned = pinned,
                LastModified = File.GetLastWriteTime(path),
            });
        }

        return items
            .OrderByDescending(i => i.IsPinned)
            .ThenByDescending(i => i.LastModified)
            .ToList();
    }

    public (string Title, string Preview) GetTitleAndPreview(string fullPath)
    {
        var (title, preview, _) = ExtractMetadata(fullPath);
        return (title, preview);
    }

    public string ReadNoteContent(string fullPath) => File.ReadAllText(fullPath, Encoding.UTF8);

    public void SaveNoteContent(string fullPath, string content)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(fullPath, content, new UTF8Encoding(false));
    }

    public string CreateNewNote()
    {
        Directory.CreateDirectory(VaultDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var path = Path.Combine(VaultDirectory, $"Note_{stamp}.md");
        int suffix = 1;
        while (File.Exists(path))
        {
            path = Path.Combine(VaultDirectory, $"Note_{stamp}_{suffix++}.md");
        }

        var content = $"# Untitled Entry\n\n{DateTime.Now:MMMM dd, yyyy 'at' HH:mm}\n\n";
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    public void DeleteNote(string fullPath)
    {
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        var name = Path.GetFileName(fullPath);
        if (_metadata.Pinned.RemoveAll(p => p.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0)
            SaveMetadata();
    }

    private static (string Title, string Preview, string FullText) ExtractMetadata(string path)
    {
        var fallbackTitle = Path.GetFileNameWithoutExtension(path);
        try
        {
            var text = File.ReadAllText(path, Encoding.UTF8);
            var lines = text
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToList();

            if (lines.Count == 0)
                return (fallbackTitle, "Empty transmission...", text);

            var title = lines[0].TrimStart('#', '*', '-', '>', ' ').Trim();
            if (string.IsNullOrWhiteSpace(title))
                title = fallbackTitle;

            var preview = lines.Count > 1
                ? lines[1].TrimStart('#', '*', '-', '>', ' ').Trim()
                : "";
            if (preview.Length > 68)
                preview = preview[..65] + "...";

            return (title, string.IsNullOrWhiteSpace(preview) ? "Empty transmission..." : preview, text);
        }
        catch
        {
            return (fallbackTitle, "Unable to read note.", "");
        }
    }
}
