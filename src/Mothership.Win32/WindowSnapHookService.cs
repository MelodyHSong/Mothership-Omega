using System.Runtime.InteropServices;

namespace Mothership.Win32;

public sealed record SnapZoneRect(
    int Index,
    string Label,
    int X,
    int Y,
    int Width,
    int Height)
{
    public bool Contains(int px, int py) =>
        px >= X && px < X + Width && py >= Y && py < Y + Height;
}

public sealed record SnapDragUpdate(
    nint TargetHwnd,
    MonitorDescriptor Monitor,
    List<SnapZoneRect> Zones,
    int HoveredZoneIndex,
    bool ShiftHeld);

/// <summary>
/// Zero-idle-CPU native Win32 SetWinEventHook (EVENT_SYSTEM_MOVESIZESTART / END) listener
/// for Shift+Drag system-wide window snap zones with DWM invisible-border compensation.
/// </summary>
public sealed class WindowSnapHookService : IDisposable
{
    private const uint EventSystemMoveSizeStart = 0x000A;
    private const uint EventSystemMoveSizeEnd = 0x000B;
    private const uint WineventOutOfContext = 0x0000;
    private const uint WineventSkipOwnProcess = 0x0002;
    private const int VkShift = 0x10;
    private const int GwlStyle = -16;
    private const int WsThickFrame = 0x00040000;
    private const int WsChild = 0x40000000;
    private const int DwmwaExtendedFrameBounds = 9;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    private delegate void WinEventDelegate(
        nint hWinEventHook, uint eventType, nint hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Win32Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
        uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(nint hWinEventHook);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Win32Point lpPoint);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hWnd, out Win32Rect lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hWnd, int nCmdShow);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int dwAttribute, out Win32Rect pvAttribute, int cbAttribute);

    private readonly WinEventDelegate _hookDelegate;
    private nint _hookHandle;
    private Timer? _dragPollTimer;
    private nint _draggingHwnd;
    private SnapZoneRect? _lastHoveredZone;
    private bool _enabled;
    private string _layoutId = "priority";
    private int _gapPx = 8;
    private bool _disposed;

    public event EventHandler<SnapDragUpdate>? DragUpdated;
    public event EventHandler? DragEnded;

    public WindowSnapHookService()
    {
        _hookDelegate = OnWinEvent;
    }

    public void Configure(bool enabled, string layoutId, int gapPx)
    {
        _layoutId = string.IsNullOrWhiteSpace(layoutId) ? "priority" : layoutId.Trim().ToLowerInvariant();
        _gapPx = Math.Clamp(gapPx, 0, 24);

        if (enabled && !_enabled)
        {
            _enabled = true;
            if (_hookHandle == 0)
                _hookHandle = SetWinEventHook(EventSystemMoveSizeStart, EventSystemMoveSizeEnd, 0, _hookDelegate, 0, 0, WineventOutOfContext | WineventSkipOwnProcess);
        }
        else if (!enabled && _enabled)
        {
            _enabled = false;
            StopDragPoll();
            if (_hookHandle != 0)
            {
                UnhookWinEvent(_hookHandle);
                _hookHandle = 0;
            }
            DragEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnWinEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!_enabled || hwnd == 0 || idObject != 0) return;

        if (eventType == EventSystemMoveSizeStart)
        {
            if (!IsSnappableWindow(hwnd)) return;
            _draggingHwnd = hwnd;
            _lastHoveredZone = null;
            _dragPollTimer?.Dispose();
            _dragPollTimer = new Timer(_ => PollActiveDrag(), null, 0, 33);
        }
        else if (eventType == EventSystemMoveSizeEnd)
        {
            var targetHwnd = _draggingHwnd;
            var targetZone = _lastHoveredZone;
            bool shift = (GetAsyncKeyState(VkShift) & 0x8000) != 0;

            StopDragPoll();
            DragEnded?.Invoke(this, EventArgs.Empty);

            if (shift && targetHwnd != 0 && targetZone is not null)
                SnapWindowToRect(targetHwnd, targetZone);
        }
    }

    private void PollActiveDrag()
    {
        var hwnd = _draggingHwnd;
        if (!_enabled || hwnd == 0) return;

        bool shift = (GetAsyncKeyState(VkShift) & 0x8000) != 0;
        if (!shift)
        {
            _lastHoveredZone = null;
            DragEnded?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (!GetCursorPos(out var pt)) return;
        var monitors = MonitorService.GetMonitors();
        var mon = monitors.FirstOrDefault(m =>
            pt.X >= m.BoundsX && pt.X < m.BoundsX + m.BoundsWidth &&
            pt.Y >= m.BoundsY && pt.Y < m.BoundsY + m.BoundsHeight)
            ?? monitors.FirstOrDefault();
        if (mon is null) return;

        var zones = ComputeZones(mon, _layoutId, _gapPx);
        int hovered = -1;
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i].Contains(pt.X, pt.Y))
            {
                hovered = i;
                break;
            }
        }
        _lastHoveredZone = hovered >= 0 ? zones[hovered] : null;
        DragUpdated?.Invoke(this, new SnapDragUpdate(hwnd, mon, zones, hovered, true));
    }

    private void StopDragPoll()
    {
        _draggingHwnd = 0;
        _lastHoveredZone = null;
        _dragPollTimer?.Dispose();
        _dragPollTimer = null;
    }

    private static bool IsSnappableWindow(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        int style = GetWindowLong(hwnd, GwlStyle);
        if ((style & WsChild) != 0) return false;
        return (style & WsThickFrame) != 0;
    }

    public static void SnapWindowToRect(nint hwnd, SnapZoneRect target)
    {
        try
        {
            // Restore first if maximized so SetWindowPos places cleanly
            ShowWindow(hwnd, 9); // SW_RESTORE

            int padLeft = 0, padTop = 0, padRight = 0, padBottom = 0;
            if (GetWindowRect(hwnd, out var winRect) &&
                DwmGetWindowAttribute(hwnd, DwmwaExtendedFrameBounds, out var frameRect, Marshal.SizeOf<Win32Rect>()) == 0)
            {
                padLeft = frameRect.Left - winRect.Left;
                padTop = frameRect.Top - winRect.Top;
                padRight = winRect.Right - frameRect.Right;
                padBottom = winRect.Bottom - frameRect.Bottom;
            }

            int x = target.X - padLeft;
            int y = target.Y - padTop;
            int w = target.Width + padLeft + padRight;
            int h = target.Height + padTop + padBottom;

            SetWindowPos(hwnd, 0, x, y, Math.Max(200, w), Math.Max(150, h), SwpNoZOrder | SwpNoActivate);
        }
        catch { }
    }

    public static List<SnapZoneRect> ComputeZones(MonitorDescriptor mon, string layoutId, int gapPx = 8)
    {
        int g = Math.Clamp(gapPx, 0, 24);
        int wx = mon.WorkX + g;
        int wy = mon.WorkY + g;
        int ww = Math.Max(320, mon.WorkWidth - g * 2);
        int wh = Math.Max(240, mon.WorkHeight - g * 2);

        List<SnapZoneRect> Cols(params (string Name, double Frac)[] specs)
        {
            var list = new List<SnapZoneRect>(specs.Length);
            int totalGap = g * (specs.Length - 1);
            int avail = ww - totalGap;
            int curX = wx;
            for (int i = 0; i < specs.Length; i++)
            {
                int w = i == specs.Length - 1 ? (wx + ww - curX) : (int)Math.Round(avail * specs[i].Frac);
                list.Add(new SnapZoneRect(i + 1, specs[i].Name, curX, wy, w, wh));
                curX += w + g;
            }
            return list;
        }

        return (layoutId ?? "priority").Trim().ToLowerInvariant() switch
        {
            "halves" => Cols(("Left 50%", 0.5), ("Right 50%", 0.5)),
            "thirds" => Cols(("Left 33%", 1.0 / 3.0), ("Center 33%", 1.0 / 3.0), ("Right 33%", 1.0 / 3.0)),
            "focus" => Cols(("Left Wing", 0.20), ("Focus Center 60%", 0.60), ("Right Wing", 0.20)),
            "command" =>
            [
                new(1, "Primary 62%", wx, wy, (int)Math.Round((ww - g) * 0.62), wh),
                new(2, "Top Right", wx + (int)Math.Round((ww - g) * 0.62) + g, wy, ww - (int)Math.Round((ww - g) * 0.62) - g, (wh - g) / 2),
                new(3, "Bottom Right", wx + (int)Math.Round((ww - g) * 0.62) + g, wy + (wh - g) / 2 + g, ww - (int)Math.Round((ww - g) * 0.62) - g, wh - (wh - g) / 2 - g),
            ],
            "quadrants" =>
            [
                new(1, "Top Left", wx, wy, (ww - g) / 2, (wh - g) / 2),
                new(2, "Top Right", wx + (ww - g) / 2 + g, wy, ww - (ww - g) / 2 - g, (wh - g) / 2),
                new(3, "Bottom Left", wx, wy + (wh - g) / 2 + g, (ww - g) / 2, wh - (wh - g) / 2 - g),
                new(4, "Bottom Right", wx + (ww - g) / 2 + g, wy + (wh - g) / 2 + g, ww - (ww - g) / 2 - g, wh - (wh - g) / 2 - g),
            ],
            _ => Cols(("Left 25%", 0.25), ("Center 50%", 0.50), ("Right 25%", 0.25)), // priority
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Configure(false, _layoutId, _gapPx);
    }
}
