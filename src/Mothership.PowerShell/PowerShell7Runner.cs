using System.Diagnostics;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Text;

namespace Mothership.PowerShell;

/// <summary>
/// In-process PowerShell 7.6 LTS runner using isolated runspaces from Microsoft.PowerShell.SDK.
/// </summary>
public sealed class PowerShell7Runner : IPowerShellRunner
{
    public PowerShellRuntime Runtime => PowerShellRuntime.PowerShell7;

    public Task<PowerShellResult> ExecuteAsync(string script, string? workingDirectory = null, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var sw = Stopwatch.StartNew();
            var output = new StringBuilder();
            var errors = new StringBuilder();

            try
            {
                var iss = InitialSessionState.CreateDefault2();
                using var runspace = RunspaceFactory.CreateRunspace(iss);
                runspace.Open();

                using var ps = System.Management.Automation.PowerShell.Create();
                ps.Runspace = runspace;

                if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                {
                    ps.AddCommand("Set-Location").AddParameter("LiteralPath", workingDirectory).AddStatement();
                }

                ps.AddScript(script);

                using var reg = ct.Register(() =>
                {
                    try { ps.Stop(); } catch { }
                });

                var results = ps.Invoke();
                foreach (var item in results)
                {
                    if (item is not null)
                        output.AppendLine(item.ToString());
                }

                if (ps.HadErrors)
                {
                    foreach (var err in ps.Streams.Error)
                        errors.AppendLine(err.ToString());
                }

                sw.Stop();
                return new PowerShellResult(!ps.HadErrors, output.ToString().TrimEnd(), errors.ToString().TrimEnd(), sw.Elapsed, Runtime);
            }
            catch (Exception ex)
            {
                sw.Stop();
                errors.AppendLine(ex.Message);
                return new PowerShellResult(false, output.ToString().TrimEnd(), errors.ToString().TrimEnd(), sw.Elapsed, Runtime);
            }
        }, ct);
    }

    public void Dispose()
    {
    }
}
