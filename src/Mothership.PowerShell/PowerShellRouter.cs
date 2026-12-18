using System.Diagnostics;
using System.Text;
using Mothership.Core;

namespace Mothership.PowerShell;

/// <summary>
/// Unified router across in-process PowerShell 7.6, out-of-process Windows PowerShell 5.1,
/// on-demand Python sidecar scripts, and ConPTY interactive shell command lines.
/// </summary>
public sealed class PowerShellRouter : IDisposable
{
    private readonly PowerShell7Runner _ps7 = new();
    private readonly PowerShell51Runner _ps51 = new();

    public Task<PowerShellResult> ExecuteAsync(
        string script,
        PowerShellRuntime runtime = PowerShellRuntime.PowerShell7,
        string? workingDirectory = null,
        CancellationToken ct = default)
    {
        IPowerShellRunner runner = runtime == PowerShellRuntime.WindowsPowerShell51 ? _ps51 : _ps7;
        return runner.ExecuteAsync(script, workingDirectory, ct);
    }

    public async Task<(bool Success, string Output, string Errors)> RunPythonSidecarAsync(
        string scriptPath,
        string? args = null,
        string? workingDirectory = null,
        CancellationToken ct = default)
    {
        var pythonExe = FindExecutable("python.exe", "py.exe");
        if (pythonExe is null)
            return (false, "", "Python executable not found in PATH.");

        var psi = new ProcessStartInfo
        {
            FileName = pythonExe,
            Arguments = string.IsNullOrWhiteSpace(args) ? $"\"{scriptPath}\"" : $"\"{scriptPath}\" {args}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                ? workingDirectory
                : MothershipPaths.Root,
        };
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var proc = Process.Start(psi);
        if (proc is null)
            return (false, "", "Failed to start Python sidecar.");

        var stdout = await proc.StandardOutput.ReadToEndAsync(ct);
        var stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        return (proc.ExitCode == 0, stdout.TrimEnd(), stderr.TrimEnd());
    }

    public static string BuildTerminalCommandLine(TerminalProfileKind kind, string? workingDirectory = null, string? initialCommand = null)
    {
        var cwd = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            ? workingDirectory
            : MothershipPaths.Root;
        var bootstrap = MothershipPaths.BootstrapScript;
        var hasBootstrap = File.Exists(bootstrap);
        var escCwd = cwd.Replace("'", "''");
        var escBoot = bootstrap.Replace("'", "''");
        var extra = string.IsNullOrWhiteSpace(initialCommand) ? "" : $"; {initialCommand}";

        switch (kind)
        {
            case TerminalProfileKind.PowerShell7:
            {
                var pwsh = FindPowerShell7Executable() ?? "powershell.exe";
                return hasBootstrap
                    ? $"\"{pwsh}\" -NoLogo -NoExit -ExecutionPolicy Bypass -Command \"Set-Location -LiteralPath '{escCwd}'; & '{escBoot}'{extra}\""
                    : $"\"{pwsh}\" -NoLogo -NoExit -Command \"Set-Location -LiteralPath '{escCwd}'{extra}\"";
            }
            case TerminalProfileKind.PowerShell51:
                return hasBootstrap
                    ? $"powershell.exe -NoLogo -NoExit -ExecutionPolicy Bypass -Command \"Set-Location -LiteralPath '{escCwd}'; & '{escBoot}'{extra}\""
                    : $"powershell.exe -NoLogo -NoExit -Command \"Set-Location -LiteralPath '{escCwd}'{extra}\"";
            case TerminalProfileKind.Python:
            {
                var py = FindExecutable("python.exe", "py.exe") ?? "python.exe";
                return $"\"{py}\" -i";
            }
            case TerminalProfileKind.Cmd:
            default:
                return string.IsNullOrWhiteSpace(initialCommand)
                    ? $"cmd.exe /K cd /d \"{cwd}\""
                    : $"cmd.exe /K \"cd /d \"{cwd}\" && {initialCommand}\"";
        }
    }

    public static string? FindPowerShell7Executable()
    {
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new[]
        {
            Path.Combine(localApp, "Microsoft", "WindowsApps", "pwsh.exe"),
            @"C:\Program Files\PowerShell\7\pwsh.exe",
            @"C:\Program Files\PowerShell\7-preview\pwsh.exe",
        };
        foreach (var c in candidates)
        {
            if (File.Exists(c))
                return c;
        }
        return FindExecutable("pwsh.exe");
    }

    public static string? FindExecutable(params string[] names)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        var dirs = pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var name in names)
        {
            foreach (var dir in dirs)
            {
                try
                {
                    var full = Path.Combine(dir, name);
                    if (File.Exists(full))
                        return full;
                }
                catch { }
            }
        }
        return null;
    }

    public void Dispose()
    {
        _ps7.Dispose();
        _ps51.Dispose();
    }
}
