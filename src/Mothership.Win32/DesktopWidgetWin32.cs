using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Mothership.Win32;

public enum WidgetZLayer
{
    AlwaysOnTop,
    DesktopPinned,
}

/// <summary>
/// Native Win32 window-layering helpers for Rainmeter-style WPF desktop widgets:
/// click-through toggling (WS_EX_TRANSPARENT), hiding from Alt+Tab (WS_EX_TOOLWINDOW),
/// Win+D survival (HWND_BOTTOM / Progman desktop layer), and exact multi-monitor placement.
/// </summary>
public static class DesktopWidgetWin32
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    public const int WmWindowPosChanging = 0x0046;

    public static void ApplyWidgetStyle(nint hwnd, bool clickThrough, WidgetZLayer layer, int x, int y, int width, int height)
    {
        var h = new HWND(hwnd);
        int exStyle = PInvoke.GetWindowLong(h, (WINDOW_LONG_PTR_INDEX)GwlExStyle);
        exStyle |= WsExToolWindow;

        if (clickThrough)
            exStyle |= WsExTransparent | WsExNoActivate;
        else
            exStyle &= ~(WsExTransparent | WsExNoActivate);

        PInvoke.SetWindowLong(h, (WINDOW_LONG_PTR_INDEX)GwlExStyle, exStyle);

        var insertAfter = layer == WidgetZLayer.AlwaysOnTop
            ? new HWND(-1)  // HWND_TOPMOST
            : new HWND(1);  // HWND_BOTTOM (stays behind normal windows, survives Win+D via WndProc hook)

        PInvoke.SetWindowPos(
            h,
            insertAfter,
            x,
            y,
            width,
            height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public static void SetWidgetClickThroughOnly(nint hwnd, bool clickThrough)
    {
        var h = new HWND(hwnd);
        int exStyle = PInvoke.GetWindowLong(h, (WINDOW_LONG_PTR_INDEX)GwlExStyle);
        exStyle |= WsExToolWindow;
        if (clickThrough)
            exStyle |= WsExTransparent | WsExNoActivate;
        else
            exStyle &= ~(WsExTransparent | WsExNoActivate);
        PInvoke.SetWindowLong(h, (WINDOW_LONG_PTR_INDEX)GwlExStyle, exStyle);

        PInvoke.SetWindowPos(
            h,
            HWND.Null,
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE |
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE |
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    public static void SendToDesktopBottom(nint hwnd)
    {
        PInvoke.SetWindowPos(
            new HWND(hwnd),
            new HWND(1), // HWND_BOTTOM
            0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    public static (int X, int Y, int Width, int Height) GetRect(nint hwnd)
    {
        if (PInvoke.GetWindowRect(new HWND(hwnd), out var rc))
            return (rc.left, rc.top, rc.right - rc.left, rc.bottom - rc.top);
        return (0, 0, 0, 0);
    }

    public static (int X, int Y) GetCursorPosition()
    {
        return PInvoke.GetCursorPos(out var pt) ? (pt.X, pt.Y) : (0, 0);
    }

    public static void MoveFast(nint hwnd, int x, int y, WidgetZLayer layer)
    {
        var insertAfter = layer == WidgetZLayer.AlwaysOnTop ? new HWND(-1) : new HWND(1);
        PInvoke.SetWindowPos(
            new HWND(hwnd),
            insertAfter,
            x, y, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }

    public static void PositionOwnedOverlay(nint hwnd, int x, int y, int width, int height)
    {
        SetWidgetClickThroughOnly(hwnd, clickThrough: true);
        PInvoke.SetWindowPos(
            new HWND(hwnd),
            HWND.Null,
            x, y, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);
    }
}
