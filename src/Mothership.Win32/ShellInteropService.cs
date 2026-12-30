using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Mothership.Win32;

public static class ShellInteropService
{
    private const uint FoDelete = 0x0003;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofSilent = 0x0004;
    private const uint SeeMaskInvokeIdList = 0x0000000C;
    private const uint CmfNormal = 0x00000000;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmRightButton = 0x0002;
    private const uint CmicMaskUnicode = 0x00004000;
    private const uint CmicMaskPtInvoke = 0x20000000;

    /// <summary>
    /// Extracts the native Windows HICON for a file or folder. Caller must destroy with DestroyIcon().
    /// </summary>
    public static unsafe nint ExtractSmallIconHandle(string path, bool isDirectory) =>
        ExtractIconHandle(path, isDirectory, large: false);

    public static unsafe nint ExtractLargeIconHandle(string path, bool isDirectory) =>
        ExtractIconHandle(path, isDirectory, large: true);

    private static unsafe nint ExtractIconHandle(string path, bool isDirectory, bool large)
    {
        var shfi = new SHFILEINFOW();
        var flags = SHGFI_FLAGS.SHGFI_ICON | (large ? SHGFI_FLAGS.SHGFI_LARGEICON : SHGFI_FLAGS.SHGFI_SMALLICON);
        uint attrs = 0;

        if (!File.Exists(path) && !Directory.Exists(path))
        {
            flags |= SHGFI_FLAGS.SHGFI_USEFILEATTRIBUTES;
            attrs = isDirectory ? 0x00000010u : 0x00000080u;
        }

        fixed (char* pPath = path)
        {
            var res = PInvoke.SHGetFileInfo(
                new PCWSTR(pPath),
                (Windows.Win32.Storage.FileSystem.FILE_FLAGS_AND_ATTRIBUTES)attrs,
                &shfi,
                (uint)sizeof(SHFILEINFOW),
                flags);
            return res != 0 ? (nint)shfi.hIcon.Value : 0;
        }
    }

    public static void ReleaseIconHandle(nint hIcon)
    {
        if (hIcon != 0)
            PInvoke.DestroyIcon(new HICON(hIcon));
    }

    /// <summary>
    /// Extracts a high-resolution Windows Shell icon or thumbnail (up to 256x256) as top-down 32-bit BGRA pixels
    /// using IShellItemImageFactory, preserving full alpha transparency (no black boxes) and freeing all GDI handles.
    /// Must be called on an STA thread.
    /// </summary>
    public static unsafe (byte[] Pixels, int Width, int Height, bool HasAlpha)? ExtractShellImagePixels(string path, int sizePx = 192)
    {
        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
            return null;

        Windows.Win32.Graphics.Gdi.HBITMAP hBmp = default;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            object obj;
            HRESULT hr;
            fixed (char* pPath = path)
            {
                hr = PInvoke.SHCreateItemFromParsingName(new PCWSTR(pPath), null, &iid, out obj);
            }
            if (hr.Failed || obj is not IShellItemImageFactory factory)
                return null;

            try
            {
                factory.GetImage(
                    new SIZE(sizePx, sizePx),
                    SIIGBF.SIIGBF_BIGGERSIZEOK,
                    &hBmp);
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }

            if (hBmp.IsNull) return null;

            var bm = new Windows.Win32.Graphics.Gdi.BITMAP();
            if (PInvoke.GetObject(new Windows.Win32.Graphics.Gdi.HGDIOBJ(hBmp.Value), sizeof(Windows.Win32.Graphics.Gdi.BITMAP), &bm) == 0)
                return null;

            int w = bm.bmWidth;
            int h = Math.Abs(bm.bmHeight);
            if (w <= 0 || h <= 0 || w > 1024 || h > 1024)
                return null;

            var pixels = new byte[w * h * 4];
            var bmi = new Windows.Win32.Graphics.Gdi.BITMAPINFO
            {
                bmiHeader = new Windows.Win32.Graphics.Gdi.BITMAPINFOHEADER
                {
                    biSize = (uint)sizeof(Windows.Win32.Graphics.Gdi.BITMAPINFOHEADER),
                    biWidth = w,
                    biHeight = -h, // top-down DIB
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0, // BI_RGB
                },
            };

            var hdc = PInvoke.GetDC(HWND.Null);
            try
            {
                fixed (byte* pPixels = pixels)
                {
                    int lines = PInvoke.GetDIBits(
                        hdc,
                        hBmp,
                        0,
                        (uint)h,
                        pPixels,
                        &bmi,
                        Windows.Win32.Graphics.Gdi.DIB_USAGE.DIB_RGB_COLORS);
                    if (lines == 0) return null;
                }
            }
            finally
            {
                _ = PInvoke.ReleaseDC(HWND.Null, hdc);
            }

            bool hasAlpha = false;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0)
                {
                    hasAlpha = true;
                    break;
                }
            }

            return (pixels, w, h, hasAlpha);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (!hBmp.IsNull)
                PInvoke.DeleteObject(new Windows.Win32.Graphics.Gdi.HGDIOBJ(hBmp.Value));
        }
    }

    /// <summary>
    /// Sends one or more files/folders safely to the Windows Recycle Bin.
    /// </summary>
    public static unsafe bool SendToRecycleBin(IEnumerable<string> paths, nint ownerHwnd = 0, bool confirm = false)
    {
        var list = paths.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (list.Count == 0)
            return false;

        // SHFileOperation expects double-null-terminated string list
        var doubleNull = string.Join('\0', list) + "\0\0";
        fixed (char* pFrom = doubleNull)
        {
            var op = new SHFILEOPSTRUCTW
            {
                hwnd = new HWND(ownerHwnd),
                wFunc = FoDelete,
                pFrom = new PCZZWSTR(pFrom),
                fFlags = (ushort)(FofAllowUndo | (confirm ? 0 : FofNoConfirmation | FofSilent)),
            };
            return PInvoke.SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }
    }

    /// <summary>
    /// Opens the authentic Windows File/Folder Properties dialog.
    /// </summary>
    public static unsafe bool ShowPropertiesDialog(string path, nint ownerHwnd = 0)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        fixed (char* pVerb = "properties")
        fixed (char* pFile = path)
        {
            var sei = new SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                fMask = SeeMaskInvokeIdList,
                hwnd = new HWND(ownerHwnd),
                lpVerb = new PCWSTR(pVerb),
                lpFile = new PCWSTR(pFile),
                nShow = (int)SHOW_WINDOW_CMD.SW_SHOW,
            };
            return PInvoke.ShellExecuteEx(ref sei);
        }
    }

    /// <summary>
    /// Displays the authentic Windows Shell COM right-click context menu (including 3rd-party extensions)
    /// for a file or folder at the current cursor position.
    /// </summary>
    public static unsafe bool ShowNativeContextMenu(string path, nint ownerHwnd)
    {
        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
            return false;

        ITEMIDLIST* fullPidl = null;
        var hMenu = HMENU.Null;

        try
        {
            var hr = PInvoke.SHParseDisplayName(path, null, out fullPidl, 0, out _);
            if (hr.Failed || fullPidl == null)
                return false;

            var shellFolderIid = typeof(IShellFolder).GUID;
            ITEMIDLIST* childPidl = null;
            PInvoke.SHBindToParent(fullPidl, &shellFolderIid, out var parentObj, &childPidl);
            if (parentObj is not IShellFolder parentFolder || childPidl == null)
                return false;

            var ctxMenuIid = typeof(IContextMenu).GUID;
            var pidls = new ITEMIDLIST*[1] { childPidl };
            object ctxObj;
            fixed (ITEMIDLIST** pPidls = pidls)
            {
                parentFolder.GetUIObjectOf(new HWND(ownerHwnd), 1, pPidls, &ctxMenuIid, null, out ctxObj);
            }

            if (ctxObj is not IContextMenu ctxMenu)
                return false;

            hMenu = PInvoke.CreatePopupMenu();
            if (hMenu.IsNull)
                return false;

            const uint firstCmdId = 1;
            const uint lastCmdId = 0x7FFF;
            ctxMenu.QueryContextMenu(hMenu, 0, firstCmdId, lastCmdId, CmfNormal);

            PInvoke.GetCursorPos(out var pt);
            PInvoke.SetForegroundWindow(new HWND(ownerHwnd));

            var selected = PInvoke.TrackPopupMenuEx(
                hMenu,
                TpmReturnCmd | TpmRightButton,
                pt.X,
                pt.Y,
                new HWND(ownerHwnd),
                null);

            if (selected.Value >= firstCmdId)
            {
                var cmdOffset = (uint)selected.Value - firstCmdId;
                var invoke = new CMINVOKECOMMANDINFOEX
                {
                    cbSize = (uint)sizeof(CMINVOKECOMMANDINFOEX),
                    fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                    hwnd = new HWND(ownerHwnd),
                    lpVerb = new PCSTR((byte*)(nint)cmdOffset),
                    lpVerbW = new PCWSTR((char*)(nint)cmdOffset),
                    nShow = (int)SHOW_WINDOW_CMD.SW_SHOWNORMAL,
                    ptInvoke = pt,
                };
                ctxMenu.InvokeCommand((CMINVOKECOMMANDINFO*)&invoke);
            }
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (!hMenu.IsNull)
                PInvoke.DestroyMenu(hMenu);
            if (fullPidl != null)
                PInvoke.ILFree(fullPidl);
        }
    }
}
