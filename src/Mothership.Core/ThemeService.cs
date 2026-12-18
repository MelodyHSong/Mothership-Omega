using System.Text.Json;

namespace Mothership.Core;

public sealed class ThemeService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly string _themesDir;
    private readonly Dictionary<string, ThemeDefinition> _themes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _sync = new();
    private FileSystemWatcher? _watcher;
    private Timer? _debounceTimer;

    public ThemeDefinition ActiveTheme { get; private set; } = new();
    public IReadOnlyList<ThemeDefinition> AvailableThemes
    {
        get
        {
            lock (_sync)
                return _themes.Values.OrderBy(t => t.Id == "bioluminescent-dusk" ? 0 : 1).ThenBy(t => t.Name).ToList();
        }
    }

    public event EventHandler<ThemeDefinition>? ThemeChanged;

    public ThemeService(string? themesDir = null, string defaultThemeId = "bioluminescent-dusk")
    {
        _themesDir = themesDir ?? MothershipPaths.ThemesDir;
        ReloadAll(defaultThemeId, notify: false);
        StartWatcher();
    }

    public bool SelectTheme(string themeId)
    {
        ThemeDefinition? chosen;
        lock (_sync)
        {
            if (!_themes.TryGetValue(themeId, out chosen))
                return false;
            ActiveTheme = chosen;
        }

        ThemeChanged?.Invoke(this, chosen);
        return true;
    }

    public void ReloadAll(string? preferredId = null, bool notify = true)
    {
        var targetId = preferredId ?? ActiveTheme.Id;
        var loaded = new Dictionary<string, ThemeDefinition>(StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(_themesDir))
        {
            foreach (var file in Directory.EnumerateFiles(_themesDir, "*.json"))
            {
                try
                {
                    var raw = File.ReadAllText(file);
                    var def = JsonSerializer.Deserialize<ThemeDefinition>(raw, JsonOpts);
                    if (def is not null)
                    {
                        if (string.IsNullOrWhiteSpace(def.Id))
                            def.Id = Path.GetFileNameWithoutExtension(file);
                        loaded[def.Id] = def;
                    }
                }
                catch
                {
                    // Skip partially written or malformed theme JSON while editing live
                }
            }
        }

        if (loaded.Count == 0)
        {
            var fallback = new ThemeDefinition();
            loaded[fallback.Id] = fallback;
        }

        ThemeDefinition active;
        lock (_sync)
        {
            _themes.Clear();
            foreach (var kv in loaded)
                _themes[kv.Key] = kv.Value;

            if (!string.IsNullOrWhiteSpace(targetId) && _themes.TryGetValue(targetId, out var found))
                active = found;
            else if (_themes.TryGetValue("bioluminescent-dusk", out var dusk))
                active = dusk;
            else
                active = _themes.Values.First();

            ActiveTheme = active;
        }

        if (notify)
            ThemeChanged?.Invoke(this, active);
    }

    private void StartWatcher()
    {
        if (!Directory.Exists(_themesDir))
            return;

        _watcher = new FileSystemWatcher(_themesDir, "*.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };

        void OnFsEvent(object? sender, FileSystemEventArgs e)
        {
            _debounceTimer?.Dispose();
            _debounceTimer = new Timer(_ => ReloadAll(ActiveTheme.Id, notify: true), null, 150, Timeout.Infinite);
        }

        _watcher.Changed += OnFsEvent;
        _watcher.Created += OnFsEvent;
        _watcher.Renamed += (s, e) => OnFsEvent(s, e);
    }

    public void Dispose()
    {
        _debounceTimer?.Dispose();
        _watcher?.Dispose();
    }
}
