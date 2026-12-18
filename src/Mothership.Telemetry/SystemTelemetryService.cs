using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Mothership.Telemetry;

public sealed record SystemMetricsSnapshot(
    DateTime TimestampLocal,
    double CpuPercent,
    double RamPercent,
    double RamUsedGb,
    double RamTotalGb,
    double DiskPercent,
    double DiskFreeGb,
    double DiskTotalGb,
    string DiskDrive,
    string UptimeDisplay);

public sealed record AppImpactGroup(
    string DisplayName,
    string ProcessName,
    string? ExecutablePath,
    int ProcessCount,
    int[] Pids,
    double CpuPercent,
    double PrivateMemoryMb,
    bool IsSpiking);

public sealed class SystemTelemetryService
{
    private readonly ConcurrentDictionary<string, string> _productNameCache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<int, (TimeSpan TotalCpu, DateTime SampleUtc)> _prevProcCpu = new();
    private ulong _prevIdle, _prevKernel, _prevUser;
    private bool _hasPrevSysCpu;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    public SystemMetricsSnapshot CaptureSystemMetrics(string driveLetter = "C:\\")
    {
        double cpuPct = ReadSystemCpuPercent();

        double ramPct = 0, ramUsedGb = 0, ramTotalGb = 0;
        var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
        {
            ramPct = mem.dwMemoryLoad;
            ramTotalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            ramUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
        }

        double diskPct = 0, diskFreeGb = 0, diskTotalGb = 0;
        var cleanDrive = string.IsNullOrWhiteSpace(driveLetter) ? "C:\\" : driveLetter;
        try
        {
            var di = new DriveInfo(cleanDrive);
            if (di.IsReady && di.TotalSize > 0)
            {
                diskTotalGb = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                diskFreeGb = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                diskPct = ((di.TotalSize - di.AvailableFreeSpace) / (double)di.TotalSize) * 100.0;
            }
        }
        catch { }

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var upStr = up.Days > 0 ? $"{up.Days}d {up.Hours}h {up.Minutes}m" : $"{up.Hours}h {up.Minutes}m";

        return new SystemMetricsSnapshot(
            DateTime.Now,
            Math.Clamp(cpuPct, 0, 100),
            Math.Clamp(ramPct, 0, 100),
            ramUsedGb,
            ramTotalGb,
            Math.Clamp(diskPct, 0, 100),
            diskFreeGb,
            diskTotalGb,
            cleanDrive.TrimEnd('\\'),
            upStr);
    }

    private double ReadSystemCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            return 0;

        if (!_hasPrevSysCpu)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasPrevSysCpu = true;
            return 0;
        }

        var dIdle = idle - _prevIdle;
        var dKernel = kernel - _prevKernel;
        var dUser = user - _prevUser;
        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        var total = dKernel + dUser;
        if (total == 0) return 0;
        return ((total - dIdle) / (double)total) * 100.0;
    }

    /// <summary>
    /// Samples running processes, computes normalized delta CPU % and Private Memory (MB),
    /// and rolls up multi-process apps cleanly (browsers, Electron, IDEs, etc.).
    /// </summary>
    public List<AppImpactGroup> CaptureAppImpactGroups(int maxGroups = 24)
    {
        var nowUtc = DateTime.UtcNow;
        var nextProcCpu = new Dictionary<int, (TimeSpan, DateTime)>();
        var coreCount = Math.Max(1, Environment.ProcessorCount);

        var buckets = new Dictionary<string, (string Display, string ProcName, string? ExePath, List<int> Pids, double Cpu, double MemMb)>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id is 0 or 4)
                    continue;

                var procName = proc.ProcessName;
                long privBytes = proc.PrivateMemorySize64;
                double memMb = privBytes / (1024.0 * 1024.0);

                double cpuPct = 0;
                try
                {
                    var totalCpu = proc.TotalProcessorTime;
                    nextProcCpu[proc.Id] = (totalCpu, nowUtc);
                    if (_prevProcCpu.TryGetValue(proc.Id, out var prev))
                    {
                        var wallMs = (nowUtc - prev.SampleUtc).TotalMilliseconds;
                        if (wallMs > 50)
                        {
                            var cpuMs = (totalCpu - prev.TotalCpu).TotalMilliseconds;
                            cpuPct = Math.Clamp((cpuMs / (wallMs * coreCount)) * 100.0, 0, 100);
                        }
                    }
                }
                catch { }

                string? exePath = null;
                try { exePath = proc.MainModule?.FileName; } catch { }

                var groupKey = !string.IsNullOrEmpty(exePath) ? exePath : procName;
                var displayName = ResolveFriendlyName(procName, exePath);

                if (buckets.TryGetValue(groupKey, out var cur))
                {
                    cur.Pids.Add(proc.Id);
                    buckets[groupKey] = (cur.Display, cur.ProcName, cur.ExePath ?? exePath, cur.Pids, cur.Cpu + cpuPct, cur.MemMb + memMb);
                }
                else
                {
                    buckets[groupKey] = (displayName, procName, exePath, [proc.Id], cpuPct, memMb);
                }
            }
            catch { }
            finally
            {
                try { proc.Dispose(); } catch { }
            }
        }

        _prevProcCpu = nextProcCpu;

        return buckets.Values
            .Where(b => b.MemMb >= 4.0 || b.Cpu >= 0.3)
            .Select(b => new AppImpactGroup(
                b.Display,
                b.ProcName,
                b.ExePath,
                b.Pids.Count,
                b.Pids.ToArray(),
                Math.Round(b.Cpu, 1),
                Math.Round(b.MemMb, 1),
                b.Cpu >= 12.0))
            .OrderByDescending(g => g.PrivateMemoryMb)
            .Take(maxGroups)
            .ToList();
    }

    private string ResolveFriendlyName(string procName, string? exePath)
    {
        if (string.IsNullOrEmpty(exePath))
            return procName;

        return _productNameCache.GetOrAdd(exePath, p =>
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(p);
                var candidate = !string.IsNullOrWhiteSpace(info.FileDescription)
                    ? info.FileDescription.Trim()
                    : info.ProductName?.Trim();
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.Length <= 38)
                    return candidate;
            }
            catch { }
            return procName;
        });
    }
}
