using Microsoft.Data.Sqlite;

namespace Mothership.Core;

public sealed record LaunchHistoryEntry(string ItemKey, string Category, string Title, int LaunchCount, DateTime LastLaunchedUtc);

public sealed record ItemTagRecord(string Path, string TagName, string TagColor);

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

    private static string NormalizePath(string path) =>
        string.IsNullOrWhiteSpace(path) ? "" : path.Trim().TrimEnd('\\', '/').ToLowerInvariant();

    public void Dispose()
    {
    }
}
