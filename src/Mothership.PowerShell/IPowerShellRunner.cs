namespace Mothership.PowerShell;

public enum PowerShellRuntime
{
    PowerShell7,
    WindowsPowerShell51,
}

public enum TerminalProfileKind
{
    PowerShell7,
    PowerShell51,
    Python,
    Cmd,
}

public sealed record PowerShellResult(
    bool Success,
    string Output,
    string Errors,
    TimeSpan Duration,
    PowerShellRuntime Runtime);

public interface IPowerShellRunner : IDisposable
{
    PowerShellRuntime Runtime { get; }
    Task<PowerShellResult> ExecuteAsync(string script, string? workingDirectory = null, CancellationToken ct = default);
}
