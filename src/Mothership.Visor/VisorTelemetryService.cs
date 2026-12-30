using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mothership.Core;

namespace Mothership.Visor;

public enum LinkHealth
{
    Optimal,
    Marginal,
    Dropped,
}

public sealed class VisorSettingsDto
{
    [JsonPropertyName("target_fps")] public int TargetFps { get; set; } = 10;
    [JsonPropertyName("ping_target")] public string PingTarget { get; set; } = "8.8.8.8";
    [JsonPropertyName("ping_interval")] public double PingInterval { get; set; } = 0.8;
    [JsonPropertyName("latency_marginal_ms")] public double LatencyMarginalMs { get; set; } = 100.0;
}

public sealed class VisorKaomojisDto
{
    [JsonPropertyName("optimal")] public List<string> Optimal { get; set; } = [];
    [JsonPropertyName("marginal")] public List<string> Marginal { get; set; } = [];
    [JsonPropertyName("dropped")] public List<string> Dropped { get; set; } = [];
}

public sealed class VisorDataDto
{
    [JsonPropertyName("settings")] public VisorSettingsDto Settings { get; set; } = new();
    [JsonPropertyName("alien_kaomojis")] public VisorKaomojisDto AlienKaomojis { get; set; } = new();
    [JsonPropertyName("alien_messages")] public List<string> AlienMessages { get; set; } = [];
}

public sealed record AdapterSnapshot(
    string Name,
    string IPv4,
    string MacAddress,
    string LinkSpeedText);

public sealed record VisorSample(
    DateTime Timestamp,
    double DownloadBytesPerSec,
    double UploadBytesPerSec,
    double LatencyMs, // < 0 means dropped/timeout
    LinkHealth Health);

/// <summary>
/// Real-time network bandwidth, ICMP latency radar, adapter hardware sniffer,
/// and customizable alien lore loader (%LOCALAPPDATA%\MothershipOmega\visor-data.json).
/// </summary>
public sealed class VisorTelemetryService
{
    private const int MaxHistory = 80;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private long _prevRxBytes;
    private long _prevTxBytes;
    private long _prevTicks;
    private bool _hasBaseline;

    private readonly List<VisorSample> _history = [];
    private int _pingsSent;
    private int _pingsDropped;
    private double _lastValidLatencyMs = -1;
    private double _jitterMs;

    public string DataFilePath { get; private set; }
    public VisorDataDto Lore { get; private set; } = new();
    public string PingTarget { get; set; } = "8.8.8.8";
    public double MarginalThresholdMs { get; set; } = 100.0;

    public double CurrentDownBps { get; private set; }
    public double CurrentUpBps { get; private set; }
    public double PeakDownBps { get; private set; }
    public double PeakUpBps { get; private set; }
    public long SessionTotalDownBytes { get; private set; }
    public long SessionTotalUpBytes { get; private set; }
    public double CurrentLatencyMs { get; private set; } = -1;
    public double JitterMs => _jitterMs;
    public double PacketLossPercent => _pingsSent > 0 ? (_pingsDropped * 100.0 / _pingsSent) : 0.0;
    public LinkHealth CurrentHealth { get; private set; } = LinkHealth.Optimal;
    public IReadOnlyList<VisorSample> History => _history;

    public VisorTelemetryService()
    {
        DataFilePath = ResolveDataFilePath();
        LoadLore();
        CaptureBaseline();
    }

    public static string ResolveDataFilePath()
    {
        var appsParent = Directory.GetParent(MothershipPaths.Root)?.FullName;
        if (!string.IsNullOrWhiteSpace(appsParent))
        {
            var sibling = Path.Combine(appsParent, "StellarVisor", "data.json");
            if (File.Exists(sibling))
                return sibling;
        }
        return Path.Combine(MothershipPaths.UserConfigRoot, "visor-data.json");
    }

    public void LoadLore()
    {
        try
        {
            if (File.Exists(DataFilePath))
            {
                var parsed = JsonSerializer.Deserialize<VisorDataDto>(File.ReadAllText(DataFilePath), JsonOpts);
                if (parsed is not null)
                {
                    Lore = parsed;
                    EnsureLoreDefaults();
                    PingTarget = string.IsNullOrWhiteSpace(Lore.Settings.PingTarget) ? "8.8.8.8" : Lore.Settings.PingTarget;
                    MarginalThresholdMs = Lore.Settings.LatencyMarginalMs > 10 ? Lore.Settings.LatencyMarginalMs : 100.0;
                    return;
                }
            }
        }
        catch { }

        Lore = new VisorDataDto();
        EnsureLoreDefaults();
    }

    private void EnsureLoreDefaults()
    {
        Lore.Settings ??= new VisorSettingsDto();
        Lore.AlienKaomojis ??= new VisorKaomojisDto();
        if (Lore.AlienKaomojis.Optimal.Count == 0)
            Lore.AlienKaomojis.Optimal = ["(👽 ⟟⋏⏁⟒⍀⋏⟒⏁ ⍜⌿⏁⟟⌲⏃⌰)", "(🛸✦ Quantum Beam Locked)", "(👽⚡ Hyper-Drive Active)"];
        if (Lore.AlienKaomojis.Marginal.Count == 0)
            Lore.AlienKaomojis.Marginal = ["(🛸⚠️ Solar Flare Interference)", "(👽🌀 Wormhole Packet Jitter)"];
        if (Lore.AlienKaomojis.Dropped.Count == 0)
            Lore.AlienKaomojis.Dropped = ["(🛸❌ Abducted By Black Hole)", "(👽💀 Mothership Offline)"];
        if (Lore.AlienMessages.Count == 0)
            Lore.AlienMessages =
            [
                "Harvesting raw Earth telemetry for Sector 7G...",
                "Sub-space relay beam synchronized with Alpha Centauri...",
                "Quantum entanglement ping test in progress...",
            ];
    }

    public AdapterSnapshot DetectActiveAdapter()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .ToList();

            // Prefer adapter with a default IPv4 gateway
            var active = candidates.FirstOrDefault(n =>
                             n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                         ?? candidates.FirstOrDefault();

            if (active is null)
                return new AdapterSnapshot("No Active Link", "0.0.0.0", "00:00:00:00:00:00", "--");

            var ipv4 = active.GetIPProperties().UnicastAddresses
                .FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "0.0.0.0";

            var macBytes = active.GetPhysicalAddress().GetAddressBytes();
            var mac = macBytes.Length > 0 ? string.Join(":", macBytes.Select(b => b.ToString("X2"))) : "--";

            var speedMbps = active.Speed > 0 ? $"{active.Speed / 1_000_000.0:0} Mbps" : "--";
            return new AdapterSnapshot(active.Name, ipv4, mac, speedMbps);
        }
        catch
        {
            return new AdapterSnapshot("Unknown Adapter", "0.0.0.0", "--", "--");
        }
    }

    private (long Rx, long Tx) ReadTotalBytes()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    continue;
                var stats = nic.GetIPStatistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }
        }
        catch { }
        return (rx, tx);
    }

    private void CaptureBaseline()
    {
        var (rx, tx) = ReadTotalBytes();
        _prevRxBytes = rx;
        _prevTxBytes = tx;
        _prevTicks = Stopwatch.GetTimestamp();
        _hasBaseline = true;
    }

    public void ResetSession()
    {
        _history.Clear();
        PeakDownBps = 0;
        PeakUpBps = 0;
        SessionTotalDownBytes = 0;
        SessionTotalUpBytes = 0;
        _pingsSent = 0;
        _pingsDropped = 0;
        _lastValidLatencyMs = -1;
        _jitterMs = 0;
        CaptureBaseline();
    }

    public VisorSample SampleBandwidthAndRecord()
    {
        var nowTicks = Stopwatch.GetTimestamp();
        var (rx, tx) = ReadTotalBytes();

        double downBps = 0;
        double upBps = 0;

        if (_hasBaseline)
        {
            double dt = (nowTicks - _prevTicks) / (double)Stopwatch.Frequency;
            if (dt > 0.05)
            {
                long dRx = Math.Max(0, rx - _prevRxBytes);
                long dTx = Math.Max(0, tx - _prevTxBytes);
                downBps = dRx / dt;
                upBps = dTx / dt;
                SessionTotalDownBytes += dRx;
                SessionTotalUpBytes += dTx;
            }
        }

        _prevRxBytes = rx;
        _prevTxBytes = tx;
        _prevTicks = nowTicks;
        _hasBaseline = true;

        CurrentDownBps = downBps;
        CurrentUpBps = upBps;
        if (downBps > PeakDownBps) PeakDownBps = downBps;
        if (upBps > PeakUpBps) PeakUpBps = upBps;

        var sample = new VisorSample(DateTime.Now, downBps, upBps, CurrentLatencyMs, CurrentHealth);
        _history.Add(sample);
        if (_history.Count > MaxHistory)
            _history.RemoveAt(0);
        return sample;
    }

    public async Task<double> ProbeLatencyAsync(CancellationToken ct = default)
    {
        var target = string.IsNullOrWhiteSpace(PingTarget) ? "8.8.8.8" : PingTarget.Trim();
        _pingsSent++;
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(target, TimeSpan.FromMilliseconds(1200), null, null, ct);
            if (reply.Status == IPStatus.Success)
            {
                double rtt = Math.Max(0.5, reply.RoundtripTime);
                if (_lastValidLatencyMs >= 0)
                    _jitterMs = _jitterMs * 0.7 + Math.Abs(rtt - _lastValidLatencyMs) * 0.3;
                _lastValidLatencyMs = rtt;
                CurrentLatencyMs = rtt;
                CurrentHealth = rtt <= MarginalThresholdMs ? LinkHealth.Optimal : LinkHealth.Marginal;
                return rtt;
            }
        }
        catch { }

        _pingsDropped++;
        CurrentLatencyMs = -1;
        CurrentHealth = LinkHealth.Dropped;
        return -1;
    }

    public string PickKaomoji(LinkHealth health, int tickIndex)
    {
        var list = health switch
        {
            LinkHealth.Dropped => Lore.AlienKaomojis.Dropped,
            LinkHealth.Marginal => Lore.AlienKaomojis.Marginal,
            _ => Lore.AlienKaomojis.Optimal,
        };
        if (list.Count == 0) return "(👽 Sub-Space Linked)";
        return list[Math.Abs(tickIndex) % list.Count];
    }

    public string PickChatter(int tickIndex)
    {
        if (Lore.AlienMessages.Count == 0) return "Sub-space relay online...";
        return Lore.AlienMessages[Math.Abs(tickIndex) % Lore.AlienMessages.Count];
    }

    public void ExportTelemetryReport(string destPath)
    {
        var ext = Path.GetExtension(destPath).ToLowerInvariant();
        if (ext == ".csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Timestamp,DownloadBps,UploadBps,LatencyMs,Health");
            foreach (var s in _history)
                sb.AppendLine($"{s.Timestamp:O},{s.DownloadBytesPerSec:0.0},{s.UploadBytesPerSec:0.0},{s.LatencyMs:0.0},{s.Health}");
            File.WriteAllText(destPath, sb.ToString(), Encoding.UTF8);
        }
        else
        {
            var payload = new
            {
                tool = "Møthership Ω — Stellar Visor Holocron",
                exported_at = DateTime.Now.ToString("O"),
                ping_target = PingTarget,
                adapter = DetectActiveAdapter(),
                peak_download_bps = PeakDownBps,
                peak_upload_bps = PeakUpBps,
                total_download_bytes = SessionTotalDownBytes,
                total_upload_bytes = SessionTotalUpBytes,
                packet_loss_percent = Math.Round(PacketLossPercent, 2),
                samples = _history,
            };
            File.WriteAllText(destPath, JsonSerializer.Serialize(payload, JsonOpts), Encoding.UTF8);
        }
    }

    public static string FormatSpeed(double bps)
    {
        if (bps >= 1024.0 * 1024 * 1024) return $"{bps / (1024.0 * 1024 * 1024):0.00} GB/s";
        if (bps >= 1024.0 * 1024) return $"{bps / (1024.0 * 1024):0.00} MB/s";
        if (bps >= 1024.0) return $"{bps / 1024.0:0.0} KB/s";
        return $"{bps:0} B/s";
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.00} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0.0} MB";
        if (bytes >= 1L << 10) return $"{bytes / (double)(1L << 10):0.0} KB";
        return $"{bytes} B";
    }
}
