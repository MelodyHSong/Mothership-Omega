using System.Runtime.InteropServices;

namespace Mothership.Audio;

/// <summary>
/// Minimal Windows Core Audio IPolicyConfig COM interop for instant 1-click
/// default playback / capture / communications device switching on Windows 10 & 11.
/// </summary>
internal static class CoreAudioPolicyConfig
{
    private enum ERole
    {
        Console = 0,
        Multimedia = 1,
        Communications = 2,
    }

    [ComImport]
    [Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClientComObject { }

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string pszDeviceName, out nint ppFormat);
        [PreserveSig] int GetDeviceFormat(string pszDeviceName, int bDefault, out nint ppFormat);
        [PreserveSig] int ResetDeviceFormat(string pszDeviceName);
        [PreserveSig] int SetDeviceFormat(string pszDeviceName, nint pEndpointFormat, nint mixFormat);
        [PreserveSig] int GetProcessingPeriod(string pszDeviceName, int bDefault, out long pmftDefaultPeriod, out long pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod(string pszDeviceName, long pmftPeriod);
        [PreserveSig] int GetShareMode(string pszDeviceName, out nint pMode);
        [PreserveSig] int SetShareMode(string pszDeviceName, nint mode);
        [PreserveSig] int GetPropertyValue(string pszDeviceName, ref PropertyKey key, out PropVariant pv);
        [PreserveSig] int SetPropertyValue(string pszDeviceName, ref PropertyKey key, ref PropVariant pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, int bVisible);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid fmtid;
        public int pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort vt;
        public ushort wReserved1;
        public ushort wReserved2;
        public ushort wReserved3;
        public nint p1;
        public nint p2;
    }

    public static bool SetDefaultEndpoint(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        object? comObj = null;
        try
        {
            comObj = new PolicyConfigClientComObject();
            if (comObj is not IPolicyConfig policy)
                return false;

            int hr1 = policy.SetDefaultEndpoint(deviceId, ERole.Console);
            int hr2 = policy.SetDefaultEndpoint(deviceId, ERole.Multimedia);
            int hr3 = policy.SetDefaultEndpoint(deviceId, ERole.Communications);
            return hr1 == 0 || hr2 == 0 || hr3 == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (comObj is not null)
            {
                try { Marshal.ReleaseComObject(comObj); } catch { }
            }
        }
    }
}
