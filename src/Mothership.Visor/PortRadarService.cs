using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;

namespace Mothership.Visor;

public sealed record ListeningPortInfo(
    int Port,
    string LocalAddress,
    int ProcessId,
    string ProcessName,
    string Category,
    string LocalhostUrl)
{
    public string PortText => $":{Port}";
    public string PidText => ProcessId > 0 ? $"PID {ProcessId}" : "-";
    public bool CanKill => ProcessId > 4;
}

/// <summary>
/// Pure Win32 iphlpapi.dll GetExtendedTcpTable listener inspector — zero shell spawning,
/// instant discovery of listening TCP IPv4 ports and owning processes.
/// </summary>
public static class PortRadarService
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidListener = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] LocalPort;
        public uint RemoteAddr;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] RemotePort;
        public uint OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool bOrder,
        int ulAf,
        int tableClass,
        uint reserved = 0);

    public static List<ListeningPortInfo> ScanListeningPorts()
    {
        var results = new List<ListeningPortInfo>();
        int bufSize = 0;
        _ = GetExtendedTcpTable(IntPtr.Zero, ref bufSize, true, AfInet, TcpTableOwnerPidListener);
        if (bufSize <= 0) return results;

        IntPtr buf = Marshal.AllocHGlobal(bufSize);
        try
        {
            uint ret = GetExtendedTcpTable(buf, ref bufSize, true, AfInet, TcpTableOwnerPidListener);
            if (ret != 0) return results;

            int numEntries = Marshal.ReadInt32(buf);
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            IntPtr rowPtr = IntPtr.Add(buf, 4);

            var procNameCache = new Dictionary<int, string>();
            var seen = new HashSet<(int Port, int Pid)>();

            for (int i = 0; i < numEntries; i++)
            {
                var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowPtr);
                rowPtr = IntPtr.Add(rowPtr, rowSize);

                int port = (row.LocalPort[0] << 8) + row.LocalPort[1];
                int pid = (int)row.OwningPid;
                if (!seen.Add((port, pid))) continue;

                var ip = new IPAddress(row.LocalAddr).ToString();
                if (!procNameCache.TryGetValue(pid, out var pname))
                {
                    pname = ResolveProcessName(pid);
                    procNameCache[pid] = pname;
                }

                results.Add(new ListeningPortInfo(
                    Port: port,
                    LocalAddress: ip,
                    ProcessId: pid,
                    ProcessName: pname,
                    Category: CategorizePort(port, pname),
                    LocalhostUrl: $"http://localhost:{port}"));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }

        return results
            .OrderBy(p => p.Category == "Dev / Web" ? 0 : (p.Category == "Database" ? 1 : 2))
            .ThenBy(p => p.Port)
            .ToList();
    }

    public static (bool Ok, string Message) KillProcessByPid(int pid)
    {
        if (pid <= 4)
            return (false, "Cannot terminate protected Windows system process.");

        try
        {
            using var proc = Process.GetProcessById(pid);
            var name = proc.ProcessName;
            proc.Kill(entireProcessTree: true);
            return (true, $"Terminated {name} (PID {pid}).");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string ResolveProcessName(int pid)
    {
        if (pid == 0) return "System Idle";
        if (pid == 4) return "System";
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        }
        catch
        {
            return $"pid:{pid}";
        }
    }

    private static string CategorizePort(int port, string procName)
    {
        var lower = procName.ToLowerInvariant();
        if (port is 80 or 443 or 3000 or 3001 or 4000 or 4200 or 5000 or 5001 or 5173 or 5174 or 5500 or 7000 or 8000 or 8080 or 8081 or 8888 or 9000 ||
            lower.Contains("node") || lower.Contains("vite") || lower.Contains("python") || lower.Contains("dotnet") || lower.Contains("uvicorn") || lower.Contains("deno") || lower.Contains("bun"))
            return "Dev / Web";
        if (port is 1433 or 3306 or 5432 or 6379 or 27017)
            return "Database";
        if (port is 135 or 139 or 445 or 5040 or 7680 || lower is "system" or "svchost" or "lsass" or "services" or "wininit")
            return "Windows";
        return "Service";
    }
}
