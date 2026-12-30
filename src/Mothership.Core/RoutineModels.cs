using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class WorkspaceRoutine
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("icon")] public string Icon { get; set; } = "✦";
    [JsonPropertyName("name")] public string Name { get; set; } = "New Scene";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("themeId")] public string ThemeId { get; set; } = "";
    [JsonPropertyName("audioProfile")] public string AudioProfile { get; set; } = "";
    [JsonPropertyName("explorerFolder")] public string ExplorerFolder { get; set; } = "";
    [JsonPropertyName("forgeFolder")] public string ForgeFolder { get; set; } = "";
    [JsonPropertyName("engageJiggler")] public bool EngageJiggler { get; set; }
    [JsonPropertyName("startFocusTimer")] public bool StartFocusTimer { get; set; }
    [JsonPropertyName("holodeckUrl")] public string HolodeckUrl { get; set; } = "";
    [JsonPropertyName("launchTargets")] public List<string> LaunchTargets { get; set; } = [];
}

public static class RoutineStore
{
    private const string SettingKey = "workspace_routines_json";
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static List<WorkspaceRoutine> Load(MothershipDatabase db)
    {
        try
        {
            var raw = db.GetSetting(SettingKey, "");
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var parsed = JsonSerializer.Deserialize<List<WorkspaceRoutine>>(raw, JsonOpts);
                if (parsed is not null)
                    return parsed;
            }
        }
        catch { }

        return BuildDefaultRoutines();
    }

    public static void Save(MothershipDatabase db, List<WorkspaceRoutine> routines)
    {
        db.SetSetting(SettingKey, JsonSerializer.Serialize(routines, JsonOpts));
    }

    public static List<WorkspaceRoutine> BuildDefaultRoutines() =>
    [
        new()
        {
            Id = "deep-focus",
            Icon = "🌱",
            Name = "Deep Focus",
            Description = "Calm lighting, Focus Terrarium timer, and Jiggler wake-lock",
            ThemeId = "bioluminescent-dusk",
            AudioProfile = "Cozy Focus",
            EngageJiggler = true,
            StartFocusTimer = true,
        },
        new()
        {
            Id = "creator-studio",
            Icon = "🎨",
            Name = "Creator Studio",
            Description = "Opens Desktop landing pad and sets warm creative theme",
            ThemeId = "nebula-peach",
            ExplorerFolder = "{HOME}\\Desktop",
            EngageJiggler = true,
        },
        new()
        {
            Id = "dev-bridge",
            Icon = "⚒",
            Name = "Dev Bridge",
            Description = "Lavender night theme with Explorer & Forge ready to code",
            ThemeId = "midnight-lavender",
            ExplorerFolder = "{HOME}\\Desktop",
        },
    ];
}
