using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mothership.Core;

/// <summary>
/// Syncs retro CRT phosphor bloom (experimental.retroTerminalEffect), Acrylic translucency,
/// and custom PNG background watermark into the Windows Terminal Møthership Ω profile.
/// </summary>
public static class WindowsTerminalSyncService
{
    private const string ProfileGuid = "{e94f4d8e-7b21-4c9a-9f12-03a900f80001}";

    public static (bool Success, string Message) SyncRetroAndGlassToWindowsTerminal(AppearanceSettings appearance)
    {
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(localApp, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
            Path.Combine(localApp, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
            Path.Combine(localApp, "Microsoft", "Windows Terminal", "settings.json"),
        };

        var settingsPath = candidates.FirstOrDefault(File.Exists);
        if (settingsPath is null)
            return (false, "Windows Terminal settings.json was not found.");

        try
        {
            File.Copy(settingsPath, settingsPath + ".mothership.crt.bak", overwrite: true);

            var docOpts = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var root = JsonNode.Parse(File.ReadAllText(settingsPath), documentOptions: docOpts) as JsonObject;
            if (root is null)
                return (false, "Could not parse Windows Terminal settings.json.");

            JsonArray? list = root["profiles"] is JsonArray arr ? arr : root["profiles"]?["list"] as JsonArray;
            if (list is null)
                return (false, "Windows Terminal profiles list not found.");

            JsonObject? target = null;
            foreach (var item in list)
            {
                if (item is JsonObject obj)
                {
                    var guid = obj["guid"]?.GetValue<string>() ?? "";
                    var name = obj["name"]?.GetValue<string>() ?? "";
                    if (guid.Equals(ProfileGuid, StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("thership", StringComparison.OrdinalIgnoreCase))
                    {
                        target = obj;
                        break;
                    }
                }
            }

            if (target is null)
                return (false, "Møthership Ω Windows Terminal profile not found (run install.bat first).");

            target["experimental.retroTerminalEffect"] = appearance.TerminalRetroCrt;
            bool useAcrylic = appearance.Backdrop.Equals("Acrylic", StringComparison.OrdinalIgnoreCase);
            target["useAcrylic"] = useAcrylic;
            target["opacity"] = appearance.Backdrop.Equals("Solid", StringComparison.OrdinalIgnoreCase)
                ? 100
                : (int)Math.Round(Math.Clamp(appearance.GlassOpacity * 100.0, 50, 100));

            if (appearance.WatermarkEnabled)
            {
                var wmPath = appearance.ResolveWatermarkPath();
                if (File.Exists(wmPath))
                {
                    target["backgroundImage"] = wmPath;
                    target["backgroundImageOpacity"] = Math.Round(Math.Clamp(appearance.WatermarkOpacity, 0.03, 0.40), 2);
                    target["backgroundImageStretchMode"] = "none";
                    target["backgroundImageAlignment"] = appearance.WatermarkAlignment switch
                    {
                        "Center" => "center",
                        "TopRight" => "topRight",
                        _ => "bottomRight",
                    };
                }
            }
            else
            {
                target.Remove("backgroundImage");
            }

            var writeOpts = new JsonSerializerOptions { WriteIndented = true };
            File.WriteAllText(settingsPath, root.ToJsonString(writeOpts) + Environment.NewLine);
            return (true, $"Synced Retro CRT ({(appearance.TerminalRetroCrt ? "ON" : "OFF")}), Acrylic & Watermark to Windows Terminal!");
        }
        catch (Exception ex)
        {
            return (false, $"Windows Terminal sync failed: {ex.Message}");
        }
    }
}
