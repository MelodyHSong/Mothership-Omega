using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mothership.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace Mothership.Audio;

public sealed record AudioDeviceInfo(
    string Id,
    string FriendlyName,
    string DeviceKind, // "Output" | "Input"
    bool IsDefault);

public sealed record AudioSessionInfo(
    string SessionKey,
    uint ProcessId,
    string AppName,
    float Volume,     // 0.0 .. 1.0
    bool IsMuted,
    float PeakLevel,  // 0.0 .. 1.0
    bool IsSystemSounds);

public sealed class AudioProfile
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [JsonPropertyName("name")] public string Name { get; set; } = "Cozy";
    [JsonPropertyName("icon")] public string Icon { get; set; } = "🎧";
    [JsonPropertyName("outputDeviceId")] public string OutputDeviceId { get; set; } = "";
    [JsonPropertyName("outputDeviceName")] public string OutputDeviceName { get; set; } = "";
    [JsonPropertyName("masterVolume")] public int MasterVolume { get; set; } = 50;
    [JsonPropertyName("micMuted")] public bool MicMuted { get; set; }
}

public sealed record AudioQuickSnapshot(
    int MasterVolumePercent,
    bool IsMasterMuted,
    float MasterPeak,
    int MicVolumePercent,
    bool IsMicMuted,
    bool HasMic);

public sealed record AudioSnapshot(
    string DefaultOutputId,
    string DefaultOutputName,
    int MasterVolumePercent,
    bool IsMasterMuted,
    float MasterPeak,
    string DefaultInputId,
    string DefaultInputName,
    int MicVolumePercent,
    bool IsMicMuted,
    bool HasMic,
    List<AudioDeviceInfo> OutputDevices,
    List<AudioDeviceInfo> InputDevices,
    List<AudioSessionInfo> Sessions);

/// <summary>
/// Native Windows Core Audio (WASAPI) controller for master output, microphone gain/mute,
/// instant default device switching, per-app volume mixing, and saved Cozy Audio Profiles.
/// </summary>
public sealed class AudioControlService : IMMNotificationClient, IDisposable
{
    private const string ProfilesSettingKey = "audio_profiles_json";
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly MothershipDatabase? _db;
    private readonly MMDeviceEnumerator _enumerator;
    private readonly Lock _lock = new();
    private readonly Dictionary<uint, string> _pidNameCache = new();
    private bool _disposed;

    public event EventHandler? AudioStateChanged;

    public AudioControlService(MothershipDatabase? db = null)
    {
        _db = db;
        // Construct MMDeviceEnumerator on an MTA thread so background Task.Run polls
        // never marshal COM calls back across apartments onto the WPF STA UI thread!
        _enumerator = Task.Run(() => new MMDeviceEnumerator()).GetAwaiter().GetResult();
        try { _enumerator.RegisterEndpointNotificationCallback(this); } catch { }
    }

    /// <summary>
    /// Ultra-fast snapshot reading only default render/capture endpoints (no device/session enumeration).
    /// Safe to call from background threads for status-bar pill & floating pill updates.
    /// </summary>
    public AudioQuickSnapshot CaptureQuickMasterSnapshot()
    {
        int masterVol = 0, micVol = 0;
        bool masterMuted = false, micMuted = false, hasMic = false;
        float masterPeak = 0f;

        lock (_lock)
        {
            if (_disposed)
                return new AudioQuickSnapshot(0, false, 0f, 0, false, false);

            try
            {
                using var defOut = TryGetDefaultDevice(DataFlow.Render);
                if (defOut is not null)
                {
                    masterVol = (int)Math.Round(defOut.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                    masterMuted = defOut.AudioEndpointVolume.Mute;
                    try { masterPeak = Math.Clamp(defOut.AudioMeterInformation.MasterPeakValue, 0f, 1f); } catch { }
                }
            }
            catch { }

            try
            {
                using var defIn = TryGetDefaultDevice(DataFlow.Capture);
                if (defIn is not null)
                {
                    hasMic = true;
                    micVol = (int)Math.Round(defIn.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                    micMuted = defIn.AudioEndpointVolume.Mute;
                }
            }
            catch { }
        }

        return new AudioQuickSnapshot(masterVol, masterMuted, masterPeak, micVol, micMuted, hasMic);
    }

    public AudioSnapshot CaptureSnapshot(bool includeSessions = true)
    {
        var outputs = new List<AudioDeviceInfo>();
        var inputs = new List<AudioDeviceInfo>();
        var sessions = new List<AudioSessionInfo>();

        string defOutId = "", defOutName = "No Output Device";
        int masterVol = 0;
        bool masterMuted = false;
        float masterPeak = 0f;

        string defInId = "", defInName = "No Microphone";
        int micVol = 0;
        bool micMuted = false;
        bool hasMic = false;

        lock (_lock)
        {
            if (_disposed)
            {
                return new AudioSnapshot(defOutId, defOutName, masterVol, masterMuted, masterPeak,
                    defInId, defInName, micVol, micMuted, hasMic, outputs, inputs, sessions);
            }

            try
            {
                using var defOut = TryGetDefaultDevice(DataFlow.Render);
                if (defOut is not null)
                {
                    defOutId = defOut.ID;
                    defOutName = defOut.FriendlyName;
                    try
                    {
                        masterVol = (int)Math.Round(defOut.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                        masterMuted = defOut.AudioEndpointVolume.Mute;
                    }
                    catch { }
                    try
                    {
                        masterPeak = Math.Clamp(defOut.AudioMeterInformation.MasterPeakValue, 0f, 1f);
                    }
                    catch { }

                    if (includeSessions)
                        CollectSessions(defOut, sessions);
                }
            }
            catch { }

            try
            {
                foreach (var dev in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    using (dev)
                    {
                        outputs.Add(new AudioDeviceInfo(
                            dev.ID,
                            dev.FriendlyName,
                            "Output",
                            string.Equals(dev.ID, defOutId, StringComparison.OrdinalIgnoreCase)));
                    }
                }
            }
            catch { }

            try
            {
                using var defIn = TryGetDefaultDevice(DataFlow.Capture);
                if (defIn is not null)
                {
                    hasMic = true;
                    defInId = defIn.ID;
                    defInName = defIn.FriendlyName;
                    try
                    {
                        micVol = (int)Math.Round(defIn.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                        micMuted = defIn.AudioEndpointVolume.Mute;
                    }
                    catch { }
                }
            }
            catch { }

            try
            {
                foreach (var dev in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                {
                    using (dev)
                    {
                        inputs.Add(new AudioDeviceInfo(
                            dev.ID,
                            dev.FriendlyName,
                            "Input",
                            string.Equals(dev.ID, defInId, StringComparison.OrdinalIgnoreCase)));
                    }
                }
            }
            catch { }
        }

        return new AudioSnapshot(
            defOutId, defOutName, masterVol, masterMuted, masterPeak,
            defInId, defInName, micVol, micMuted, hasMic,
            outputs, inputs, sessions);
    }

    public void SetMasterVolume(int percent, bool notify = true)
    {
        float scalar = Math.Clamp(percent, 0, 100) / 100f;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Render);
            if (dev is null) return;
            try
            {
                dev.AudioEndpointVolume.MasterVolumeLevelScalar = scalar;
                if (percent > 0 && dev.AudioEndpointVolume.Mute)
                    dev.AudioEndpointVolume.Mute = false;
            }
            catch { }
        }
        if (notify)
            AudioStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public int StepMasterVolume(int deltaPercent)
    {
        int next = 0;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Render);
            if (dev is null) return 0;
            try
            {
                int cur = (int)Math.Round(dev.AudioEndpointVolume.MasterVolumeLevelScalar * 100f);
                next = Math.Clamp(cur + deltaPercent, 0, 100);
                dev.AudioEndpointVolume.MasterVolumeLevelScalar = next / 100f;
                if (deltaPercent > 0 && dev.AudioEndpointVolume.Mute)
                    dev.AudioEndpointVolume.Mute = false;
            }
            catch { }
        }
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
        return next;
    }

    public bool ToggleMasterMute()
    {
        bool muted = false;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Render);
            if (dev is null) return false;
            try
            {
                muted = !dev.AudioEndpointVolume.Mute;
                dev.AudioEndpointVolume.Mute = muted;
            }
            catch { }
        }
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
        return muted;
    }

    public void SetMicVolume(int percent, bool notify = true)
    {
        float scalar = Math.Clamp(percent, 0, 100) / 100f;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Capture);
            if (dev is null) return;
            try
            {
                dev.AudioEndpointVolume.MasterVolumeLevelScalar = scalar;
            }
            catch { }
        }
        if (notify)
            AudioStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool SetMicMuted(bool muted)
    {
        bool actual = muted;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Capture);
            if (dev is null) return false;
            try
            {
                dev.AudioEndpointVolume.Mute = muted;
                actual = dev.AudioEndpointVolume.Mute;
            }
            catch { }
        }
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
        return actual;
    }

    public bool ToggleMicMute()
    {
        bool muted = false;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Capture);
            if (dev is null) return false;
            try
            {
                muted = !dev.AudioEndpointVolume.Mute;
                dev.AudioEndpointVolume.Mute = muted;
            }
            catch { }
        }
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
        return muted;
    }

    public bool SwitchDefaultDevice(string deviceId)
    {
        bool ok = CoreAudioPolicyConfig.SetDefaultEndpoint(deviceId);
        if (ok)
            AudioStateChanged?.Invoke(this, EventArgs.Empty);
        return ok;
    }

    public void SetSessionVolume(uint processId, bool isSystemSounds, int percent)
    {
        float scalar = Math.Clamp(percent, 0, 100) / 100f;
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Render);
            if (dev is null) return;
            try
            {
                var mgr = dev.AudioSessionManager;
                var list = mgr.Sessions;
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if ((isSystemSounds && s.IsSystemSoundsSession) || (!isSystemSounds && s.GetProcessID == processId))
                        s.SimpleAudioVolume.Volume = scalar;
                }
            }
            catch { }
        }
    }

    public void SetSessionMuted(uint processId, bool isSystemSounds, bool muted)
    {
        lock (_lock)
        {
            using var dev = TryGetDefaultDevice(DataFlow.Render);
            if (dev is null) return;
            try
            {
                var mgr = dev.AudioSessionManager;
                var list = mgr.Sessions;
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    if ((isSystemSounds && s.IsSystemSoundsSession) || (!isSystemSounds && s.GetProcessID == processId))
                        s.SimpleAudioVolume.Mute = muted;
                }
            }
            catch { }
        }
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------------
    // COZY AUDIO PROFILES (PERSISTED IN SQLITE)
    // ------------------------------------------------------------------
    public List<AudioProfile> LoadProfiles()
    {
        if (_db is null) return DefaultProfiles();
        var raw = _db.GetSetting(ProfilesSettingKey, "");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<AudioProfile>>(raw, JsonOpts);
                if (list is { Count: > 0 })
                    return list;
            }
            catch { }
        }
        return DefaultProfiles();
    }

    public void SaveProfiles(List<AudioProfile> profiles)
    {
        _db?.SetSetting(ProfilesSettingKey, JsonSerializer.Serialize(profiles, JsonOpts));
    }

    public AudioProfile CaptureCurrentAsProfile(string name, string icon = "🎧")
    {
        var snap = CaptureSnapshot(includeSessions: false);
        var profile = new AudioProfile
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Custom Profile" : name.Trim(),
            Icon = string.IsNullOrWhiteSpace(icon) ? "🎧" : icon.Trim(),
            OutputDeviceId = snap.DefaultOutputId,
            OutputDeviceName = snap.DefaultOutputName,
            MasterVolume = snap.MasterVolumePercent,
            MicMuted = snap.IsMicMuted,
        };
        var list = LoadProfiles();
        list.Add(profile);
        SaveProfiles(list);
        return profile;
    }

    public void DeleteProfile(string id)
    {
        var list = LoadProfiles();
        list.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        SaveProfiles(list);
    }

    public void ApplyProfile(AudioProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.OutputDeviceId))
            SwitchDefaultDevice(profile.OutputDeviceId);
        SetMasterVolume(profile.MasterVolume);
        SetMicMuted(profile.MicMuted);
        AudioStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static List<AudioProfile> DefaultProfiles() =>
    [
        new AudioProfile { Id = "cozy", Name = "Cozy Focus", Icon = "☾", MasterVolume = 40, MicMuted = true },
        new AudioProfile { Id = "gaming", Name = "Gaming", Icon = "⚡", MasterVolume = 75, MicMuted = false },
        new AudioProfile { Id = "quiet", Name = "Night Whisper", Icon = "☆", MasterVolume = 20, MicMuted = true },
    ];

    private MMDevice? TryGetDefaultDevice(DataFlow flow)
    {
        try
        {
            if (!_enumerator.HasDefaultAudioEndpoint(flow, Role.Multimedia))
                return null;
            return _enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
        }
        catch
        {
            return null;
        }
    }

    private void CollectSessions(MMDevice renderDevice, List<AudioSessionInfo> target)
    {
        var byKey = new Dictionary<string, AudioSessionInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var sessions = renderDevice.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                try
                {
                    var s = sessions[i];
                    if (s.State == AudioSessionState.AudioSessionStateExpired)
                        continue;

                    bool isSys = s.IsSystemSoundsSession;
                    uint pid = s.GetProcessID;
                    string key = isSys ? "system-sounds" : $"pid:{pid}";
                    string appName = isSys ? "Windows System Sounds" : ResolveSessionAppName(s, pid);
                    float vol = Math.Clamp(s.SimpleAudioVolume.Volume, 0f, 1f);
                    bool muted = s.SimpleAudioVolume.Mute;
                    float peak = 0f;
                    try { peak = Math.Clamp(s.AudioMeterInformation.MasterPeakValue, 0f, 1f); } catch { }

                    if (byKey.TryGetValue(key, out var existing))
                    {
                        if (peak > existing.PeakLevel)
                            byKey[key] = existing with { PeakLevel = peak };
                    }
                    else
                    {
                        byKey[key] = new AudioSessionInfo(key, pid, appName, vol, muted, peak, isSys);
                    }
                }
                catch { }
            }
        }
        catch { }

        target.AddRange(byKey.Values
            .OrderByDescending(x => x.PeakLevel > 0.005f)
            .ThenBy(x => x.IsSystemSounds)
            .ThenBy(x => x.AppName, StringComparer.OrdinalIgnoreCase));
    }

    private string ResolveSessionAppName(AudioSessionControl session, uint pid)
    {
        var disp = session.DisplayName?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(disp) && !disp.StartsWith("@", StringComparison.Ordinal))
            return disp;

        if (pid > 0)
        {
            if (_pidNameCache.TryGetValue(pid, out var cached))
                return cached;
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                if (!string.IsNullOrWhiteSpace(proc.ProcessName))
                {
                    var pretty = char.ToUpperInvariant(proc.ProcessName[0]) + proc.ProcessName[1..];
                    if (_pidNameCache.Count > 128) _pidNameCache.Clear();
                    _pidNameCache[pid] = pretty;
                    return pretty;
                }
            }
            catch { }
        }
        return $"Audio App ({pid})";
    }

    // IMMNotificationClient callbacks (auto-refresh on headset plug/unplug or Windows default switch)
    public void OnDeviceStateChanged(string deviceId, DeviceState newState) => AudioStateChanged?.Invoke(this, EventArgs.Empty);
    public void OnDeviceAdded(string pwstrDeviceId) => AudioStateChanged?.Invoke(this, EventArgs.Empty);
    public void OnDeviceRemoved(string deviceId) => AudioStateChanged?.Invoke(this, EventArgs.Empty);
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => AudioStateChanged?.Invoke(this, EventArgs.Empty);
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _enumerator.UnregisterEndpointNotificationCallback(this); } catch { }
            try { _enumerator.Dispose(); } catch { }
        }
    }
}
