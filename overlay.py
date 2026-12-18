# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python (Tkinter + Win32)
# ☆ File Name: overlay.py
# ☆ Description: Møthership Ω Floating Telemetry Overlay — cozy, clickthrough,
#                multi-monitor desktop HUD with native Win32 dragging and live
#                hot-reload from config.json.
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import json
import os
import subprocess
import sys
import tkinter as tk
import traceback

from overlay_core import (
    SIZE_PRESETS,
    SystemTelemetry,
    apply_win32_overlay_style,
    compute_overlay_position,
    enable_dpi_awareness,
    get_cursor_pos,
    get_monitors,
    get_window_rect,
    move_window_fast,
)

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

enable_dpi_awareness()

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
CONFIG_PATH = os.path.join(BASE_DIR, "config.json")
DECK_PY = os.path.join(BASE_DIR, "deck.py")
PID_DIR = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "MothershipOmega")
PID_PATH = os.path.join(PID_DIR, "overlay.pid")

THEMES = {
    "warm_cosmic": {
        "bg": "#14121B",
        "surface": "#252035",
        "border": "#4A3F68",
        "fg": "#ECE6DF",
        "muted": "#9E95B0",
        "dim": "#6E6582",
        "gold": "#F3D285",
        "peach": "#F5B895",
        "mint": "#98E2C6",
        "lavender": "#C4B5FD",
        "coral": "#F28B82",
        "sky": "#A5D8FF",
    },
    "nebula_peach": {
        "bg": "#191418",
        "surface": "#2E242B",
        "border": "#57434F",
        "fg": "#F5EBE4",
        "muted": "#B09BA2",
        "dim": "#7A666D",
        "gold": "#FAD692",
        "peach": "#FFAD8F",
        "mint": "#A8E0BA",
        "lavender": "#EEB3D7",
        "coral": "#F57E82",
        "sky": "#B8DAFF",
    },
    "starlight_mint": {
        "bg": "#10181B",
        "surface": "#1E2E35",
        "border": "#36545F",
        "fg": "#E6F2EF",
        "muted": "#8DAAB0",
        "dim": "#5B7479",
        "gold": "#F2DE94",
        "peach": "#8AE6CE",
        "mint": "#A2F0B6",
        "lavender": "#BDC4FF",
        "coral": "#F49090",
        "sky": "#94DAFF",
    },
    "midnight_lavender": {
        "bg": "#13111E",
        "surface": "#25213D",
        "border": "#4B4275",
        "fg": "#EEEAF8",
        "muted": "#A298BF",
        "dim": "#6D638A",
        "gold": "#F7E29A",
        "peach": "#CDB6FF",
        "mint": "#9AE8D4",
        "lavender": "#F4B8DA",
        "coral": "#F58694",
        "sky": "#A8D2FF",
    },
}

DEFAULT_OVERLAY_CFG = {
    "enabled": True,
    "monitor": 0,
    "anchor": "top-right",
    "size": "medium",
    "scale": 1.0,
    "margin_x": 24,
    "margin_y": 24,
    "custom_x": 40,
    "custom_y": 40,
    "opacity": 0.88,
    "clickthrough": True,
    "always_on_top": True,
    "refresh_ms": 1000,
    "time_24h": False,
    "show_seconds": False,
    "show_date": True,
    "show_cpu": True,
    "show_ram": True,
    "show_disk": True,
    "show_net": True,
    "show_uptime": True,
    "disk_drive": "C:\\",
}


def load_full_config():
    if os.path.exists(CONFIG_PATH):
        try:
            with open(CONFIG_PATH, "r", encoding="utf-8") as f:
                return json.load(f)
        except Exception:
            pass
    return {}


def save_full_config(cfg):
    try:
        with open(CONFIG_PATH, "w", encoding="utf-8") as f:
            json.dump(cfg, f, indent=2, ensure_ascii=False)
            f.write("\n")
    except Exception:
        pass


def get_overlay_cfg(full_cfg):
    merged = dict(DEFAULT_OVERLAY_CFG)
    raw = full_cfg.get("overlay", {})
    if isinstance(raw, dict):
        merged.update(raw)
    return merged


def format_rate(kbs):
    if kbs >= 1024.0:
        return f"{kbs / 1024.0:.1f} MB/s"
    return f"{kbs:.0f} KB/s"


def write_pid_file():
    try:
        os.makedirs(PID_DIR, exist_ok=True)
        with open(PID_PATH, "w", encoding="ascii") as f:
            f.write(str(os.getpid()))
    except Exception:
        pass


def remove_pid_file():
    try:
        if os.path.exists(PID_PATH):
            with open(PID_PATH, "r", encoding="ascii") as f:
                if f.read().strip() == str(os.getpid()):
                    os.remove(PID_PATH)
    except Exception:
        pass


class MothershipOverlay:
    def __init__(self, root):
        self.root = root
        self.root.title("Møthership Ω Overlay")
        self.root.overrideredirect(True)

        self.config_mtime = self._get_config_mtime()
        self.full_cfg = load_full_config()
        self.ov_cfg = get_overlay_cfg(self.full_cfg)
        self.palette_key = self.full_cfg.get("theme", {}).get("palette", "warm_cosmic")
        self.t = THEMES.get(self.palette_key, THEMES["warm_cosmic"])

        self.monitors = get_monitors()
        self.telemetry = SystemTelemetry(drive=self.ov_cfg.get("disk_drive", "C:\\"))

        self._win_pos = (0, 0)
        self._win_size = (300, 220)
        self._is_dragging = False
        self._drag_offset = None
        self._telemetry_after_id = None

        # Bind once on root (Tkinter bindtags automatically route child clicks to root once!)
        self.root.bind("<ButtonPress-1>", self._on_drag_start)
        self.root.bind("<B1-Motion>", self._on_drag_move)
        self.root.bind("<ButtonRelease-1>", self._on_drag_end)
        self.root.bind("<Button-3>", self._on_right_click)

        self.build_ui()
        self.position_and_style()
        self.update_telemetry()
        self.root.after(400, self.watch_config)

    def _get_config_mtime(self):
        try:
            return os.path.getmtime(CONFIG_PATH)
        except OSError:
            return 0.0

    def _get_scale_and_width(self):
        preset = SIZE_PRESETS.get(str(self.ov_cfg.get("size", "medium")).lower(), SIZE_PRESETS["medium"])
        custom_scale = float(self.ov_cfg.get("scale", 1.0) or 1.0)
        scale = max(0.65, min(2.2, preset["scale"] * custom_scale))
        width = int(preset["width"] * custom_scale)
        pad = max(8, int(preset["pad"] * custom_scale))
        return scale, width, pad

    def build_ui(self):
        for child in self.root.winfo_children():
            child.destroy()

        t = self.t
        ov = self.ov_cfg
        scale, width, pad = self._get_scale_and_width()
        is_clickthrough = bool(ov.get("clickthrough", True))

        def fs(base):
            return max(7, int(round(base * scale)))

        # Highlight border in warm peach when unlocked so drag mode is unmistakable
        border_col = t["border"] if is_clickthrough else t["peach"]
        cursor_shape = "" if is_clickthrough else "fleur"
        self.root.configure(bg=border_col, cursor=cursor_shape)

        # Main card with clean 1-2px border
        bw = 1 if is_clickthrough else 2
        self.card = tk.Frame(self.root, bg=t["bg"], padx=pad, pady=pad, cursor=cursor_shape)
        self.card.pack(fill="both", expand=True, padx=bw, pady=bw)

        # Header row: Ω >_ Møthership   ☆ (or ✥ DRAG pill when unlocked)
        hdr = tk.Frame(self.card, bg=t["bg"], cursor=cursor_shape)
        hdr.pack(fill="x", pady=(0, max(3, int(4 * scale))))

        tk.Label(hdr, text="Ω >_", font=("Cascadia Code", fs(9), "bold"), fg=t["gold"], bg=t["bg"], cursor=cursor_shape).pack(side="left")
        tk.Label(hdr, text=" Møthership", font=("Segoe UI", fs(8), "bold"), fg=t["muted"], bg=t["bg"], cursor=cursor_shape).pack(side="left")

        if is_clickthrough:
            tk.Label(hdr, text="☆", font=("Segoe UI", fs(9)), fg=t["gold"], bg=t["bg"]).pack(side="right")
        else:
            tk.Label(
                hdr,
                text=" ✥ DRAG ",
                font=("Consolas", fs(7), "bold"),
                fg=t["bg"],
                bg=t["peach"],
                cursor=cursor_shape,
            ).pack(side="right")

        # Hero Clock & Date
        self.lbl_time = tk.Label(
            self.card,
            text="--:--",
            font=("Cascadia Code", fs(22), "bold"),
            fg=t["fg"],
            bg=t["bg"],
            anchor="w",
            cursor=cursor_shape,
        )
        self.lbl_time.pack(fill="x")

        self.lbl_date = None
        if ov.get("show_date", True):
            self.lbl_date = tk.Label(
                self.card,
                text="---",
                font=("Segoe UI", fs(9)),
                fg=t["peach"],
                bg=t["bg"],
                anchor="w",
                cursor=cursor_shape,
            )
            self.lbl_date.pack(fill="x", pady=(0, max(4, int(6 * scale))))

        # Divider
        has_metrics = any(ov.get(k, True) for k in ("show_cpu", "show_ram", "show_disk", "show_net", "show_uptime"))
        if has_metrics:
            tk.Frame(self.card, bg=t["surface"], height=1).pack(fill="x", pady=(2, max(5, int(7 * scale))))

        self.bars = {}
        bar_h = max(4, int(5 * scale))

        def add_bar_row(key, label_text, accent_color):
            row = tk.Frame(self.card, bg=t["bg"], cursor=cursor_shape)
            row.pack(fill="x", pady=max(2, int(3 * scale)))

            top = tk.Frame(row, bg=t["bg"], cursor=cursor_shape)
            top.pack(fill="x")
            tk.Label(top, text=label_text, font=("Consolas", fs(8), "bold"), fg=t["muted"], bg=t["bg"], cursor=cursor_shape).pack(side="left")
            val_lbl = tk.Label(top, text="0%", font=("Consolas", fs(8)), fg=t["fg"], bg=t["bg"], cursor=cursor_shape)
            val_lbl.pack(side="right")

            track = tk.Canvas(row, height=bar_h, bg=t["surface"], highlightthickness=0, bd=0, cursor=cursor_shape)
            track.pack(fill="x", pady=(max(2, int(2 * scale)), 0))
            fill_rect = track.create_rectangle(0, 0, 0, bar_h, fill=accent_color, outline="")
            self.bars[key] = (val_lbl, track, fill_rect, bar_h, accent_color)

        if ov.get("show_cpu", True):
            add_bar_row("cpu", "CPU", t["mint"])
        if ov.get("show_ram", True):
            add_bar_row("ram", "RAM", t["lavender"])
        if ov.get("show_disk", True):
            drv = str(ov.get("disk_drive", "C:\\")).rstrip("\\")
            add_bar_row("disk", f"DSK {drv}", t["sky"])

        # Network + Uptime compact footer
        self.lbl_net = None
        if ov.get("show_net", True):
            self.lbl_net = tk.Label(
                self.card,
                text="↓ 0 KB/s   ↑ 0 KB/s",
                font=("Consolas", fs(8)),
                fg=t["sky"],
                bg=t["bg"],
                anchor="w",
                cursor=cursor_shape,
            )
            self.lbl_net.pack(fill="x", pady=(max(4, int(6 * scale)), 0))

        self.lbl_footer = None
        if ov.get("show_uptime", True):
            self.lbl_footer = tk.Label(
                self.card,
                text="UP --",
                font=("Consolas", fs(8)),
                fg=t["dim"],
                bg=t["bg"],
                anchor="w",
                cursor=cursor_shape,
            )
            self.lbl_footer.pack(fill="x", pady=(max(2, int(3 * scale)), 0))

        self.root.update_idletasks()
        req_h = max(90, self.card.winfo_reqheight() + bw * 2)
        self._win_size = (width, req_h)

    def _on_drag_start(self, _event):
        if self.ov_cfg.get("clickthrough", True):
            return
        cx, cy = get_cursor_pos()
        wx, wy, _ww, _wh = get_window_rect(self.root)
        self._drag_offset = (cx - wx, cy - wy)
        self._win_pos = (wx, wy)
        self._is_dragging = True

    def _on_drag_move(self, _event):
        if not self._is_dragging or not self._drag_offset or self.ov_cfg.get("clickthrough", True):
            return
        cx, cy = get_cursor_pos()
        nx = cx - self._drag_offset[0]
        ny = cy - self._drag_offset[1]
        self._win_pos = (nx, ny)
        move_window_fast(self.root, nx, ny, topmost=bool(self.ov_cfg.get("always_on_top", True)))

    def _on_drag_end(self, _event):
        if not self._is_dragging:
            return
        self._is_dragging = False
        self._drag_offset = None

        nx, ny, w, h = get_window_rect(self.root)
        self._win_pos = (nx, ny)
        cx, cy = nx + w // 2, ny + h // 2

        self.monitors = get_monitors()
        chosen_idx = 0
        for m in self.monitors:
            b = m["bounds"]
            if b["x"] <= cx < b["x"] + b["w"] and b["y"] <= cy < b["y"] + b["h"]:
                chosen_idx = m["index"]
                break

        mon = self.monitors[chosen_idx]
        rel_x = max(0, nx - mon["work"]["x"])
        rel_y = max(0, ny - mon["work"]["y"])

        self.full_cfg = load_full_config()
        ov = self.full_cfg.setdefault("overlay", dict(DEFAULT_OVERLAY_CFG))
        ov["monitor"] = chosen_idx
        ov["anchor"] = "custom"
        ov["custom_x"] = int(rel_x)
        ov["custom_y"] = int(rel_y)
        self.ov_cfg = get_overlay_cfg(self.full_cfg)
        save_full_config(self.full_cfg)
        self.config_mtime = self._get_config_mtime()

    def _on_right_click(self, event):
        if self.ov_cfg.get("clickthrough", True):
            return
        menu = tk.Menu(self.root, tearoff=0, bg=self.t["surface"], fg=self.t["fg"])
        menu.add_command(label="🔒 Lock Clickthrough", command=self._lock_clickthrough)
        menu.add_command(label="☾ Open Settings (Command Deck)", command=self._open_deck)
        menu.add_separator()
        menu.add_command(label="✕ Close Overlay", command=self.close)
        try:
            menu.tk_popup(event.x_root, event.y_root)
        finally:
            menu.grab_release()

    def _lock_clickthrough(self):
        self.full_cfg = load_full_config()
        self.full_cfg.setdefault("overlay", dict(DEFAULT_OVERLAY_CFG))["clickthrough"] = True
        save_full_config(self.full_cfg)
        self.reload_from_config()

    def _open_deck(self):
        if os.path.exists(DECK_PY):
            pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
            exe = pyw if os.path.exists(pyw) else sys.executable
            subprocess.Popen([exe, DECK_PY], cwd=BASE_DIR)

    def position_and_style(self):
        self.monitors = get_monitors()
        mon_idx = int(self.ov_cfg.get("monitor", 0))
        if mon_idx < 0 or mon_idx >= len(self.monitors):
            mon_idx = 0
        mon = self.monitors[mon_idx]

        w, h = self._win_size
        x, y = compute_overlay_position(
            mon,
            width=w,
            height=h,
            anchor=self.ov_cfg.get("anchor", "top-right"),
            margin_x=int(self.ov_cfg.get("margin_x", 24)),
            margin_y=int(self.ov_cfg.get("margin_y", 24)),
            custom_x=int(self.ov_cfg.get("custom_x", 40)),
            custom_y=int(self.ov_cfg.get("custom_y", 40)),
        )
        self._win_pos = (x, y)

        # Apply alpha BEFORE Win32 extended styles so Tk's internal -alpha call never strips WS_EX_TRANSPARENT!
        alpha = max(0.25, min(1.0, float(self.ov_cfg.get("opacity", 0.88))))
        try:
            self.root.attributes("-alpha", alpha)
        except Exception:
            pass

        # Flush Tk window creation/sizing FIRST, then place precisely via 64-bit Win32 SetWindowPos
        self.root.geometry(f"{w}x{h}")
        self.root.update()

        self._apply_win32_now()
        # Re-pin once after Tk finishes any deferred initial layout pass
        self.root.after(60, self._apply_win32_now)

    def _apply_win32_now(self):
        if self._is_dragging:
            return
        x, y = self._win_pos
        w, h = self._win_size
        apply_win32_overlay_style(
            self.root,
            clickthrough=bool(self.ov_cfg.get("clickthrough", True)),
            topmost=bool(self.ov_cfg.get("always_on_top", True)),
            x=x,
            y=y,
            w=w,
            h=h,
        )

    def _update_bar(self, key, pct, text):
        if key not in self.bars:
            return
        val_lbl, track, fill_rect, bar_h, default_col = self.bars[key]
        val_lbl.configure(text=text)
        t = self.t
        color = t["coral"] if pct >= 85 else (t["gold"] if pct >= 65 else default_col)
        tw = max(1, track.winfo_width())
        fw = int(round((max(0.0, min(100.0, pct)) / 100.0) * tw))
        track.coords(fill_rect, 0, 0, fw, bar_h)
        track.itemconfig(fill_rect, fill=color)

    def update_telemetry(self):
        ov = self.ov_cfg
        snap = self.telemetry.snapshot(
            time_24h=bool(ov.get("time_24h", False)),
            show_seconds=bool(ov.get("show_seconds", False)),
        )

        self.lbl_time.configure(text=snap["time_str"])
        if self.lbl_date:
            self.lbl_date.configure(text=snap["date_str"])

        self._update_bar("cpu", snap["cpu_pct"], f"{snap['cpu_pct']:4.0f}%")
        self._update_bar(
            "ram",
            snap["ram_pct"],
            f"{snap['ram_used_gb']:.1f}/{snap['ram_total_gb']:.0f} GB ({snap['ram_pct']:.0f}%)",
        )
        self._update_bar(
            "disk",
            snap["disk_pct"],
            f"{snap['disk_free_gb']:.0f} GB free ({snap['disk_pct']:.0f}%)",
        )

        if self.lbl_net:
            self.lbl_net.configure(text=f"↓ {format_rate(snap['net_down_kbs'])}   ↑ {format_rate(snap['net_up_kbs'])}")

        if self.lbl_footer:
            parts = []
            if snap["uptime_str"]:
                parts.append(f"UP {snap['uptime_str']}")
            if snap["battery_pct"] is not None:
                plug = "⚡" if snap["battery_plugged"] else ""
                parts.append(f"BAT {snap['battery_pct']:.0f}%{plug}")
            self.lbl_footer.configure(text="  •  ".join(parts) if parts else "")

        refresh = max(400, int(ov.get("refresh_ms", 1000)))
        self._telemetry_after_id = self.root.after(refresh, self.update_telemetry)

    def watch_config(self):
        if not self._is_dragging:
            mtime = self._get_config_mtime()
            if mtime != self.config_mtime:
                self.config_mtime = mtime
                self.reload_from_config()
        self.root.after(400, self.watch_config)

    def reload_from_config(self):
        self.full_cfg = load_full_config()
        self.ov_cfg = get_overlay_cfg(self.full_cfg)
        self.palette_key = self.full_cfg.get("theme", {}).get("palette", "warm_cosmic")
        self.t = THEMES.get(self.palette_key, THEMES["warm_cosmic"])
        self.telemetry.drive = self.ov_cfg.get("disk_drive", "C:\\")
        self.build_ui()
        self.position_and_style()

    def close(self):
        remove_pid_file()
        self.root.destroy()


def log_error(text):
    try:
        os.makedirs(PID_DIR, exist_ok=True)
        with open(os.path.join(PID_DIR, "overlay.log"), "a", encoding="utf-8") as f:
            f.write(text + "\n")
    except Exception:
        pass


def main():
    write_pid_file()
    root = tk.Tk()
    root.report_callback_exception = lambda exc, val, tb: log_error("".join(traceback.format_exception(exc, val, tb)))
    app = MothershipOverlay(root)
    root.protocol("WM_DELETE_WINDOW", app.close)
    try:
        root.mainloop()
    except Exception:
        log_error(traceback.format_exc())
    finally:
        remove_pid_file()


if __name__ == "__main__":
    main()
