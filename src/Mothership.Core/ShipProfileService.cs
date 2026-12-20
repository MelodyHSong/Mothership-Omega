using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mothership.Core;

public sealed class ShipProfileManifest
{
    [JsonPropertyName("format")] public string Format { get; set; } = "mothership-profile";
    [JsonPropertyName("formatVersion")] public string FormatVersion { get; set; } = "1.0";
    [JsonPropertyName("appVersion")] public string AppVersion { get; set; } = "1.3.0";
    [JsonPropertyName("exportedUtc")] public string ExportedUtc { get; set; } = DateTime.UtcNow.ToString("O");
    [JsonPropertyName("includesDock")] public bool IncludesDock { get; set; }
    [JsonPropertyName("watermarkFileName")] public string WatermarkFileName { get; set; } = "";
}

public sealed record ShipProfileTransferSummary(
    bool Success,
    int ThemeCount,
    int WidgetCount,
    int SettingCount,
    string Message);

/// <summary>
/// Portable .mship-profile.zip exporter &amp; importer bundling custom themes, widgets,
/// appearance/sidebar/routines/audio profiles, config.json, optional dock.json, and custom watermark PNG.
/// </summary>
public static class ShipProfileService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private static readonly string[] ExportedSettingKeys =
    [
        "theme",
        "appearance_json",
        "sidebar_json",
        "workspace_routines_json",
        "audio_profiles_json",
        "jiggler_config_json",
        "deck_layout",
        "dual_pane",
    ];

    public static ShipProfileTransferSummary ExportProfile(MothershipDatabase db, string zipPath, bool includeDockedWorkspaces = false)
    {
        try
        {
            var dir = Path.GetDirectoryName(zipPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            if (File.Exists(zipPath))
                File.Delete(zipPath);

            int themes = 0, widgets = 0, settings = 0;
            var appearance = DeckCustomizationStore.LoadAppearance(db);
            string wmName = "";

            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

            // 1. Export SQLite user settings
            var dbMap = new Dictionary<string, string>();
            foreach (var key in ExportedSettingKeys)
            {
                var val = db.GetSetting(key, "");
                if (!string.IsNullOrWhiteSpace(val))
                {
                    dbMap[key] = val;
                    settings++;
                }
            }
            WriteJsonEntry(zip, "db_settings.json", dbMap);

            // 2. Export themes/*.json
            if (Directory.Exists(MothershipPaths.ThemesDir))
            {
                foreach (var file in Directory.EnumerateFiles(MothershipPaths.ThemesDir, "*.json"))
                {
                    zip.CreateEntryFromFile(file, $"themes/{Path.GetFileName(file)}", CompressionLevel.Optimal);
                    themes++;
                }
            }

            // 3. Export widgets/*.json and sideloaded widgets/custom/**/*
            if (Directory.Exists(MothershipPaths.WidgetsDir))
            {
                foreach (var file in Directory.EnumerateFiles(MothershipPaths.WidgetsDir, "*.json"))
                {
                    zip.CreateEntryFromFile(file, $"widgets/{Path.GetFileName(file)}", CompressionLevel.Optimal);
                    widgets++;
                }

                if (Directory.Exists(MothershipPaths.CustomWidgetsDir))
                {
                    foreach (var file in Directory.EnumerateFiles(MothershipPaths.CustomWidgetsDir, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(MothershipPaths.CustomWidgetsDir, file).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, $"widgets/custom/{rel}", CompressionLevel.Optimal);
                        if (Path.GetFileName(file).Equals("widget.json", StringComparison.OrdinalIgnoreCase))
                            widgets++;
                    }
                }
            }

            // 4. Export config.json & optional dock.json
            if (File.Exists(MothershipPaths.ConfigJson))
                zip.CreateEntryFromFile(MothershipPaths.ConfigJson, "config.json", CompressionLevel.Optimal);
            if (includeDockedWorkspaces && File.Exists(MothershipPaths.DockJson))
                zip.CreateEntryFromFile(MothershipPaths.DockJson, "dock.json", CompressionLevel.Optimal);

            // 5. Export custom watermark PNG if outside built-in assets
            if (!string.IsNullOrWhiteSpace(appearance.WatermarkImagePath) && File.Exists(appearance.WatermarkImagePath))
            {
                wmName = Path.GetFileName(appearance.WatermarkImagePath);
                zip.CreateEntryFromFile(appearance.WatermarkImagePath, $"watermark/{wmName}", CompressionLevel.Optimal);
            }

            var manifest = new ShipProfileManifest
            {
                AppVersion = UpdateCheckService.GetCurrentVersionString(),
                IncludesDock = includeDockedWorkspaces,
                WatermarkFileName = wmName,
            };
            WriteJsonEntry(zip, "manifest.json", manifest);

            return new ShipProfileTransferSummary(
                true, themes, widgets, settings,
                $"Exported {themes} theme(s), {widgets} widget(s), {settings} setting groups -> {Path.GetFileName(zipPath)}");
        }
        catch (Exception ex)
        {
            return new ShipProfileTransferSummary(false, 0, 0, 0, $"Export failed: {ex.Message}");
        }
    }

    public static ShipProfileTransferSummary ImportProfile(MothershipDatabase db, string zipPath, string? overrideTargetRoot = null)
    {
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
            return new ShipProfileTransferSummary(false, 0, 0, 0, "Profile archive not found.");

        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            var manifestEntry = zip.GetEntry("manifest.json");
            if (manifestEntry is null)
                return new ShipProfileTransferSummary(false, 0, 0, 0, "Invalid profile archive (missing manifest.json).");

            ShipProfileManifest? manifest;
            using (var sr = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                manifest = JsonSerializer.Deserialize<ShipProfileManifest>(sr.ReadToEnd(), JsonOpts);

            if (manifest is null || !manifest.Format.Equals("mothership-profile", StringComparison.OrdinalIgnoreCase))
                return new ShipProfileTransferSummary(false, 0, 0, 0, "Unrecognized profile format.");

            int themes = 0, widgets = 0, settings = 0;

            var targetThemesDir = overrideTargetRoot is not null ? Path.Combine(overrideTargetRoot, "themes") : MothershipPaths.ThemesDir;
            var targetWidgetsDir = overrideTargetRoot is not null ? Path.Combine(overrideTargetRoot, "widgets") : MothershipPaths.WidgetsDir;
            var targetConfigJson = overrideTargetRoot is not null ? Path.Combine(overrideTargetRoot, "config.json") : MothershipPaths.ConfigJson;
            var targetDockJson = overrideTargetRoot is not null ? Path.Combine(overrideTargetRoot, "dock.json") : MothershipPaths.DockJson;
            var targetWatermarksDir = overrideTargetRoot is not null ? Path.Combine(overrideTargetRoot, "watermarks") : Path.Combine(MothershipPaths.AppDataDir, "watermarks");

            Directory.CreateDirectory(targetThemesDir);
            Directory.CreateDirectory(targetWidgetsDir);

            string? importedWatermarkPath = null;

            foreach (var entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                var norm = entry.FullName.Replace('\\', '/');

                if (norm.StartsWith("themes/", StringComparison.OrdinalIgnoreCase) && norm.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var dest = Path.Combine(targetThemesDir, Path.GetFileName(entry.Name));
                    entry.ExtractToFile(dest, overwrite: true);
                    themes++;
                }
                else if (norm.StartsWith("widgets/custom/", StringComparison.OrdinalIgnoreCase))
                {
                    var rel = norm["widgets/custom/".Length..];
                    if (rel.Contains("..", StringComparison.Ordinal)) continue;
                    var dest = Path.Combine(targetWidgetsDir, "custom", rel.Replace('/', Path.DirectorySeparatorChar));
                    var parent = Path.GetDirectoryName(dest);
                    if (!string.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
                    entry.ExtractToFile(dest, overwrite: true);
                    if (Path.GetFileName(dest).Equals("widget.json", StringComparison.OrdinalIgnoreCase))
                        widgets++;
                }
                else if (norm.StartsWith("widgets/", StringComparison.OrdinalIgnoreCase) && norm.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    var dest = Path.Combine(targetWidgetsDir, Path.GetFileName(entry.Name));
                    entry.ExtractToFile(dest, overwrite: true);
                    widgets++;
                }
                else if (norm.StartsWith("watermark/", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(targetWatermarksDir);
                    var dest = Path.Combine(targetWatermarksDir, Path.GetFileName(entry.Name));
                    entry.ExtractToFile(dest, overwrite: true);
                    importedWatermarkPath = dest;
                }
                else if (norm.Equals("config.json", StringComparison.OrdinalIgnoreCase))
                {
                    entry.ExtractToFile(targetConfigJson, overwrite: true);
                }
                else if (norm.Equals("dock.json", StringComparison.OrdinalIgnoreCase))
                {
                    entry.ExtractToFile(targetDockJson, overwrite: true);
                }
            }

            var dbEntry = zip.GetEntry("db_settings.json");
            if (dbEntry is not null)
            {
                using var sr = new StreamReader(dbEntry.Open(), Encoding.UTF8);
                var dbMap = JsonSerializer.Deserialize<Dictionary<string, string>>(sr.ReadToEnd(), JsonOpts);
                if (dbMap is not null)
                {
                    foreach (var kv in dbMap)
                    {
                        if (!ExportedSettingKeys.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                            continue;
                        db.SetSetting(kv.Key, kv.Value);
                        settings++;
                    }
                }
            }

            // Remap imported custom watermark path cleanly to this PC's AppData watermarks folder
            if (!string.IsNullOrWhiteSpace(importedWatermarkPath) && File.Exists(importedWatermarkPath))
            {
                var app = DeckCustomizationStore.LoadAppearance(db);
                app.WatermarkImagePath = importedWatermarkPath;
                DeckCustomizationStore.SaveAppearance(db, app);
            }

            return new ShipProfileTransferSummary(
                true, themes, widgets, settings,
                $"Imported {themes} theme(s), {widgets} widget(s), {settings} setting groups!");
        }
        catch (Exception ex)
        {
            return new ShipProfileTransferSummary(false, 0, 0, 0, $"Import failed: {ex.Message}");
        }
    }

    private static void WriteJsonEntry<T>(ZipArchive zip, string entryName, T payload)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        sw.Write(JsonSerializer.Serialize(payload, JsonOpts));
    }
}
