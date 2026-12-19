using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Mothership.Win32;

/// <summary>
/// Native Win32 clipboard format listener (AddClipboardFormatListener / WM_CLIPBOARDUPDATE)
/// plus lightweight foreground process tagging for the Cosmic Clipboard Vault.
/// </summary>
public static class ClipboardListenerWin32
{
    public const int WmClipboardUpdate = 0x031D;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(nint hwnd);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hWnd, out uint lpdwProcessId);

    public static bool Attach(nint hwnd)
    {
        if (hwnd == 0) return false;
        try { return AddClipboardFormatListener(hwnd); }
        catch { return false; }
    }

    public static void Detach(nint hwnd)
    {
        if (hwnd == 0) return;
        try { RemoveClipboardFormatListener(hwnd); }
        catch { }
    }

    public static string GetForegroundProcessName()
    {
        try
        {
            var fg = GetForegroundWindow();
            if (fg == 0) return "";
            _ = GetWindowThreadProcessId(fg, out var pid);
            if (pid == 0) return "";
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName ?? "";
        }
        catch
        {
            return "";
        }
    }
}
