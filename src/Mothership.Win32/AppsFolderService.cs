using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace Mothership.Win32;

public sealed record InstalledWindowsApp(string Name, string AppUserModelId);

public static class AppsFolderService
{
    private static readonly Lock CacheLock = new();
    private static List<InstalledWindowsApp>? _cachedApps;

    public static List<InstalledWindowsApp> GetInstalledAppsCached(bool forceRefresh = false)
    {
        lock (CacheLock)
        {
            if (!forceRefresh && _cachedApps is { Count: > 0 })
                return [.. _cachedApps];
            _cachedApps = GetInstalledApps();
            return [.. _cachedApps];
        }
    }

    public static unsafe List<InstalledWindowsApp> GetInstalledApps()
    {
        var apps = new List<InstalledWindowsApp>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ITEMIDLIST* pidlFolder = null;
        try
        {
            var hr = PInvoke.SHGetKnownFolderIDList(PInvoke.FOLDERID_AppsFolder, 0, default, out pidlFolder);
            if (hr.Failed || pidlFolder == null)
                return apps;

            var shellFolderIid = typeof(IShellFolder).GUID;
            PInvoke.SHBindToObject(null, pidlFolder, null, &shellFolderIid, out var folderObj);
            if (folderObj is not IShellFolder folder)
                return apps;

            folder.EnumObjects(default, (uint)(_SHCONTF.SHCONTF_NONFOLDERS | _SHCONTF.SHCONTF_INCLUDEHIDDEN), out var enumList);
            if (enumList is null)
                return apps;

            var aumidKey = PInvoke.PKEY_AppUserModel_ID;
            var batch = new ITEMIDLIST*[1];

            while (true)
            {
                uint fetched = 0;
                fixed (ITEMIDLIST** pBatch = batch)
                {
                    var nextHr = enumList.Next(1, pBatch, &fetched);
                    if (nextHr.Failed || fetched == 0 || batch[0] == null)
                        break;
                }

                var childPidl = batch[0];
                try
                {
                    var shellItemIid = typeof(IShellItem2).GUID;
                    var itemHr = PInvoke.SHCreateItemWithParent(
                        null,
                        folder,
                        childPidl,
                        &shellItemIid,
                        out var itemObj);

                    if (itemHr.Succeeded && itemObj is IShellItem2 item2)
                    {
                        item2.GetDisplayName(SIGDN.SIGDN_NORMALDISPLAY, out var namePtr);
                        var displayName = namePtr.ToString();
                        if (namePtr.Value != null)
                            PInvoke.CoTaskMemFree(namePtr.Value);

                        string? aumid = null;
                        try
                        {
                            PWSTR aumidPtr = default;
                            item2.GetString(&aumidKey, &aumidPtr);
                            aumid = aumidPtr.ToString();
                            if (aumidPtr.Value != null)
                                PInvoke.CoTaskMemFree(aumidPtr.Value);
                        }
                        catch
                        {
                            // Fallback to parsing name if AUMID property isn't present
                            try
                            {
                                item2.GetDisplayName(SIGDN.SIGDN_DESKTOPABSOLUTEPARSING, out var parsePtr);
                                aumid = parsePtr.ToString();
                                if (parsePtr.Value != null)
                                    PInvoke.CoTaskMemFree(parsePtr.Value);
                            }
                            catch { }
                        }

                        if (!string.IsNullOrWhiteSpace(displayName) &&
                            !string.IsNullOrWhiteSpace(aumid) &&
                            seen.Add(displayName + "|" + aumid))
                        {
                            apps.Add(new InstalledWindowsApp(displayName.Trim(), aumid.Trim()));
                        }
                    }
                }
                catch
                {
                    // Skip unreadable shell items cleanly
                }
                finally
                {
                    PInvoke.ILFree(childPidl);
                }
            }
        }
        catch
        {
            // Graceful empty fallback if shell COM is unavailable
        }
        finally
        {
            if (pidlFolder != null)
                PInvoke.ILFree(pidlFolder);
        }

        apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return apps;
    }

    public static void LaunchApp(InstalledWindowsApp app)
    {
        var arg = app.AppUserModelId.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
            ? app.AppUserModelId
            : $"shell:AppsFolder\\{app.AppUserModelId}";

        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = arg,
            UseShellExecute = true,
        });
    }
}
