using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Mothership.Core;

public sealed record LaunchHistoryEntry(string ItemKey, string Category, string Title, int LaunchCount, DateTime LastLaunchedUtc);

public sealed record ItemTagRecord(string Path, string TagName, string TagColor);

public sealed record ClipboardEntry(
    long Id,
    string Text,
    bool IsPinned,
    string Label,
    string SourceApp,
    DateTime CreatedUtc,
    int UseCount);

public sealed record PinnedAppRecord(
    string AppUserModelId,
    string DisplayName,
    int SortOrder);

public sealed class MothershipDatabase : IDisposable
{
    private readonly string _connectionString;
    private readonly Lock _lock = new();

    public MothershipDatabase(string? dbPath = null)
    {
        var path = dbPath ?? MothershipPaths.DatabasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();

        InitializeSchema();
    }

    private void InitializeSchema()
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS app_settings (
                    key TEXT PRIMARY KEY,
                    value TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS launch_history (
                    item_key TEXT PRIMARY KEY,
                    category TEXT NOT NULL,
                    title TEXT NOT NULL,
                    launch_count INTEGER NOT NULL DEFAULT 1,
                    last_launched_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS item_tags (
                    path TEXT PRIMARY KEY,
                    parent_dir TEXT NOT NULL,
                    tag_name TEXT NOT NULL,
                    tag_color TEXT NOT NULL,
                    updated_utc TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_item_tags_parent ON item_tags(parent_dir);

                CREATE TABLE IF NOT EXISTS folder_notes (
                    folder_path TEXT PRIMARY KEY,
                    note_text TEXT NOT NULL,
                    updated_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS clipboard_history (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    content_hash TEXT NOT NULL UNIQUE,
                    text_content TEXT NOT NULL,
                    is_pinned INTEGER NOT NULL DEFAULT 0,
                    label TEXT NOT NULL DEFAULT '',
                    source_app TEXT NOT NULL DEFAULT '',
                    use_count INTEGER NOT NULL DEFAULT 0,
                    created_utc TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_clipboard_pinned_date ON clipboard_history(is_pinned DESC, created_utc DESC);

                CREATE TABLE IF NOT EXISTS pinned_apps (
                    aumid TEXT PRIMARY KEY,
                    display_name TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0,
                    pinned_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS pinned_folders (
                    folder_path TEXT PRIMARY KEY,
                    label TEXT NOT NULL,
                    sort_order INTEGER NOT NULL DEFAULT 0,
                    pinned_utc TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public string GetSetting(string key, string defaultValue = "")
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM app_settings WHERE key = $k;";
            cmd.Parameters.AddWithValue("$k", key);
            var res = cmd.ExecuteScalar();
            return res is string s ? s : defaultValue;
        }
    }

    public void SetSetting(string key, string value)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO app_settings (key, value) VALUES ($k, $v)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                """;
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }
    }

    public void RecordLaunch(string itemKey, string category, string title)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO launch_history (item_key, category, title, launch_count, last_launched_utc)
                VALUES ($k, $c, $t, 1, $ts)
                ON CONFLICT(item_key) DO UPDATE SET
                    launch_count = launch_count + 1,
                    last_launched_utc = excluded.last_launched_utc,
                    title = excluded.title;
                """;
            cmd.Parameters.AddWithValue("$k", itemKey);
            cmd.Parameters.AddWithValue("$c", category);
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public Dictionary<string, double> GetLaunchBoosts()
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT item_key, launch_count, last_launched_utc FROM launch_history;";
            using var reader = cmd.ExecuteReader();
            var now = DateTime.UtcNow;
            while (reader.Read())
            {
                var key = reader.GetString(0);
                var count = reader.GetInt32(1);
                var recency = 0.0;
                if (DateTime.TryParse(reader.GetString(2), out var dt))
                {
                    var ageHours = Math.Max(0.1, (now - dt.ToUniversalTime()).TotalHours);
                    recency = Math.Max(0.0, 25.0 - Math.Log2(ageHours + 1.0) * 3.0);
                }
                result[key] = Math.Min(60.0, count * 6.0) + recency;
            }
        }
        return result;
    }

    public Dictionary<string, ItemTagRecord> GetTagsInFolder(string folderPath)
    {
        var map = new Dictionary<string, ItemTagRecord>(StringComparer.OrdinalIgnoreCase);
        var normParent = NormalizePath(folderPath);
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT path, tag_name, tag_color FROM item_tags WHERE parent_dir = $p;";
            cmd.Parameters.AddWithValue("$p", normParent);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var p = r.GetString(0);
                map[p] = new ItemTagRecord(p, r.GetString(1), r.GetString(2));
            }
        }
        return map;
    }

    public void SetItemTag(string itemPath, string tagName, string tagColor)
    {
        var normPath = NormalizePath(itemPath);
        var parent = NormalizePath(Path.GetDirectoryName(normPath) ?? "");
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO item_tags (path, parent_dir, tag_name, tag_color, updated_utc)
                VALUES ($p, $d, $n, $c, $ts)
                ON CONFLICT(path) DO UPDATE SET
                    parent_dir = excluded.parent_dir,
                    tag_name = excluded.tag_name,
                    tag_color = excluded.tag_color,
                    updated_utc = excluded.updated_utc;
                """;
            cmd.Parameters.AddWithValue("$p", normPath);
            cmd.Parameters.AddWithValue("$d", parent);
            cmd.Parameters.AddWithValue("$n", tagName);
            cmd.Parameters.AddWithValue("$c", tagColor);
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public void ClearItemTag(string itemPath)
    {
        var normPath = NormalizePath(itemPath);
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM item_tags WHERE path = $p;";
            cmd.Parameters.AddWithValue("$p", normPath);
            cmd.ExecuteNonQuery();
        }
    }

    public void MigrateItemTagPath(string oldPath, string newPath)
    {
        var normOld = NormalizePath(oldPath);
        var normNew = NormalizePath(newPath);
        if (string.IsNullOrEmpty(normOld) || string.IsNullOrEmpty(normNew) || normOld == normNew)
            return;

        var newParent = NormalizePath(Path.GetDirectoryName(normNew) ?? "");
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM item_tags WHERE path = $new AND EXISTS (SELECT 1 FROM item_tags WHERE path = $old);";
                del.Parameters.AddWithValue("$new", normNew);
                del.Parameters.AddWithValue("$old", normOld);
                del.ExecuteNonQuery();
            }

            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = """
                    UPDATE item_tags
                    SET path = $new, parent_dir = $parent, updated_utc = $ts
                    WHERE path = $old;
                    """;
                upd.Parameters.AddWithValue("$new", normNew);
                upd.Parameters.AddWithValue("$parent", newParent);
                upd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
                upd.Parameters.AddWithValue("$old", normOld);
                upd.ExecuteNonQuery();
            }

            using (var delNote = conn.CreateCommand())
            {
                delNote.Transaction = tx;
                delNote.CommandText = "DELETE FROM folder_notes WHERE folder_path = $new AND EXISTS (SELECT 1 FROM folder_notes WHERE folder_path = $old);";
                delNote.Parameters.AddWithValue("$new", normNew);
                delNote.Parameters.AddWithValue("$old", normOld);
                delNote.ExecuteNonQuery();
            }

            using (var updNote = conn.CreateCommand())
            {
                updNote.Transaction = tx;
                updNote.CommandText = "UPDATE folder_notes SET folder_path = $new, updated_utc = $ts WHERE folder_path = $old;";
                updNote.Parameters.AddWithValue("$new", normNew);
                updNote.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
                updNote.Parameters.AddWithValue("$old", normOld);
                updNote.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public List<(string FolderPath, string Label)> GetPinnedFolders()
    {
        var list = new List<(string, string)>();
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT folder_path, label FROM pinned_folders ORDER BY sort_order ASC, pinned_utc ASC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add((r.GetString(0), r.GetString(1)));
        }
        return list;
    }

    public void PinFolder(string folderPath, string? label = null)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        var clean = folderPath.Trim().TrimEnd('\\');
        if (clean.Length == 2 && clean[1] == ':') clean += "\\";
        var display = string.IsNullOrWhiteSpace(label)
            ? (Path.GetFileName(clean.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf : clean)
            : label.Trim();

        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO pinned_folders (folder_path, label, sort_order, pinned_utc)
                VALUES ($p, $l, (SELECT COALESCE(MAX(sort_order), -1) + 1 FROM pinned_folders), $ts)
                ON CONFLICT(folder_path) DO UPDATE SET label = excluded.label;
                """;
            cmd.Parameters.AddWithValue("$p", clean);
            cmd.Parameters.AddWithValue("$l", display);
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public void UnpinFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        var clean = folderPath.Trim().TrimEnd('\\');
        if (clean.Length == 2 && clean[1] == ':') clean += "\\";
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM pinned_folders WHERE LOWER(folder_path) = LOWER($p);";
            cmd.Parameters.AddWithValue("$p", clean);
            cmd.ExecuteNonQuery();
        }
    }

    public string GetFolderNote(string folderPath)
    {
        var norm = NormalizePath(folderPath);
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT note_text FROM folder_notes WHERE folder_path = $p;";
            cmd.Parameters.AddWithValue("$p", norm);
            return cmd.ExecuteScalar() is string s ? s : "";
        }
    }

    public void SetFolderNote(string folderPath, string noteText)
    {
        var norm = NormalizePath(folderPath);
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(noteText))
            {
                cmd.CommandText = "DELETE FROM folder_notes WHERE folder_path = $p;";
                cmd.Parameters.AddWithValue("$p", norm);
            }
            else
            {
                cmd.CommandText = """
                    INSERT INTO folder_notes (folder_path, note_text, updated_utc)
                    VALUES ($p, $t, $ts)
                    ON CONFLICT(folder_path) DO UPDATE SET
                        note_text = excluded.note_text,
                        updated_utc = excluded.updated_utc;
                    """;
                cmd.Parameters.AddWithValue("$p", norm);
                cmd.Parameters.AddWithValue("$t", noteText);
                cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            }
            cmd.ExecuteNonQuery();
        }
    }

    public long UpsertClipboardEntry(
        string text,
        string sourceApp = "",
        bool pin = false,
        string label = "",
        int maxUnpinned = 150)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        var hash = ComputeSha256Hex(text);
        var nowIso = DateTime.UtcNow.ToString("O");
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    INSERT INTO clipboard_history (content_hash, text_content, is_pinned, label, source_app, use_count, created_utc)
                    VALUES ($h, $t, $p, $l, $s, 0, $ts)
                    ON CONFLICT(content_hash) DO UPDATE SET
                        created_utc = excluded.created_utc,
                        is_pinned = MAX(is_pinned, excluded.is_pinned),
                        label = CASE WHEN excluded.label != '' THEN excluded.label ELSE label END,
                        source_app = CASE WHEN excluded.source_app != '' THEN excluded.source_app ELSE source_app END;
                    """;
                cmd.Parameters.AddWithValue("$h", hash);
                cmd.Parameters.AddWithValue("$t", text);
                cmd.Parameters.AddWithValue("$p", pin ? 1 : 0);
                cmd.Parameters.AddWithValue("$l", label.Trim());
                cmd.Parameters.AddWithValue("$s", sourceApp.Trim());
                cmd.Parameters.AddWithValue("$ts", nowIso);
                cmd.ExecuteNonQuery();
            }

            long id = 0;
            using (var idCmd = conn.CreateCommand())
            {
                idCmd.CommandText = "SELECT id FROM clipboard_history WHERE content_hash = $h;";
                idCmd.Parameters.AddWithValue("$h", hash);
                var scalar = idCmd.ExecuteScalar();
                if (scalar is long l) id = l;
            }

            // Trim oldest unpinned entries beyond cap while never deleting pinned Cosmic Snippets
            if (maxUnpinned > 0)
            {
                using var trimCmd = conn.CreateCommand();
                trimCmd.CommandText = """
                    DELETE FROM clipboard_history
                    WHERE is_pinned = 0 AND id NOT IN (
                        SELECT id FROM clipboard_history
                        WHERE is_pinned = 0
                        ORDER BY created_utc DESC
                        LIMIT $cap
                    );
                    """;
                trimCmd.Parameters.AddWithValue("$cap", maxUnpinned);
                trimCmd.ExecuteNonQuery();
            }

            return id;
        }
    }

    public List<ClipboardEntry> GetClipboardHistory(string? query = null, bool pinnedOnly = false, int limit = 150)
    {
        var items = new List<ClipboardEntry>();
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();

            var conditions = new List<string>();
            if (pinnedOnly)
                conditions.Add("is_pinned = 1");

            if (!string.IsNullOrWhiteSpace(query))
            {
                conditions.Add("(LOWER(text_content) LIKE $q OR LOWER(label) LIKE $q OR LOWER(source_app) LIKE $q)");
                cmd.Parameters.AddWithValue("$q", $"%{query.Trim().ToLowerInvariant()}%");
            }

            var where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";
            cmd.CommandText = $"""
                SELECT id, text_content, is_pinned, label, source_app, created_utc, use_count
                FROM clipboard_history
                {where}
                ORDER BY is_pinned DESC, created_utc DESC
                LIMIT $lim;
                """;
            cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 500));

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var dt = DateTime.TryParse(r.GetString(5), out var parsed)
                    ? parsed.ToUniversalTime()
                    : DateTime.UtcNow;
                items.Add(new ClipboardEntry(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetInt32(2) != 0,
                    r.GetString(3),
                    r.GetString(4),
                    dt,
                    r.GetInt32(6)));
            }
        }
        return items;
    }

    public void SetClipboardPinned(long id, bool pinned)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE clipboard_history SET is_pinned = $p WHERE id = $id;";
            cmd.Parameters.AddWithValue("$p", pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void SetClipboardLabel(long id, string label)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE clipboard_history SET label = $l WHERE id = $id;";
            cmd.Parameters.AddWithValue("$l", label.Trim());
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void RecordClipboardUse(long id)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE clipboard_history SET use_count = use_count + 1, created_utc = $ts WHERE id = $id;";
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public void DeleteClipboardEntry(long id)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM clipboard_history WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    public int ClearUnpinnedClipboardHistory()
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM clipboard_history WHERE is_pinned = 0;";
            return cmd.ExecuteNonQuery();
        }
    }

    public List<PinnedAppRecord> GetPinnedApps()
    {
        var list = new List<PinnedAppRecord>();
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT aumid, display_name, sort_order FROM pinned_apps ORDER BY sort_order ASC, pinned_utc ASC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new PinnedAppRecord(r.GetString(0), r.GetString(1), r.GetInt32(2)));
        }
        return list;
    }

    public void PinApp(string appUserModelId, string displayName)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return;
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO pinned_apps (aumid, display_name, sort_order, pinned_utc)
                VALUES ($a, $n, (SELECT COALESCE(MAX(sort_order), -1) + 1 FROM pinned_apps), $ts)
                ON CONFLICT(aumid) DO UPDATE SET display_name = excluded.display_name;
                """;
            cmd.Parameters.AddWithValue("$a", appUserModelId);
            cmd.Parameters.AddWithValue("$n", displayName);
            cmd.Parameters.AddWithValue("$ts", DateTime.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public void UnpinApp(string appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return;
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM pinned_apps WHERE aumid = $a;";
            cmd.Parameters.AddWithValue("$a", appUserModelId);
            cmd.ExecuteNonQuery();
        }
    }

    public List<string> GetRecentLaunchedAppKeys(int limit = 6)
    {
        var list = new List<string>();
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT item_key FROM launch_history
                WHERE category = 'App'
                ORDER BY last_launched_utc DESC
                LIMIT $lim;
                """;
            cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 20));
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(r.GetString(0));
        }
        return list;
    }

    private static string ComputeSha256Hex(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static string NormalizePath(string path) =>
        string.IsNullOrWhiteSpace(path) ? "" : path.Trim().TrimEnd('\\', '/').ToLowerInvariant();

    public void Dispose()
    {
    }
}
