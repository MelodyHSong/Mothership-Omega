using System.Runtime.InteropServices;

namespace Mothership.Win32;

/// <summary>
/// Pure Win32 IShellItemImageFactory extractor for native Windows app icons
/// (both Win32 .exe and Store/UWP apps) plus LockWorkStation helper.
/// </summary>
public static class AppIconExtractor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int cx;
        public int cy;
    }

    [Flags]
    private enum Siigbf
    {
        ResizeToFit = 0x00,
        BiggerSizeOk = 0x01,
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, Siigbf flags, out nint phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        nint pbc,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(nint hObject);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LockWorkStation();

    public static nint TryExtractAppHBitmap(string appUserModelId, int size = 36)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId))
            return 0;

        var parsingName = appUserModelId.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            ? appUserModelId
            : $"shell:AppsFolder\\{appUserModelId}";

        IShellItemImageFactory? factory = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            int hr = SHCreateItemFromParsingName(parsingName, 0, ref iid, out factory);
            if (hr != 0 || factory is null)
                return 0;

            var sz = new NativeSize { cx = size, cy = size };
            hr = factory.GetImage(sz, Siigbf.BiggerSizeOk | Siigbf.ResizeToFit, out var hBitmap);
            return hr == 0 ? hBitmap : 0;
        }
        catch
        {
            return 0;
        }
        finally
        {
            if (factory is not null)
            {
                try { Marshal.ReleaseComObject(factory); } catch { }
            }
        }
    }
}
