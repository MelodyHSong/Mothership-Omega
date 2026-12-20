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
/// Manages Melody's Stellar Notes vault (.md / .markdown / .txt / .note) with 100%
/// compatibility with standalone StellarNotes (.stellar_metadata.json pinned catalog).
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

        // Auto-discover sibling StellarNotes\notes vault beside MØTHERSHIP Ω
        var appsParent = Directory.GetParent(MothershipPaths.Root)?.FullName;
        if (!string.IsNullOrWhiteSpace(appsParent))
        {
            var siblingNotes = Path.Combine(appsParent, "StellarNotes", "notes");
            if (Directory.Exists(siblingNotes))
                return siblingNotes;
        }

        // Fallback to writable user notes directory (%LOCALAPPDATA%\MothershipOmega\notes in installed mode)
        return Path.Combine(MothershipPaths.UserConfigRoot, "notes");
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

        var content = $"# New Transmission\n\nRecorded on {DateTime.Now:MMMM dd, yyyy 'at' HH:mm}\n\n";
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
