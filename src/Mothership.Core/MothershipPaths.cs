namespace Mothership.Core;

/// <summary>
/// Resolves read-only application install paths (binaries, modules, assets, bootstrap.ps1)
/// separately from writable user-data paths (SQLite DB, themes, widgets, dock.json, config.json).
/// In dev/repo or portable mode (.portable marker or Mothership.sln present), user data stays
/// right in the app folder; in installed Windows mode, user data lives safely in %LOCALAPPDATA%\MothershipOmega
/// so upgrades never overwrite custom themes, widgets, or workspaces.
/// </summary>
public static class MothershipPaths
{
    private static string? _root;
    private static bool? _isPortableOrDev;
    private static bool _seeded;
    private static readonly Lock SeedLock = new();

    /// <summary>Read-only application install root (contains bootstrap.ps1, core/, modules/, assets/).</summary>
    public static string Root => _root ??= ResolveRoot();

    /// <summary>True when running from the source repo or a portable zip folder.</summary>
    public static bool IsPortableOrDev => _isPortableOrDev ??=
        File.Exists(Path.Combine(Root, "Mothership.sln")) ||
        File.Exists(Path.Combine(Root, ".portable"));

    public static string AppDataDir
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MothershipOmega");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Writable root for user-customizable JSONs, themes, and widgets.</summary>
    public static string UserConfigRoot
    {
        get
        {
            if (IsPortableOrDev)
                return Root;
            EnsureUserDataSeeded();
            return AppDataDir;
        }
    }

    public static string ModulesDir => Path.Combine(Root, "modules");
    public static string AssetsDir => Path.Combine(Root, "assets");
    public static string BootstrapScript => Path.Combine(Root, "bootstrap.ps1");

    public static string ThemesDir => Path.Combine(UserConfigRoot, "themes");
    public static string WidgetsDir => Path.Combine(UserConfigRoot, "widgets");
    public static string CustomWidgetsDir => Path.Combine(WidgetsDir, "custom");
    public static string DockJson => Path.Combine(UserConfigRoot, "dock.json");
    public static string ToolsJson => Path.Combine(UserConfigRoot, "tools.json");
    public static string ConfigJson => Path.Combine(UserConfigRoot, "config.json");

    public static string DatabasePath => Path.Combine(AppDataDir, "mothership.db");
    public static string LogPath => Path.Combine(AppDataDir, "command-deck.log");

    public static string ExpandTokens(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;
        return value
            .Replace("{ROOT}", Root, StringComparison.OrdinalIgnoreCase)
            .Replace("{HOME}", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureUserDataSeeded()
    {
        if (_seeded) return;
        lock (SeedLock)
        {
            if (_seeded) return;
            _seeded = true;
            try
            {
                var target = AppDataDir;
                SeedDirectoryIfMissing(Path.Combine(Root, "themes"), Path.Combine(target, "themes"));
                SeedDirectoryIfMissing(Path.Combine(Root, "widgets"), Path.Combine(target, "widgets"));
                SeedFileIfMissing(Path.Combine(Root, "dock.json"), Path.Combine(target, "dock.json"));
                SeedFileIfMissing(Path.Combine(Root, "tools.json"), Path.Combine(target, "tools.json"));
                SeedFileIfMissing(Path.Combine(Root, "config.json"), Path.Combine(target, "config.json"));
            }
            catch { }
        }
    }

    private static void SeedFileIfMissing(string src, string dst)
    {
        if (File.Exists(src) && !File.Exists(dst))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(src, dst, overwrite: false);
        }
    }

    private static void SeedDirectoryIfMissing(string srcDir, string dstDir)
    {
        if (!Directory.Exists(srcDir)) return;
        Directory.CreateDirectory(dstDir);
        foreach (var file in Directory.EnumerateFiles(srcDir))
        {
            var dst = Path.Combine(dstDir, Path.GetFileName(file));
            if (!File.Exists(dst))
                File.Copy(file, dst, overwrite: false);
        }
        foreach (var sub in Directory.EnumerateDirectories(srcDir))
        {
            SeedDirectoryIfMissing(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
        }
    }

    private static string ResolveRoot()
    {
        var candidates = new[]
        {
            AppContext.BaseDirectory,
            Environment.CurrentDirectory,
        };

        foreach (var start in candidates)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "bootstrap.ps1")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "themes")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return AppContext.BaseDirectory;
    }
}
