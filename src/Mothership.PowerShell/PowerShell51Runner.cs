using System.Diagnostics;
using System.Text;

namespace Mothership.PowerShell;

/// <summary>
/// Out-of-process Windows PowerShell 5.1 runner for legacy modules and scripts.
/// Lazily invokes powershell.exe with UTF-8 Base64 encoded commands to avoid quoting issues.
/// </summary>
public sealed class PowerShell51Runner : IPowerShellRunner
{
    public PowerShellRuntime Runtime => PowerShellRuntime.WindowsPowerShell51;

    public async Task<PowerShellResult> ExecuteAsync(string script, string? workingDirectory = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var fullScript = new StringBuilder();
        fullScript.AppendLine("[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)");
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
        {
            var escaped = workingDirectory.Replace("'", "''");
            fullScript.AppendLine($"Set-Location -LiteralPath '{escaped}'");
        }
        fullScript.AppendLine(script);

        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(fullScript.ToString()));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                ? workingDirectory
                : Environment.CurrentDirectory,
        };

        try
        {
            using var proc = Process.Start(psi);
            if (proc is null)
            {
                sw.Stop();
                return new PowerShellResult(false, "", "Failed to start powershell.exe.", sw.Elapsed, Runtime);
            }

            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            var stdOut = (await outTask).TrimEnd();
            var stdErr = (await errTask).TrimEnd();
            sw.Stop();

            return new PowerShellResult(proc.ExitCode == 0 && string.IsNullOrEmpty(stdErr), stdOut, stdErr, sw.Elapsed, Runtime);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new PowerShellResult(false, "", ex.Message, sw.Elapsed, Runtime);
        }
    }

    public void Dispose()
    {
    }
}
