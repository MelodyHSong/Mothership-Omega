using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Mothership.Win32;

public sealed record MonitorDescriptor(
    int Index,
    string DeviceName,
    string Label,
    bool IsPrimary,
    int BoundsX,
    int BoundsY,
    int BoundsWidth,
    int BoundsHeight,
    int WorkX,
    int WorkY,
    int WorkWidth,
    int WorkHeight);

public static class MonitorService
{
    public static unsafe List<MonitorDescriptor> GetMonitors()
    {
        var raw = new List<(string Device, bool Primary, RECT Bounds, RECT Work)>();

        BOOL Callback(HMONITOR hMon, HDC hdc, RECT* lprc, LPARAM lparam)
        {
            var info = new MONITORINFOEXW();
            info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (PInvoke.GetMonitorInfo(hMon, (MONITORINFO*)&info))
            {
                var dev = info.szDevice.ToString().TrimEnd('\0');
                var primary = (info.monitorInfo.dwFlags & 1) != 0;
                raw.Add((dev, primary, info.monitorInfo.rcMonitor, info.monitorInfo.rcWork));
            }
            return true;
        }

        PInvoke.EnumDisplayMonitors(default, (RECT*)null, Callback, default);

        raw.Sort((a, b) =>
        {
            var p = (a.Primary ? 0 : 1).CompareTo(b.Primary ? 0 : 1);
            if (p != 0) return p;
            var x = a.Bounds.left.CompareTo(b.Bounds.left);
            return x != 0 ? x : a.Bounds.top.CompareTo(b.Bounds.top);
        });

        var primaryBounds = raw.FirstOrDefault(r => r.Primary).Bounds;
        var list = new List<MonitorDescriptor>(raw.Count);

        for (int i = 0; i < raw.Count; i++)
        {
            var (dev, prim, b, w) = raw[i];
            int bw = b.right - b.left;
            int bh = b.bottom - b.top;
            int ww = w.right - w.left;
            int wh = w.bottom - w.top;
            var posTag = prim ? "Primary" : DescribeRelative(b, primaryBounds);
            var label = $"Monitor {i + 1} ({posTag} • {bw}×{bh})";
            list.Add(new MonitorDescriptor(i, dev, label, prim, b.left, b.top, bw, bh, w.left, w.top, ww, wh));
        }

        return list;
    }

    public static void DockWindowToMonitor(nint hwnd, MonitorDescriptor mon, int margin = 12)
    {
        int x = mon.WorkX + margin;
        int y = mon.WorkY + margin;
        int w = Math.Max(640, mon.WorkWidth - margin * 2);
        int h = Math.Max(480, mon.WorkHeight - margin * 2);

        PInvoke.SetWindowPos(
            new HWND(hwnd),
            HWND.Null,
            x,
            y,
            w,
            h,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public static void CenterWindowOnMonitor(nint hwnd, MonitorDescriptor mon, int width, int height, double topBiasRatio = 0.24)
    {
        int x = mon.WorkX + (mon.WorkWidth - width) / 2;
        int y = mon.WorkY + (int)((mon.WorkHeight - height) * topBiasRatio);

        PInvoke.SetWindowPos(
            new HWND(hwnd),
            new HWND(-1), // HWND_TOPMOST
            x,
            y,
            width,
            height,
            SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public static void BringToFront(nint hwnd)
    {
        var h = new HWND(hwnd);
        PInvoke.ShowWindow(h, SHOW_WINDOW_CMD.SW_RESTORE);
        PInvoke.SetForegroundWindow(h);
    }

    private static string DescribeRelative(RECT b, RECT primary)
    {
        double cx = b.left + (b.right - b.left) / 2.0;
        double cy = b.top + (b.bottom - b.top) / 2.0;
        var parts = new List<string>(2);
        if (cy < primary.top) parts.Add("Top");
        else if (cy > primary.bottom) parts.Add("Bottom");
        if (cx < primary.left) parts.Add("Left");
        else if (cx > primary.right) parts.Add("Right");
        return parts.Count > 0 ? string.Join(' ', parts) : "Secondary";
    }
}
