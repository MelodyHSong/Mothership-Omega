# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python
# ☆ File Name: overlay_core.py
# ☆ Description: Multi-monitor Win32 positioning (64-bit safe), native Win32
#                dragging, clickthrough helpers, and live system telemetry.
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import ctypes
import sys
import time
from ctypes import wintypes
from datetime import datetime

try:
    import psutil
except ImportError:
    psutil = None

# Win32 Constants
GWL_EXSTYLE = -20
WS_EX_TRANSPARENT = 0x00000020
WS_EX_TOOLWINDOW = 0x00000080
WS_EX_LAYERED = 0x00080000
WS_EX_NOACTIVATE = 0x08000000

GA_ROOT = 2
HWND_TOPMOST = -1
HWND_NOTOPMOST = -2
SWP_NOSIZE = 0x0001
SWP_NOMOVE = 0x0002
SWP_NOACTIVATE = 0x0010
SWP_FRAMECHANGED = 0x0020
SWP_SHOWWINDOW = 0x0040

WM_NCLBUTTONDOWN = 0x00A1
HTCAPTION = 2


class RECT(ctypes.Structure):
    _fields_ = [
        ("left", wintypes.LONG),
        ("top", wintypes.LONG),
        ("right", wintypes.LONG),
        ("bottom", wintypes.LONG),
    ]


class POINT(ctypes.Structure):
    _fields_ = [
        ("x", wintypes.LONG),
        ("y", wintypes.LONG),
    ]


class MONITORINFOEXW(ctypes.Structure):
    _fields_ = [
        ("cbSize", wintypes.DWORD),
        ("rcMonitor", RECT),
        ("rcWork", RECT),
        ("dwFlags", wintypes.DWORD),
        ("szDevice", wintypes.WCHAR * 32),
    ]


class MEMORYSTATUSEX(ctypes.Structure):
    _fields_ = [
        ("dwLength", wintypes.DWORD),
        ("dwMemoryLoad", wintypes.DWORD),
        ("ullTotalPhys", ctypes.c_uint64),
        ("ullAvailPhys", ctypes.c_uint64),
        ("ullTotalPageFile", ctypes.c_uint64),
        ("ullAvailPageFile", ctypes.c_uint64),
        ("ullTotalVirtual", ctypes.c_uint64),
        ("ullAvailVirtual", ctypes.c_uint64),
        ("ullAvailExtendedVirtual", ctypes.c_uint64),
    ]


# Configure 64-bit-safe Win32 function prototypes once
_USER32 = None
if sys.platform == "win32":
    _USER32 = ctypes.windll.user32
    _LONG_PTR = ctypes.c_ssize_t

    _USER32.GetAncestor.argtypes = [wintypes.HWND, wintypes.UINT]
    _USER32.GetAncestor.restype = wintypes.HWND

    if hasattr(_USER32, "GetWindowLongPtrW"):
        _GET_WLONG = _USER32.GetWindowLongPtrW
        _SET_WLONG = _USER32.SetWindowLongPtrW
    else:
        _GET_WLONG = _USER32.GetWindowLongW
        _SET_WLONG = _USER32.SetWindowLongW

    _GET_WLONG.argtypes = [wintypes.HWND, ctypes.c_int]
    _GET_WLONG.restype = _LONG_PTR
    _SET_WLONG.argtypes = [wintypes.HWND, ctypes.c_int, _LONG_PTR]
    _SET_WLONG.restype = _LONG_PTR

    _USER32.SetWindowPos.argtypes = [
        wintypes.HWND,
        wintypes.HWND,
        ctypes.c_int,
        ctypes.c_int,
        ctypes.c_int,
        ctypes.c_int,
        wintypes.UINT,
    ]
    _USER32.SetWindowPos.restype = wintypes.BOOL

    _USER32.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(RECT)]
    _USER32.GetWindowRect.restype = wintypes.BOOL

    _USER32.GetCursorPos.argtypes = [ctypes.POINTER(POINT)]
    _USER32.GetCursorPos.restype = wintypes.BOOL


def enable_dpi_awareness():
    if sys.platform != "win32":
        return
    try:
        # Per-monitor DPI aware v2 (or fallback v1) so multi-monitor 1080p + 4K coords match everywhere
        ctypes.windll.shcore.SetProcessDpiAwareness(2)
    except Exception:
        try:
            ctypes.windll.user32.SetProcessDPIAware()
        except Exception:
            pass


def _describe_monitor_position(mon, primary_bounds):
    if mon["primary"]:
        return "Primary"
    b = mon["bounds"]
    cx = b["x"] + b["w"] / 2.0
    cy = b["y"] + b["h"] / 2.0
    px0, py0 = primary_bounds["x"], primary_bounds["y"]
    px1, py1 = px0 + primary_bounds["w"], py0 + primary_bounds["h"]

    parts = []
    if cy < py0:
        parts.append("Top")
    elif cy > py1:
        parts.append("Bottom")
    if cx < px0:
        parts.append("Left")
    elif cx > px1:
        parts.append("Right")
    return " ".join(parts) if parts else "Secondary"


def get_monitors():
    """Return all connected displays with exact virtual-desktop work areas & spatial labels."""
    if sys.platform != "win32":
        return [
            {
                "index": 0,
                "device": "DISPLAY1",
                "primary": True,
                "label": "Monitor 1 (Primary • 1920×1080)",
                "bounds": {"x": 0, "y": 0, "w": 1920, "h": 1080},
                "work": {"x": 0, "y": 0, "w": 1920, "h": 1040},
            }
        ]

    raw_monitors = []

    def _cb(hmon, _hdc, _lprect, _lparam):
        mi = MONITORINFOEXW()
        mi.cbSize = ctypes.sizeof(MONITORINFOEXW)
        if _USER32.GetMonitorInfoW(hmon, ctypes.byref(mi)):
            r = mi.rcMonitor
            w = mi.rcWork
            raw_monitors.append(
                {
                    "device": mi.szDevice,
                    "primary": bool(mi.dwFlags & 1),
                    "bounds": {"x": r.left, "y": r.top, "w": r.right - r.left, "h": r.bottom - r.top},
                    "work": {"x": w.left, "y": w.top, "w": w.right - w.left, "h": w.bottom - w.top},
                }
            )
        return 1

    proc_type = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HMONITOR, wintypes.HDC, ctypes.POINTER(RECT), wintypes.LPARAM)
    _USER32.EnumDisplayMonitors(0, 0, proc_type(_cb), 0)

    # Sort consistently: Primary first, then left-to-right, top-to-bottom
    raw_monitors.sort(key=lambda m: (0 if m["primary"] else 1, m["bounds"]["x"], m["bounds"]["y"]))

    primary_bounds = next((m["bounds"] for m in raw_monitors if m["primary"]), raw_monitors[0]["bounds"]) if raw_monitors else {"x": 0, "y": 0, "w": 1920, "h": 1080}

    monitors = []
    for idx, m in enumerate(raw_monitors):
        b = m["bounds"]
        pos_tag = _describe_monitor_position(m, primary_bounds)
        m["index"] = idx
        m["label"] = f"Monitor {idx + 1} ({pos_tag} • {b['w']}×{b['h']})"
        monitors.append(m)

    return monitors


SIZE_PRESETS = {
    "compact": {"scale": 0.85, "width": 250, "pad": 12},
    "medium": {"scale": 1.0, "width": 300, "pad": 14},
    "large": {"scale": 1.25, "width": 365, "pad": 18},
    "xl": {"scale": 1.5, "width": 440, "pad": 22},
}


def compute_overlay_position(monitor, width, height, anchor="top-right", margin_x=24, margin_y=24, custom_x=40, custom_y=40):
    """Compute exact virtual-screen (x, y) on the chosen monitor (handles negative coords safely)."""
    work = monitor["work"]
    wx, wy, ww, wh = work["x"], work["y"], work["w"], work["h"]

    anchor = (anchor or "top-right").lower()
    if anchor == "top-left":
        x = wx + margin_x
        y = wy + margin_y
    elif anchor == "top-center":
        x = wx + (ww - width) // 2 + margin_x
        y = wy + margin_y
    elif anchor == "top-right":
        x = wx + ww - width - margin_x
        y = wy + margin_y
    elif anchor == "bottom-left":
        x = wx + margin_x
        y = wy + wh - height - margin_y
    elif anchor == "bottom-center":
        x = wx + (ww - width) // 2 + margin_x
        y = wy + wh - height - margin_y
    elif anchor == "bottom-right":
        x = wx + ww - width - margin_x
        y = wy + wh - height - margin_y
    elif anchor == "center":
        x = wx + (ww - width) // 2
        y = wy + (wh - height) // 2
    else:  # custom (relative to chosen monitor work origin, safely clamped inside monitor)
        cx = max(0, min(max(0, ww - width), int(custom_x)))
        cy = max(0, min(max(0, wh - height), int(custom_y)))
        x = wx + cx
        y = wy + cy

    return int(x), int(y)


def get_top_hwnd(tk_root):
    if sys.platform != "win32":
        return 0
    raw = tk_root.winfo_id()
    return _USER32.GetAncestor(wintypes.HWND(raw), GA_ROOT) or raw


def get_window_rect(tk_root):
    """Return actual virtual-screen (x, y, w, h) of the top-level window via Win32 GetWindowRect."""
    if sys.platform != "win32":
        return (tk_root.winfo_x(), tk_root.winfo_y(), tk_root.winfo_width(), tk_root.winfo_height())
    hwnd = get_top_hwnd(tk_root)
    rc = RECT()
    if _USER32.GetWindowRect(wintypes.HWND(hwnd), ctypes.byref(rc)):
        return (int(rc.left), int(rc.top), int(rc.right - rc.left), int(rc.bottom - rc.top))
    return (0, 0, tk_root.winfo_width(), tk_root.winfo_height())


def get_cursor_pos():
    """Return true physical virtual-desktop cursor (x, y) via Win32 GetCursorPos."""
    if sys.platform != "win32":
        return (0, 0)
    pt = POINT()
    if _USER32.GetCursorPos(ctypes.byref(pt)):
        return (int(pt.x), int(pt.y))
    return (0, 0)


def move_window_fast(tk_root, x, y, topmost=True):
    """Move overlay smoothly without resizing or entering a modal message loop."""
    if sys.platform != "win32":
        return
    hwnd = get_top_hwnd(tk_root)
    z_order = wintypes.HWND(HWND_TOPMOST if topmost else HWND_NOTOPMOST)
    _USER32.SetWindowPos(
        wintypes.HWND(hwnd),
        z_order,
        int(x),
        int(y),
        0,
        0,
        SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW,
    )


def apply_win32_overlay_style(tk_root, clickthrough=True, topmost=True, x=None, y=None, w=None, h=None):
    """Apply clickthrough (WS_EX_TRANSPARENT), toolwindow, and exact 64-bit-safe SetWindowPos."""
    if sys.platform != "win32":
        return

    hwnd = get_top_hwnd(tk_root)
    ex_style = _GET_WLONG(wintypes.HWND(hwnd), GWL_EXSTYLE)
    ex_style |= WS_EX_LAYERED | WS_EX_TOOLWINDOW

    if clickthrough:
        ex_style |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE
    else:
        ex_style &= ~WS_EX_TRANSPARENT
        ex_style &= ~WS_EX_NOACTIVATE

    _SET_WLONG(wintypes.HWND(hwnd), GWL_EXSTYLE, ex_style)

    z_order = wintypes.HWND(HWND_TOPMOST if topmost else HWND_NOTOPMOST)
    flags = SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_FRAMECHANGED
    if x is not None and y is not None and w is not None and h is not None:
        _USER32.SetWindowPos(wintypes.HWND(hwnd), z_order, int(x), int(y), int(w), int(h), flags)
    else:
        _USER32.SetWindowPos(wintypes.HWND(hwnd), z_order, 0, 0, 0, 0, flags | SWP_NOMOVE | SWP_NOSIZE)


class SystemTelemetry:
    """Lightweight live system metrics collector (psutil with Win32 fallbacks)."""

    def __init__(self, drive="C:\\"):
        self.drive = drive
        self._last_net = None
        self._last_net_ts = None
        if psutil:
            try:
                psutil.cpu_percent(interval=None)
                self._last_net = psutil.net_io_counters()
                self._last_net_ts = time.monotonic()
            except Exception:
                pass

    def _fallback_ram(self):
        st = MEMORYSTATUSEX()
        st.dwLength = ctypes.sizeof(MEMORYSTATUSEX)
        if ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(st)):
            total = st.ullTotalPhys / (1024 ** 3)
            used = (st.ullTotalPhys - st.ullAvailPhys) / (1024 ** 3)
            return float(st.dwMemoryLoad), used, total
        return 0.0, 0.0, 0.0

    def snapshot(self, time_24h=False, show_seconds=False):
        now = datetime.now()
        if time_24h:
            time_fmt = "%H:%M:%S" if show_seconds else "%H:%M"
        else:
            time_fmt = "%I:%M:%S %p" if show_seconds else "%I:%M %p"
        time_str = now.strftime(time_fmt).lstrip("0")
        date_str = now.strftime("%a • %b %d, %Y")

        cpu_pct = 0.0
        ram_pct, ram_used, ram_total = 0.0, 0.0, 0.0
        disk_pct, disk_free, disk_total = 0.0, 0.0, 0.0
        net_down_kbs, net_up_kbs = 0.0, 0.0
        uptime_str = ""
        battery_pct = None
        battery_plugged = False

        if psutil:
            try:
                cpu_pct = float(psutil.cpu_percent(interval=None))
            except Exception:
                pass
            try:
                vm = psutil.virtual_memory()
                ram_pct = float(vm.percent)
                ram_used = vm.used / (1024 ** 3)
                ram_total = vm.total / (1024 ** 3)
            except Exception:
                ram_pct, ram_used, ram_total = self._fallback_ram()
            try:
                du = psutil.disk_usage(self.drive)
                disk_pct = float(du.percent)
                disk_free = du.free / (1024 ** 3)
                disk_total = du.total / (1024 ** 3)
            except Exception:
                pass
            try:
                cur_net = psutil.net_io_counters()
                cur_ts = time.monotonic()
                if self._last_net and self._last_net_ts:
                    dt = max(0.1, cur_ts - self._last_net_ts)
                    net_down_kbs = max(0.0, (cur_net.bytes_recv - self._last_net.bytes_recv) / 1024.0 / dt)
                    net_up_kbs = max(0.0, (cur_net.bytes_sent - self._last_net.bytes_sent) / 1024.0 / dt)
                self._last_net = cur_net
                self._last_net_ts = cur_ts
            except Exception:
                pass
            try:
                boot = psutil.boot_time()
                up_sec = max(0, int(time.time() - boot))
                hrs, rem = divmod(up_sec, 3600)
                mins, _ = divmod(rem, 60)
                days, hrs = divmod(hrs, 24)
                uptime_str = f"{days}d {hrs}h {mins}m" if days > 0 else f"{hrs}h {mins}m"
            except Exception:
                pass
            try:
                batt = psutil.sensors_battery()
                if batt is not None:
                    battery_pct = float(batt.percent)
                    battery_plugged = bool(batt.power_plugged)
            except Exception:
                pass
        else:
            ram_pct, ram_used, ram_total = self._fallback_ram()

        return {
            "time_str": time_str,
            "date_str": date_str,
            "cpu_pct": cpu_pct,
            "ram_pct": ram_pct,
            "ram_used_gb": ram_used,
            "ram_total_gb": ram_total,
            "disk_pct": disk_pct,
            "disk_free_gb": disk_free,
            "disk_total_gb": disk_total,
            "disk_drive": self.drive.rstrip("\\"),
            "net_down_kbs": net_down_kbs,
            "net_up_kbs": net_up_kbs,
            "uptime_str": uptime_str,
            "battery_pct": battery_pct,
            "battery_plugged": battery_plugged,
        }
