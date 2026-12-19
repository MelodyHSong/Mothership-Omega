using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class WorkspaceSessionState
{
    [JsonPropertyName("layoutMode")] public string LayoutMode { get; set; } = "split";
    [JsonPropertyName("dualPane")] public bool DualPane { get; set; }
    [JsonPropertyName("leftExplorerTabs")] public List<string> LeftExplorerTabs { get; set; } = [];
    [JsonPropertyName("leftExplorerActiveIndex")] public int LeftExplorerActiveIndex { get; set; }
    [JsonPropertyName("rightExplorerTabs")] public List<string> RightExplorerTabs { get; set; } = [];
    [JsonPropertyName("rightExplorerActiveIndex")] public int RightExplorerActiveIndex { get; set; }
    [JsonPropertyName("forgeWorkspaceRoot")] public string ForgeWorkspaceRoot { get; set; } = "";
    [JsonPropertyName("forgeOpenFiles")] public List<string> ForgeOpenFiles { get; set; } = [];
    [JsonPropertyName("forgeActiveFile")] public string ForgeActiveFile { get; set; } = "";
}

public static class WorkspaceSessionStore
{
    private const string SettingKey = "workspace_session_json";
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static WorkspaceSessionState? Load(MothershipDatabase db)
    {
        var raw = db.GetSetting(SettingKey, "");
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize<WorkspaceSessionState>(raw, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(MothershipDatabase db, WorkspaceSessionState state)
    {
        db.SetSetting(SettingKey, JsonSerializer.Serialize(state, JsonOpts));
    }
}
