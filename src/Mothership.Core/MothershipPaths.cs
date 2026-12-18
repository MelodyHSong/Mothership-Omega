namespace Mothership.Core;

public static class MothershipPaths
{
    private static string? _root;

    public static string Root => _root ??= ResolveRoot();

    public static string ThemesDir => Path.Combine(Root, "themes");
    public static string ModulesDir => Path.Combine(Root, "modules");
    public static string AssetsDir => Path.Combine(Root, "assets");
    public static string BootstrapScript => Path.Combine(Root, "bootstrap.ps1");
    public static string DockJson => Path.Combine(Root, "dock.json");
    public static string ToolsJson => Path.Combine(Root, "tools.json");
    public static string ConfigJson => Path.Combine(Root, "config.json");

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
