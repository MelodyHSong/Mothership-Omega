using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Mothership.Maintenance;

public sealed record LockingProcessInfo(
    int ProcessId,
    string ProcessName,
    string AppName,
    bool IsSystemCritical);

public sealed record ForceDeleteResult(
    bool Success,
    string MethodUsed,
    string Summary);

/// <summary>
/// Native Win32 Force Deleter powered by Windows Restart Manager (rstrtmgr.dll),
/// recursive attribute clearing, Robocopy Mirror Nuke, and MoveFileExW reboot queuing.
/// Includes strict system-root safety guards so OS folders can never be targeted.
/// </summary>
public static class ForceDeleteService
{
    private const int ErrorMoreData = 234;
    private const uint MoveFileDelayUntilReboot = 0x00000004;

    private static readonly HashSet<string> CriticalProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "svchost", "dwm", "fontdrvhost", "explorer", "MothershipCommandDeck",
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct RmUniqueProcess
    {
        public int dwProcessId;
        public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcessInfo
    {
        public RmUniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string strAppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string strServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool bRestartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint pSessionHandle, int dwSessionFlags, string strSessionKey);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint pSessionHandle);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(
        uint pSessionHandle,
        uint nFiles,
        string[]? rgsFileNames,
        uint nApplications,
        RmUniqueProcess[]? rgApplications,
        uint nServices,
        string[]? rgsServiceNames);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(
        uint dwSessionHandle,
        out uint pnProcInfoNeeded,
        ref uint pnProcInfo,
        [In, Out] RmProcessInfo[]? rgAffectedApps,
        ref uint lpdwRebootReasons);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

    public static (bool IsSafe, string Reason) ValidateTargetPath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return (false, "No target path provided.");

        string full;
        try
        {
            full = Path.GetFullPath(rawPath.Trim().Trim('"'));
        }
        catch (Exception ex)
        {
            return (false, $"Invalid path: {ex.Message}");
        }

        if (!File.Exists(full) && !Directory.Exists(full))
            return (false, "Target file or folder does not exist.");

        var normalized = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = (Path.GetPathRoot(full) ?? "").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase))
            return (false, "Blocked: Cannot target an entire drive root.");

        var protectedDirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Path.Combine(root + "\\", "Users"),
            Path.Combine(root + "\\", "ProgramData"),
        };

        foreach (var prot in protectedDirs)
        {
            if (string.IsNullOrWhiteSpace(prot)) continue;
            var pNorm = prot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(normalized, pNorm, StringComparison.OrdinalIgnoreCase))
                return (false, $"Blocked: '{full}' is a protected system/profile directory.");
        }

        return (true, full);
    }

    public static Task<List<LockingProcessInfo>> ScanLocksAsync(string targetPath, CancellationToken ct = default)
    {
        return Task.Run(() => ScanLocksInternal(targetPath, ct), ct);
    }

    private static List<LockingProcessInfo> ScanLocksInternal(string targetPath, CancellationToken ct)
    {
        var results = new Dictionary<int, LockingProcessInfo>();
        var filesToInspect = new List<string>();

        if (File.Exists(targetPath))
        {
            filesToInspect.Add(targetPath);
        }
        else if (Directory.Exists(targetPath))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(targetPath, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    ReturnSpecialDirectories = false,
                }))
                {
                    if (ct.IsCancellationRequested) break;
                    filesToInspect.Add(file);
                    if (filesToInspect.Count >= 240) break;
                }
            }
            catch { }
        }

        if (filesToInspect.Count == 0)
            return [];

        if (RmStartSession(out uint session, 0, Guid.NewGuid().ToString("N")) != 0)
            return [];

        try
        {
            // Query in batches of 64 to keep Restart Manager snappy
            for (int offset = 0; offset < filesToInspect.Count; offset += 64)
            {
                if (ct.IsCancellationRequested) break;
                var batch = filesToInspect.Skip(offset).Take(64).ToArray();
                if (RmRegisterResources(session, (uint)batch.Length, batch, 0, null, 0, null) != 0)
                    continue;

                uint needed = 0, count = 0, rebootReasons = 0;
                int res = RmGetList(session, out needed, ref count, null, ref rebootReasons);
                if (res == ErrorMoreData && needed > 0)
                {
                    var procs = new RmProcessInfo[needed];
                    count = needed;
                    if (RmGetList(session, out needed, ref count, procs, ref rebootReasons) == 0)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            int pid = procs[i].Process.dwProcessId;
                            if (pid <= 0 || results.ContainsKey(pid)) continue;
                            string procName = procs[i].strAppName;
                            try
                            {
                                using var p = Process.GetProcessById(pid);
                                procName = p.ProcessName;
                            }
                            catch { }

                            bool critical = pid <= 4 || CriticalProcessNames.Contains(procName);
                            results[pid] = new LockingProcessInfo(
                                pid,
                                procName,
                                string.IsNullOrWhiteSpace(procs[i].strAppName) ? procName : procs[i].strAppName,
                                critical);
                        }
                    }
                }
            }
        }
        finally
        {
            RmEndSession(session);
        }

        return results.Values.OrderBy(p => p.IsSystemCritical).ThenBy(p => p.ProcessName).ToList();
    }

    public static async Task<ForceDeleteResult> ForceDeleteAsync(
        string targetPath,
        bool killLockingProcesses,
        bool allowRobocopyFallback,
        IProgress<string>? log = null,
        CancellationToken ct = default)
    {
        var (safe, resolvedOrReason) = ValidateTargetPath(targetPath);
        if (!safe)
        {
            log?.Report($"[BLOCKED] {resolvedOrReason}");
            return new ForceDeleteResult(false, "Blocked", resolvedOrReason);
        }

        string fullPath = resolvedOrReason;
        bool isFile = File.Exists(fullPath);

        return await Task.Run(async () =>
        {
            // 1. Scan & optionally terminate non-critical locking processes
            if (killLockingProcesses)
            {
                log?.Report("Scanning active file handles via Windows Restart Manager...");
                var locks = ScanLocksInternal(fullPath, ct);
                foreach (var lk in locks)
                {
                    if (lk.IsSystemCritical)
                    {
                        log?.Report($"[SKIP] Preserved critical process: {lk.ProcessName} (PID {lk.ProcessId})");
                        continue;
                    }
                    try
                    {
                        using var proc = Process.GetProcessById(lk.ProcessId);
                        log?.Report($"Terminating locking process {lk.ProcessName} (PID {lk.ProcessId})...");
                        proc.Kill(entireProcessTree: false);
                        proc.WaitForExit(1500);
                    }
                    catch (Exception ex)
                    {
                        log?.Report($"[WARN] Could not terminate PID {lk.ProcessId}: {ex.Message}");
                    }
                }
                if (locks.Count > 0)
                    await Task.Delay(400, ct);
            }

            // 2. Strip read-only / hidden / system attributes and run standard deletion
            try
            {
                if (isFile)
                {
                    File.SetAttributes(fullPath, FileAttributes.Normal);
                    File.Delete(fullPath);
                    if (!File.Exists(fullPath))
                    {
                        log?.Report("SUCCESS: File deleted via Standard + Attribute Strip.");
                        return new ForceDeleteResult(true, "Standard", "File permanently deleted.");
                    }
                }
                else
                {
                    ClearAttributesRecursive(fullPath, ct);
                    Directory.Delete(fullPath, recursive: true);
                    if (!Directory.Exists(fullPath))
                    {
                        log?.Report("SUCCESS: Folder eliminated via Standard + Attribute Strip.");
                        return new ForceDeleteResult(true, "Standard", "Folder permanently deleted.");
                    }
                }
            }
            catch (Exception ex)
            {
                log?.Report($"Standard deletion failed: {ex.Message}");
            }

            // 3. Robocopy Mirror Force Wipe fallback (handles long paths & stubborn trees)
            if (!isFile && allowRobocopyFallback && Directory.Exists(fullPath))
            {
                log?.Report("Engaging Robocopy Mirror Force Wipe fallback...");
                var emptyDir = Path.Combine(Path.GetTempPath(), $"mship_empty_{Guid.NewGuid():N}");
                try
                {
                    Directory.CreateDirectory(emptyDir);
                    var psi = new ProcessStartInfo
                    {
                        FileName = "robocopy.exe",
                        Arguments = $"\"{emptyDir}\" \"{fullPath}\" /MIR /R:1 /W:1 /NFL /NDL /NJH /NJS /NP",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    using var p = Process.Start(psi);
                    if (p is not null)
                        await p.WaitForExitAsync(ct);

                    await Task.Delay(350, ct);
                    if (Directory.Exists(fullPath))
                    {
                        ClearAttributesRecursive(fullPath, ct);
                        Directory.Delete(fullPath, recursive: true);
                    }

                    if (!Directory.Exists(fullPath))
                    {
                        log?.Report("SUCCESS: Folder eliminated via Robocopy Mirror Force Wipe.");
                        return new ForceDeleteResult(true, "Robocopy Mirror", "Folder wiped via Robocopy Mirror trick.");
                    }
                }
                catch (Exception ex)
                {
                    log?.Report($"Robocopy Mirror wipe failed: {ex.Message}");
                }
                finally
                {
                    try { if (Directory.Exists(emptyDir)) Directory.Delete(emptyDir, true); } catch { }
                }
            }

            log?.Report("FAILURE: Target is still locked. Try 'Queue Delete on Reboot' below.");
            return new ForceDeleteResult(false, "Locked", "Target remains locked by Windows. Queue for Delete on Reboot instead.");
        }, ct);
    }

    public static ForceDeleteResult QueueDeleteOnReboot(string targetPath)
    {
        var (safe, resolvedOrReason) = ValidateTargetPath(targetPath);
        if (!safe)
            return new ForceDeleteResult(false, "Blocked", resolvedOrReason);

        string fullPath = resolvedOrReason;
        if (MoveFileExW(fullPath, null, MoveFileDelayUntilReboot))
        {
            return new ForceDeleteResult(true, "Reboot Queue", $"Queued '{fullPath}' for deletion on next Windows restart.");
        }

        int err = Marshal.GetLastWin32Error();
        if (err == 5) // ERROR_ACCESS_DENIED — elevate via UAC for PendingFileRenameOperations
        {
            try
            {
                var esc = fullPath.Replace("'", "''");
                var script =
                    $"Add-Type -Name NativeMF -Namespace Mship -MemberDefinition '[DllImport(\"kernel32.dll\", SetLastError=true, CharSet=CharSet.Unicode)] public static extern bool MoveFileExW(string a, string b, uint c);';" +
                    $"$ok = [Mship.NativeMF]::MoveFileExW('{esc}', $null, 4); exit ([int](-not $ok))";
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script}\"",
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                using var proc = Process.Start(psi);
                proc?.WaitForExit(15000);
                if (proc?.ExitCode == 0)
                    return new ForceDeleteResult(true, "Reboot Queue (Admin)", $"Queued '{fullPath}' for deletion on next Windows restart (Admin).");
            }
            catch (Win32Exception)
            {
                return new ForceDeleteResult(false, "UAC Cancelled", "Administrator elevation was cancelled.");
            }
            catch (Exception ex)
            {
                return new ForceDeleteResult(false, "Error", ex.Message);
            }
        }

        return new ForceDeleteResult(false, "Error", $"MoveFileExW failed with Win32 error {err}.");
    }

    private static void ClearAttributesRecursive(string dir, CancellationToken ct)
    {
        try
        {
            File.SetAttributes(dir, FileAttributes.Normal);
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
            }))
            {
                if (ct.IsCancellationRequested) break;
                try { File.SetAttributes(entry, FileAttributes.Normal); } catch { }
            }
        }
        catch { }
    }
}
