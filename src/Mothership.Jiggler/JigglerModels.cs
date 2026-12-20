using System.Text.Json;
using System.Text.Json.Serialization;
using Mothership.Core;

namespace Mothership.Jiggler;

public sealed class JigglerConfig
{
    [JsonPropertyName("intervalSeconds")] public int IntervalSeconds { get; set; } = 30;
    [JsonPropertyName("mode")] public string Mode { get; set; } = "subtle"; // subtle | zen | orbital | random
    [JsonPropertyName("smartActivityGuard")] public bool SmartActivityGuard { get; set; } = true;
    [JsonPropertyName("smartPauseThresholdSec")] public int SmartPauseThresholdSec { get; set; } = 5;
    [JsonPropertyName("wakeLockEnabled")] public bool WakeLockEnabled { get; set; } = true;
    [JsonPropertyName("stealthPixels")] public int StealthPixels { get; set; } = 1;
    [JsonPropertyName("orbitalRadius")] public int OrbitalRadius { get; set; } = 12;
    [JsonPropertyName("autoEngageOnLaunch")] public bool AutoEngageOnLaunch { get; set; } = false;
}

public sealed record JigglerLogEntry(
    string Timestamp,
    string Level,
    string Message);

public sealed record JigglerStatusSnapshot(
    bool IsEngaged,
    bool IsPulsing,
    bool IsGuardActive,
    int RemainingSeconds,
    double ProgressFraction,
    int PulseCount,
    TimeSpan Uptime,
    string LastPulseTime,
    string Mode,
    bool WakeLockEnabled,
    bool SmartActivityGuard,
    int IntervalSeconds);

public static class JigglerConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static JigglerConfig Load(MothershipDatabase db)
    {
        var raw = db.GetSetting("jiggler_json", "");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<JigglerConfig>(raw, JsonOpts);
                if (parsed is not null)
                {
                    parsed.IntervalSeconds = Math.Clamp(parsed.IntervalSeconds, 5, 300);
                    parsed.SmartPauseThresholdSec = Math.Clamp(parsed.SmartPauseThresholdSec, 2, 30);
                    parsed.StealthPixels = Math.Clamp(parsed.StealthPixels, 1, 8);
                    parsed.OrbitalRadius = Math.Clamp(parsed.OrbitalRadius, 4, 48);
                    return parsed;
                }
            }
            catch { }
        }
        return new JigglerConfig();
    }

    public static void Save(MothershipDatabase db, JigglerConfig config)
    {
        db.SetSetting("jiggler_json", JsonSerializer.Serialize(config, JsonOpts));
    }
}
