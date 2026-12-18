using Microsoft.Data.Sqlite;

namespace Mothership.Core;

public sealed record LaunchHistoryEntry(string ItemKey, string Category, string Title, int LaunchCount, DateTime LastLaunchedUtc);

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

    public void Dispose()
    {
    }
}
