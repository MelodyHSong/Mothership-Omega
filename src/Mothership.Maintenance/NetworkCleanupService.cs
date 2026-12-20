using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;

namespace Mothership.Maintenance;

public sealed class NetworkCleanupOptions
{
    public bool FlushDns { get; set; } = true;
    public bool ReleaseRenewIp { get; set; } = true;
    public bool ResetWinsock { get; set; } = true;
    public bool ResetIpStack { get; set; } = true;
    public bool ClearArp { get; set; } = true;

    public bool RequiresElevation => ResetWinsock || ResetIpStack || ClearArp;
}

public sealed record NetworkCleanupResult(
    bool Success,
    bool RestartRecommended,
    string OutputLog);

/// <summary>
/// Native port of Melody's NetworkCleanup.ps1 (Flush DNS, IP Release/Renew, Winsock Reset,
/// IP Stack Reset, ARP Flush) with automatic single-prompt UAC elevation when needed.
/// </summary>
public static class NetworkCleanupService
{
    public static bool IsProcessElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<NetworkCleanupResult> RunAsync(
        NetworkCleanupOptions options,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var steps = new List<(string Label, string Command, bool NeedsAdmin)>();
        if (options.FlushDns)
            steps.Add(("Flush DNS Resolver Cache", "ipconfig /flushdns", false));
        if (options.ReleaseRenewIp)
        {
            steps.Add(("Release IP Address", "ipconfig /release", false));
            steps.Add(("Renew IP Address", "ipconfig /renew", false));
        }
        if (options.ResetWinsock)
            steps.Add(("Reset Winsock Catalog", "netsh winsock reset", true));
        if (options.ResetIpStack)
            steps.Add(("Reset TCP/IP Stack", "netsh int ip reset", true));
        if (options.ClearArp)
            steps.Add(("Clear ARP Table", "arp -d *", true));

        if (steps.Count == 0)
            return new NetworkCleanupResult(false, false, "No network cleanup steps selected.");

        bool needsAdmin = steps.Any(s => s.NeedsAdmin);
        bool restartRecommended = options.ResetWinsock || options.ResetIpStack;

        if (!needsAdmin || IsProcessElevated())
        {
            var sb = new StringBuilder();
            foreach (var (label, cmd, _) in steps)
            {
                if (ct.IsCancellationRequested) break;
                progress?.Report($"▶ {label} ({cmd})...");
                sb.AppendLine($"=== {label} ({cmd}) ===");
                var outText = await RunSingleCmdAsync(cmd, ct);
                sb.AppendLine(outText.Trim());
                sb.AppendLine();
                foreach (var line in outText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(4))
                    progress?.Report("  " + line.Trim());
            }

            if (restartRecommended)
                progress?.Report("✓ Cleanup complete. A system restart is recommended for Winsock/IP stack resets.");
            else
                progress?.Report("✓ Network cache cleanup complete.");

            return new NetworkCleanupResult(true, restartRecommended, sb.ToString());
        }

        // Single clean UAC prompt running all selected commands & capturing full output to a temp log
        progress?.Report("⚡ Requesting Administrator elevation (UAC) for Winsock / IP / ARP cleanup...");
        var tempDir = Path.Combine(Path.GetTempPath(), $"mship_netclean_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(tempDir, "netclean.ps1");
        var logPath = Path.Combine(tempDir, "netclean.log");

        try
        {
            var ps = new StringBuilder();
            ps.AppendLine("$ErrorActionPreference = 'Continue'");
            ps.AppendLine($"$log = '{logPath.Replace("'", "''")}'");
            ps.AppendLine("$lines = New-Object System.Collections.Generic.List[string]");
            foreach (var (label, cmd, _) in steps)
            {
                ps.AppendLine($"$lines.Add('=== {label} ({cmd}) ===')");
                ps.AppendLine($"$out = (cmd.exe /c \"{cmd}\" 2>&1 | Out-String).Trim()");
                ps.AppendLine("if ($out) { $lines.Add($out) }");
                ps.AppendLine("$lines.Add('')");
            }
            ps.AppendLine("[System.IO.File]::WriteAllLines($log, $lines, (New-Object System.Text.UTF8Encoding($false)))");
            await File.WriteAllTextAsync(scriptPath, ps.ToString(), new UTF8Encoding(true), ct);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return new NetworkCleanupResult(false, false, "Could not launch elevated cleanup worker.");

            await proc.WaitForExitAsync(ct);

            string output = File.Exists(logPath)
                ? await File.ReadAllTextAsync(logPath, Encoding.UTF8, ct)
                : "Cleanup completed.";

            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                progress?.Report(line.TrimEnd());

            if (restartRecommended)
                progress?.Report("✓ Cleanup complete. A system restart is recommended for changes to take effect.");
            else
                progress?.Report("✓ Cleanup complete.");

            return new NetworkCleanupResult(proc.ExitCode == 0, restartRecommended, output);
        }
        catch (Win32Exception)
        {
            progress?.Report("! UAC elevation was cancelled by user.");
            return new NetworkCleanupResult(false, false, "Administrator elevation was cancelled.");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static async Task<string> RunSingleCmdAsync(string cmd, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c {cmd}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var proc = Process.Start(psi);
        if (proc is null) return "Failed to start cmd.exe";
        var stdout = await proc.StandardOutput.ReadToEndAsync(ct);
        var stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        return string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n{stderr}";
    }
}
