using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class DockProject
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
}

public sealed class RegisteredTool
{
    [JsonPropertyName("slug")] public string Slug { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "command";
    [JsonPropertyName("category")] public string Category { get; set; } = "Utilities";
    [JsonPropertyName("target")] public string Target { get; set; } = "";
    [JsonPropertyName("args")] public string Args { get; set; } = "";
    [JsonPropertyName("cwd")] public string Cwd { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
}

public sealed class ModuleManifest
{
    [JsonIgnore] public string Slug { get; set; } = "";
    [JsonIgnore] public string FolderPath { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("version")] public string Version { get; set; } = "1.0.0";
    [JsonPropertyName("runtime")] public string Runtime { get; set; } = "powershell";
    [JsonPropertyName("entry")] public string Entry { get; set; } = "";
    [JsonPropertyName("command")] public string? Command { get; set; }
    [JsonPropertyName("commands")] public List<string>? Commands { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("description")] public string Description { get; set; } = "";

    public IEnumerable<string> GetAllCommands()
    {
        if (Commands is { Count: > 0 })
            return Commands;
        if (!string.IsNullOrWhiteSpace(Command))
            return [Command];
        return [];
    }
}

public static class WorkspaceDataLoader
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed class DockRoot { [JsonPropertyName("projects")] public List<DockProject>? Projects { get; set; } }
    private sealed class ToolsRoot { [JsonPropertyName("tools")] public List<RegisteredTool>? Tools { get; set; } }

    public static List<DockProject> LoadDockedProjects()
    {
        try
        {
            if (!File.Exists(MothershipPaths.DockJson)) return [];
            var root = JsonSerializer.Deserialize<DockRoot>(File.ReadAllText(MothershipPaths.DockJson), JsonOpts);
            return root?.Projects ?? [];
        }
        catch { return []; }
    }

    public static void SaveDockedProjects(List<DockProject> projects)
    {
        var opts = new JsonSerializerOptions { WriteIndented = true };
        var payload = new DockRoot { Projects = projects };
        File.WriteAllText(MothershipPaths.DockJson, JsonSerializer.Serialize(payload, opts) + Environment.NewLine);
    }

    public static List<RegisteredTool> LoadTools()
    {
        try
        {
            if (!File.Exists(MothershipPaths.ToolsJson)) return [];
            var root = JsonSerializer.Deserialize<ToolsRoot>(File.ReadAllText(MothershipPaths.ToolsJson), JsonOpts);
            return root?.Tools ?? [];
        }
        catch { return []; }
    }

    public static List<ModuleManifest> LoadModules()
    {
        var list = new List<ModuleManifest>();
        if (!Directory.Exists(MothershipPaths.ModulesDir))
            return list;

        foreach (var dir in Directory.EnumerateDirectories(MothershipPaths.ModulesDir).OrderBy(d => d))
        {
            var slug = Path.GetFileName(dir);
            if (slug.StartsWith('_') || slug.StartsWith('.'))
                continue;
            var manifestPath = Path.Combine(dir, "module.json");
            if (!File.Exists(manifestPath))
                continue;
            try
            {
                var mod = JsonSerializer.Deserialize<ModuleManifest>(File.ReadAllText(manifestPath), JsonOpts);
                if (mod is not null)
                {
                    mod.Slug = slug;
                    mod.FolderPath = dir;
                    list.Add(mod);
                }
            }
            catch { }
        }
        return list;
    }
}
