using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Mothership.PowerShell;

/// <summary>
/// Native Windows ConPTY (CreatePseudoConsole) interactive terminal session host.
/// Supports PowerShell 7, Windows PowerShell 5.1, Python REPL, and CMD with full
/// ANSI/VT100, TrueColor, PSReadLine, UTF-8 streaming, and dynamic resize.
/// </summary>
public sealed class ConPtySession : IDisposable
{
    private const uint ExtendedStartupInfoPresent = 0x00080000;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const int ProcThreadAttributePseudoConsole = 0x00020016;
    private const uint Infinite = 0xFFFFFFFF;

    private nint _hPc;
    private nint _hProcess;
    private nint _hThread;
    private SafeFileHandle? _inputWrite;
    private SafeFileHandle? _outputRead;
    private FileStream? _writer;
    private readonly object _writeLock = new();
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public int ProcessId { get; private set; }
    public bool IsRunning => !_disposed && _hProcess != 0;

    public event EventHandler<string>? OutputReceived;
    public event EventHandler<int>? Exited;

    [StructLayout(LayoutKind.Sequential)]
    private struct Coord
    {
        public short X;
        public short Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint SecurityDescriptor;
        public int InheritHandle;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public nint lpReserved2;
        public nint hStdInput;
        public nint hStdOutput;
        public nint hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public nint lpAttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint hProcess;
        public nint hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle hReadPipe, out SafeFileHandle hWritePipe, ref SecurityAttributes lpPipeAttributes, int nSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int CreatePseudoConsole(Coord size, SafeFileHandle hInput, SafeFileHandle hOutput, uint dwFlags, out nint phPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int ResizePseudoConsole(nint hPC, Coord size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void ClosePseudoConsole(nint hPC);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint lpAttributeList, int dwAttributeCount, int dwFlags, ref nint lpSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint lpAttributeList, uint dwFlags, nint attribute, nint lpValue, nint cbSize, nint lpPreviousValue, nint lpReturnSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern void DeleteProcThreadAttributeList(nint lpAttributeList);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        StringBuilder lpCommandLine,
        nint lpProcessAttributes,
        nint lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        nint lpEnvironment,
        string? lpCurrentDirectory,
        ref StartupInfoEx lpStartupInfo,
        out ProcessInformation lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(nint hProcess, uint uExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(nint hProcess, out uint lpExitCode);

    public void Start(string commandLine, string workingDirectory, short cols = 120, short rows = 30)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ConPtySession));
        if (_hPc != 0) throw new InvalidOperationException("ConPTY session already started.");

        var sa = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 0 };
        if (!CreatePipe(out var inputRead, out _inputWrite, ref sa, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe(input) failed");
        if (!CreatePipe(out _outputRead, out var outputWrite, ref sa, 0))
        {
            inputRead.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe(output) failed");
        }

        nint attrList = 0;
        try
        {
            var size = new Coord { X = Math.Max((short)20, cols), Y = Math.Max((short)5, rows) };
            int hr = CreatePseudoConsole(size, inputRead, outputWrite, 0, out _hPc);
            if (hr != 0)
                throw new Win32Exception(hr, $"CreatePseudoConsole failed: 0x{hr:X8}");

            nint attrSize = 0;
            InitializeProcThreadAttributeList(0, 1, 0, ref attrSize);
            attrList = Marshal.AllocHGlobal(attrSize);
            if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref attrSize))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList failed");

            if (!UpdateProcThreadAttribute(
                    attrList,
                    0,
                    (nint)ProcThreadAttributePseudoConsole,
                    _hPc,
                    (nint)IntPtr.Size,
                    0,
                    0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute(PSEUDOCONSOLE) failed");
            }

            var siEx = new StartupInfoEx
            {
                StartupInfo = new StartupInfo { cb = Marshal.SizeOf<StartupInfoEx>() },
                lpAttributeList = attrList,
            };

            var cmdBuf = new StringBuilder(commandLine);
            var cwd = (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
                ? workingDirectory
                : Environment.CurrentDirectory;

            nint envBlock = BuildTrueColorEnvironmentBlock();
            try
            {
                if (!CreateProcessW(
                        null,
                        cmdBuf,
                        0,
                        0,
                        false,
                        ExtendedStartupInfoPresent | CreateUnicodeEnvironment,
                        envBlock,
                        cwd,
                        ref siEx,
                        out var pi))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"CreateProcessW failed for: {commandLine}");
                }

                _hProcess = pi.hProcess;
                _hThread = pi.hThread;
                ProcessId = pi.dwProcessId;
            }
            finally
            {
                if (envBlock != 0)
                    Marshal.FreeHGlobal(envBlock);
            }
        }
        finally
        {
            if (attrList != 0)
            {
                DeleteProcThreadAttributeList(attrList);
                Marshal.FreeHGlobal(attrList);
            }
            // ConPTY holds its own references to these pipe ends
            inputRead.Dispose();
            outputWrite.Dispose();
        }

        _writer = new FileStream(_inputWrite, FileAccess.Write, bufferSize: 4096, isAsync: false);
        _cts = new CancellationTokenSource();

        StartReadLoop(_outputRead, _cts.Token);
        StartExitWatcher(_hProcess, _cts.Token);
    }

    private static nint BuildTrueColorEnvironmentBlock()
    {
        var vars = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string k && entry.Value is string v)
                vars[k] = v;
        }

        // Force full 24-bit ANSI TrueColor in PowerShell 7 / PS 5.1 / Python / Git
        vars.Remove("NO_COLOR");
        vars["TERM"] = "xterm-256color";
        vars["COLORTERM"] = "truecolor";
        vars["WT_SESSION"] = Guid.NewGuid().ToString("D");
        vars["MSHIP_IN_DECK"] = "1";
        vars["MSHIP_CONFIG_ROOT"] = Mothership.Core.MothershipPaths.UserConfigRoot;

        var sb = new StringBuilder();
        foreach (var kv in vars)
        {
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        }
        sb.Append('\0');

        var bytes = Encoding.Unicode.GetBytes(sb.ToString());
        nint ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    private void StartReadLoop(SafeFileHandle outputRead, CancellationToken ct)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var reader = new FileStream(outputRead, FileAccess.Read, bufferSize: 8192, isAsync: false);
                var buf = new byte[8192];
                var charBuf = new char[8192];
                var decoder = Encoding.UTF8.GetDecoder();

                while (!ct.IsCancellationRequested)
                {
                    int read = reader.Read(buf, 0, buf.Length);
                    if (read <= 0) break;

                    int charCount = decoder.GetChars(buf, 0, read, charBuf, 0, flush: false);
                    if (charCount > 0)
                    {
                        var chunk = new string(charBuf, 0, charCount);
                        OutputReceived?.Invoke(this, chunk);
                    }
                }
            }
            catch
            {
                // Pipe closed on disposal or exit
            }
        }, CancellationToken.None);
    }

    private void StartExitWatcher(nint hProcess, CancellationToken ct)
    {
        _ = Task.Run(() =>
        {
            try
            {
                if (hProcess == 0) return;
                WaitForSingleObject(hProcess, Infinite);
                int code = 0;
                if (GetExitCodeProcess(hProcess, out uint ucode))
                    code = unchecked((int)ucode);
                if (!ct.IsCancellationRequested)
                    Exited?.Invoke(this, code);
            }
            catch { }
        }, CancellationToken.None);
    }

    public void Write(string data)
    {
        if (_disposed || _writer is null || string.IsNullOrEmpty(data)) return;
        try
        {
            var bytes = Encoding.UTF8.GetBytes(data);
            lock (_writeLock)
            {
                if (_disposed || _writer is null) return;
                _writer.Write(bytes, 0, bytes.Length);
                _writer.Flush();
            }
        }
        catch { }
    }

    public void Resize(short cols, short rows)
    {
        if (_disposed || _hPc == 0) return;
        try
        {
            var c = new Coord { X = Math.Max((short)20, cols), Y = Math.Max((short)5, rows) };
            ResizePseudoConsole(_hPc, c);
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _cts?.Cancel(); } catch { }
        try { _writer?.Dispose(); } catch { }
        _writer = null;

        if (_hPc != 0)
        {
            try { ClosePseudoConsole(_hPc); } catch { }
            _hPc = 0;
        }

        if (_hProcess != 0)
        {
            try { TerminateProcess(_hProcess, 0); } catch { }
            try { CloseHandle(_hProcess); } catch { }
            _hProcess = 0;
        }

        if (_hThread != 0)
        {
            try { CloseHandle(_hThread); } catch { }
            _hThread = 0;
        }

        try { _inputWrite?.Dispose(); } catch { }
        try { _outputRead?.Dispose(); } catch { }
        try { _cts?.Dispose(); } catch { }
    }
}
