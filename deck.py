# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python (Tkinter — Adapted from _DesktopToolTemplate)
# ☆ File Name: deck.py
# ☆ Description: Møthership Ω Command Deck — Friendly PowerShell-ISE-style
#                workbench, Universal Tool Launchpad, Module Explorer, and
#                Warm Cosmic Theme Studio.
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import json
import os
import queue
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import tkinter as tk
from datetime import datetime
from tkinter import filedialog, messagebox, ttk

from overlay_core import enable_dpi_awareness, get_monitors

enable_dpi_awareness()

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
CONFIG_PATH = os.path.join(BASE_DIR, "config.json")
TOOLS_PATH = os.path.join(BASE_DIR, "tools.json")
DOCK_PATH = os.path.join(BASE_DIR, "dock.json")
MODULES_DIR = os.path.join(BASE_DIR, "modules")
BOOTSTRAP_PS1 = os.path.join(BASE_DIR, "bootstrap.ps1")
SETUP_PY = os.path.join(BASE_DIR, "setup_integration.py")
OVERLAY_PY = os.path.join(BASE_DIR, "overlay.py")
OVERLAY_PID_PATH = os.path.join(
    os.environ.get("LOCALAPPDATA", os.path.expanduser("~")),
    "MothershipOmega",
    "overlay.pid",
)
ICON_PATH = os.path.join(BASE_DIR, "assets", "app_icon.ico")

ANSI_RE = re.compile(r"\x1b\[[0-9;?]*[ -/]*[@-~]")

THEMES = {
    "warm_cosmic": {
        "label": "Warm Cosmic",
        "desc": "Deep obsidian-plum with celestial gold, apricot peach, & pastel mint",
        "bg": "#14121B",
        "panel": "#1C1827",
        "surface": "#252035",
        "active": "#322B47",
        "border": "#362F4A",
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
        "label": "Nebula Peach",
        "desc": "Cozy dusk cocoa with sunset coral-peach, cream gold, & warm sage",
        "bg": "#191418",
        "panel": "#221B20",
        "surface": "#2E242B",
        "active": "#3F313B",
        "border": "#453640",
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
        "label": "Starlight Mint",
        "desc": "Deep twilight teal-slate with seafoam mint, moonlit gold, & soft sky",
        "bg": "#10181B",
        "panel": "#162227",
        "surface": "#1E2E35",
        "active": "#283E47",
        "border": "#2C434C",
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
        "label": "Midnight Lavender",
        "desc": "Velvet indigo night with soft violet-lavender, pale gold, & blush",
        "bg": "#13111E",
        "panel": "#1B182C",
        "surface": "#25213D",
        "active": "#332D52",
        "border": "#3A335C",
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

TYPE_META = {
    "powershell": ("PS", "lavender"),
    "python": ("PY", "sky"),
    "batch": ("BAT", "gold"),
    "exe": ("EXE", "peach"),
    "command": ("CMD", "mint"),
    "folder": ("DIR", "gold"),
    "url": ("WEB", "sky"),
}

STARTER_SCRIPTS = {
    "PowerShell (.ps1)": (
        "# ☆ Møthership Ω — PowerShell Scratchpad (Press F5 to run)\n"
        "# All Møthership utilities (ports, sizes, path-list, dock, etc.) are available!\n\n"
        "Write-MshipLine 'Hello from Møthership Command Deck!' -Level Ok\n"
        "Get-Date -Format 'yyyy-MM-dd HH:mm:ss'\n"
    ),
    "Python (.py)": (
        "# ☆ Møthership Ω — Python Scratchpad (Press F5 to run)\n"
        "import os, sys, platform\n\n"
        "print('☆ Hello from Python', platform.python_version())\n"
        "print('  CWD:', os.getcwd())\n"
    ),
    "Batch (.cmd)": (
        "@echo off\n"
        "echo ☆ Hello from Batch Command Pad!\n"
        "cd\n"
    ),
}


def find_pwsh():
    pwsh = shutil.which("pwsh")
    if pwsh:
        return pwsh
    for cand in (
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "pwsh.exe"),
        r"C:\Program Files\PowerShell\7\pwsh.exe",
    ):
        if cand and os.path.exists(cand):
            return cand
    return shutil.which("powershell") or "powershell.exe"


def find_wt():
    wt = shutil.which("wt")
    if wt:
        return wt
    cand = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "wt.exe")
    return cand if os.path.exists(cand) else None


def read_json(path, default):
    if os.path.exists(path):
        try:
            with open(path, "r", encoding="utf-8") as f:
                return json.load(f)
        except Exception:
            pass
    return default


def write_json(path, payload):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(payload, f, indent=2, ensure_ascii=False)
        f.write("\n")


def expand_tokens(val):
    if not val:
        return ""
    return val.replace("{ROOT}", BASE_DIR).replace("{HOME}", os.path.expanduser("~"))


class MothershipDeckApp:
    def __init__(self, root):
        self.root = root
        self.root.title("Ω >_ Møthership Ω — Command Deck")
        self.root.geometry("1180x760")
        self.root.minsize(880, 580)

        self.config = read_json(CONFIG_PATH, {})
        self.tools_data = read_json(TOOLS_PATH, {"tools": []})
        self.dock_data = read_json(DOCK_PATH, {"projects": []})
        self.palette_key = self.config.get("theme", {}).get("palette", "warm_cosmic")
        if self.palette_key not in THEMES:
            self.palette_key = "warm_cosmic"
        self.t = THEMES[self.palette_key]

        self.output_queue = queue.Queue()
        self.active_proc = None
        self.active_category = "All"
        self.search_var = tk.StringVar()
        self.search_var.trace_add("write", lambda *_: self.render_tool_cards())

        self.script_lang_var = tk.StringVar(value="PowerShell (.ps1)")
        self.current_script_file = None

        self.set_icon()
        self.build_all()
        self.root.bind("<F5>", lambda _e: self.run_script_pad())
        self.root.protocol("WM_DELETE_WINDOW", self.on_close)
        self.root.after(80, self.poll_output)

        self.log_console(f"☆ Møthership Ω Command Deck ready  •  Shell: {os.path.basename(find_pwsh())}", "gold")

    def set_icon(self):
        if os.path.exists(ICON_PATH):
            try:
                self.root.iconbitmap(ICON_PATH)
            except Exception:
                pass

    # ==========================================================================
    # ☆ UI CONSTRUCTION & THEME APPLICATION
    # ==========================================================================
    def build_all(self):
        # Clear any existing widgets (enables clean live theme switching)
        for child in self.root.winfo_children():
            child.destroy()

        t = self.t
        self.root.configure(bg=t["bg"])
        self.setup_ttk_styles()

        self.build_header()

        # Vertical split: Main Notebook (top) + Shared Output Console (bottom)
        self.paned = tk.PanedWindow(
            self.root,
            orient=tk.VERTICAL,
            bg=t["bg"],
            sashwidth=6,
            sashrelief="flat",
            bd=0,
        )
        self.paned.pack(fill="both", expand=True, padx=12, pady=(0, 6))

        top_frame = tk.Frame(self.paned, bg=t["bg"])
        self.notebook = ttk.Notebook(top_frame)
        self.notebook.pack(fill="both", expand=True)

        self.tab_launchpad = tk.Frame(self.notebook, bg=t["bg"])
        self.tab_scriptpad = tk.Frame(self.notebook, bg=t["bg"])
        self.tab_explorer = tk.Frame(self.notebook, bg=t["bg"])
        self.tab_studio = tk.Frame(self.notebook, bg=t["bg"])

        self.notebook.add(self.tab_launchpad, text="  ☆ Launchpad  ")
        self.notebook.add(self.tab_scriptpad, text="  Ω Script Pad (ISE)  ")
        self.notebook.add(self.tab_explorer, text="  ❖ Modules & Utilities  ")
        self.notebook.add(self.tab_studio, text="  ☾ Settings & Overlay  ")

        self.build_launchpad_tab()
        self.build_scriptpad_tab()
        self.build_explorer_tab()
        self.build_studio_tab()

        bottom_frame = tk.Frame(self.paned, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        self.build_console_pane(bottom_frame)

        self.paned.add(top_frame, minsize=340)
        self.paned.add(bottom_frame, minsize=150)

        self.build_statusbar()

    def setup_ttk_styles(self):
        t = self.t
        style = ttk.Style()
        style.theme_use("clam")

        style.configure("TNotebook", background=t["bg"], borderwidth=0)
        style.configure(
            "TNotebook.Tab",
            background=t["panel"],
            foreground=t["muted"],
            padding=[14, 7],
            font=("Segoe UI", 9, "bold"),
            borderwidth=0,
        )
        style.map(
            "TNotebook.Tab",
            background=[("selected", t["surface"])],
            foreground=[("selected", t["gold"])],
        )
        style.configure(
            "Vertical.TScrollbar",
            background=t["surface"],
            troughcolor=t["panel"],
            bordercolor=t["border"],
            arrowcolor=t["muted"],
        )

    def make_btn(self, parent, text, command, bg=None, fg=None, bold=False, padx=11, pady=5):
        t = self.t
        bg = bg or t["surface"]
        fg = fg or t["fg"]
        return tk.Button(
            parent,
            text=text,
            command=command,
            font=("Segoe UI", 9, "bold" if bold else "normal"),
            bg=bg,
            fg=fg,
            activebackground=t["active"],
            activeforeground=fg,
            relief="flat",
            bd=0,
            padx=padx,
            pady=pady,
            cursor="hand2",
        )

    def build_header(self):
        t = self.t
        hdr = tk.Frame(self.root, bg=t["panel"], height=58, highlightthickness=1, highlightbackground=t["border"])
        hdr.pack(fill="x", padx=12, pady=(10, 8))
        hdr.pack_propagate(False)

        left = tk.Frame(hdr, bg=t["panel"])
        left.pack(side="left", padx=14, pady=6)

        row = tk.Frame(left, bg=t["panel"])
        row.pack(anchor="w")
        tk.Label(row, text="Ω >_", font=("Cascadia Code", 13, "bold"), fg=t["gold"], bg=t["panel"]).pack(side="left")
        tk.Label(row, text="  Møthership Ω  ", font=("Segoe UI", 12, "bold"), fg=t["fg"], bg=t["panel"]).pack(side="left")
        tk.Label(row, text="☆ Command Deck", font=("Segoe UI", 10), fg=t["peach"], bg=t["panel"]).pack(side="left")

        tk.Label(
            left,
            text=f"Friendly ISE Workbench & Universal Tool Launcher  •  Theme: {t['label']}",
            font=("Segoe UI", 8),
            fg=t["muted"],
            bg=t["panel"],
        ).pack(anchor="w")

        right = tk.Frame(hdr, bg=t["panel"])
        right.pack(side="right", padx=12, pady=10)

        self.status_pill = tk.Label(
            right,
            text="● READY",
            font=("Segoe UI", 8, "bold"),
            fg=t["mint"],
            bg=t["surface"],
            padx=10,
            pady=5,
        )
        self.status_pill.pack(side="right", padx=(8, 0))

        self.make_btn(right, "↻ Reload", self.reload_all_data, bg=t["surface"], fg=t["fg"]).pack(side="right", padx=(6, 0))
        self.make_btn(
            right,
            "☆ Overlay",
            self.toggle_overlay_process,
            bg=t["surface"],
            fg=t["lavender"],
            bold=True,
        ).pack(side="right", padx=(6, 0))
        self.make_btn(
            right,
            "Ω Open Terminal",
            lambda: self.open_in_mship_terminal(BASE_DIR),
            bg=t["gold"],
            fg=t["bg"],
            bold=True,
        ).pack(side="right")

    # ==========================================================================
    # ☆ TAB 1: UNIVERSAL LAUNCHPAD & PROJECT DOCK
    # ==========================================================================
    def build_launchpad_tab(self):
        t = self.t
        container = tk.Frame(self.tab_launchpad, bg=t["bg"])
        container.pack(fill="both", expand=True, padx=4, pady=6)

        # Left rail: Docked Projects quick jump
        dock_rail = tk.Frame(container, bg=t["panel"], width=230, highlightthickness=1, highlightbackground=t["border"])
        dock_rail.pack(side="left", fill="y", padx=(0, 8))
        dock_rail.pack_propagate(False)

        dock_hdr = tk.Frame(dock_rail, bg=t["panel"])
        dock_hdr.pack(fill="x", padx=10, pady=(10, 6))
        tk.Label(dock_hdr, text="☆ Project Dock", font=("Segoe UI", 10, "bold"), fg=t["gold"], bg=t["panel"]).pack(side="left")
        self.make_btn(dock_hdr, "+ Add", self.add_dock_dialog, bg=t["surface"], fg=t["peach"], padx=7, pady=2).pack(side="right")

        self.dock_list_frame = tk.Frame(dock_rail, bg=t["panel"])
        self.dock_list_frame.pack(fill="both", expand=True, padx=8, pady=(0, 8))
        self.render_dock_list()

        # Right area: Universal Tool Launchpad
        right = tk.Frame(container, bg=t["bg"])
        right.pack(side="left", fill="both", expand=True)

        # Filter + Search toolbar
        bar = tk.Frame(right, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        bar.pack(fill="x", pady=(0, 8))

        tk.Label(bar, text="Filter:", font=("Segoe UI", 9), fg=t["muted"], bg=t["panel"]).pack(side="left", padx=(10, 4), pady=7)
        search_entry = tk.Entry(
            bar,
            textvariable=self.search_var,
            font=("Segoe UI", 9),
            bg=t["surface"],
            fg=t["fg"],
            insertbackground=t["gold"],
            relief="flat",
            width=22,
        )
        search_entry.pack(side="left", padx=(0, 10), pady=7, ipady=3)

        self.cat_buttons = {}
        for cat in ("All", "Utilities", "Scripts", "Apps", "Projects", "Snippets", "Links"):
            btn = self.make_btn(
                bar,
                cat,
                lambda c=cat: self.set_category(c),
                bg=t["gold"] if cat == self.active_category else t["surface"],
                fg=t["bg"] if cat == self.active_category else t["muted"],
                bold=(cat == self.active_category),
                padx=8,
                pady=3,
            )
            btn.pack(side="left", padx=2, pady=6)
            self.cat_buttons[cat] = btn

        self.make_btn(bar, "+ Register Tool", self.open_add_tool_dialog, bg=t["peach"], fg=t["bg"], bold=True, padx=10, pady=3).pack(
            side="right", padx=8, pady=6
        )

        # Scrollable tool cards canvas
        canvas_wrap = tk.Frame(right, bg=t["bg"])
        canvas_wrap.pack(fill="both", expand=True)

        self.cards_canvas = tk.Canvas(canvas_wrap, bg=t["bg"], highlightthickness=0, bd=0)
        vscroll = ttk.Scrollbar(canvas_wrap, orient="vertical", command=self.cards_canvas.yview)
        self.cards_inner = tk.Frame(self.cards_canvas, bg=t["bg"])

        self.cards_inner.bind("<Configure>", lambda _e: self.cards_canvas.configure(scrollregion=self.cards_canvas.bbox("all")))
        self.cards_win = self.cards_canvas.create_window((0, 0), window=self.cards_inner, anchor="nw")
        self.cards_canvas.bind("<Configure>", lambda e: self.cards_canvas.itemconfig(self.cards_win, width=e.width))
        self.cards_canvas.configure(yscrollcommand=vscroll.set)

        self.cards_canvas.pack(side="left", fill="both", expand=True)
        vscroll.pack(side="right", fill="y")

        self.render_tool_cards()

    def render_dock_list(self):
        t = self.t
        for w in self.dock_list_frame.winfo_children():
            w.destroy()

        projects = self.dock_data.get("projects", [])
        if not projects:
            tk.Label(self.dock_list_frame, text="No projects docked yet.", font=("Segoe UI", 9), fg=t["dim"], bg=t["panel"]).pack(
                anchor="w", pady=8
            )
            return

        for p in projects:
            card = tk.Frame(self.dock_list_frame, bg=t["surface"], highlightthickness=1, highlightbackground=t["border"])
            card.pack(fill="x", pady=4)
            tk.Label(card, text=p.get("name", ""), font=("Segoe UI", 9, "bold"), fg=t["peach"], bg=t["surface"], anchor="w").pack(
                fill="x", padx=8, pady=(6, 0)
            )
            path = p.get("path", "")
            short = path if len(path) <= 28 else "..." + path[-25:]
            tk.Label(card, text=short, font=("Consolas", 8), fg=t["muted"], bg=t["surface"], anchor="w").pack(
                fill="x", padx=8, pady=(1, 4)
            )
            act = tk.Frame(card, bg=t["surface"])
            act.pack(fill="x", padx=6, pady=(0, 6))
            self.make_btn(act, "Ω Term", lambda pt=path: self.open_in_mship_terminal(pt), bg=t["active"], fg=t["gold"], padx=6, pady=2).pack(
                side="left", padx=2
            )
            self.make_btn(act, "Folder", lambda pt=path: self.open_folder(pt), bg=t["active"], fg=t["fg"], padx=6, pady=2).pack(
                side="left", padx=2
            )
            self.make_btn(act, "Code", lambda pt=path: self.open_vscode(pt), bg=t["active"], fg=t["sky"], padx=6, pady=2).pack(
                side="left", padx=2
            )

    def set_category(self, cat):
        t = self.t
        self.active_category = cat
        for name, btn in self.cat_buttons.items():
            active = name == cat
            btn.configure(
                bg=t["gold"] if active else t["surface"],
                fg=t["bg"] if active else t["muted"],
                font=("Segoe UI", 9, "bold" if active else "normal"),
            )
        self.render_tool_cards()

    def render_tool_cards(self):
        t = self.t
        for w in self.cards_inner.winfo_children():
            w.destroy()

        q = self.search_var.get().strip().lower()
        tools = self.tools_data.get("tools", [])
        filtered = []
        for item in tools:
            if self.active_category != "All" and item.get("category", "") != self.active_category:
                continue
            if q:
                hay = f"{item.get('name','')} {item.get('slug','')} {item.get('description','')} {item.get('type','')}".lower()
                if q not in hay:
                    continue
            filtered.append(item)

        if not filtered:
            tk.Label(
                self.cards_inner,
                text="No matching tools. Click '+ Register Tool' to add any .ps1, .py, .bat, .exe, command, folder, or URL.",
                font=("Segoe UI", 9),
                fg=t["muted"],
                bg=t["bg"],
            ).pack(anchor="w", padx=8, pady=16)
            return

        # 2-column responsive card layout
        self.cards_inner.grid_columnconfigure(0, weight=1, uniform="col")
        self.cards_inner.grid_columnconfigure(1, weight=1, uniform="col")

        for idx, tool in enumerate(filtered):
            r, c = divmod(idx, 2)
            card = tk.Frame(self.cards_inner, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
            card.grid(row=r, column=c, sticky="nsew", padx=5, pady=5)

            top = tk.Frame(card, bg=t["panel"])
            top.pack(fill="x", padx=10, pady=(8, 2))

            ttype = tool.get("type", "command").lower()
            badge_txt, badge_col_key = TYPE_META.get(ttype, ("TOOL", "fg"))
            tk.Label(
                top,
                text=badge_txt,
                font=("Consolas", 8, "bold"),
                fg=t["bg"],
                bg=t[badge_col_key],
                padx=6,
                pady=1,
            ).pack(side="left", padx=(0, 8))

            tk.Label(top, text=tool.get("name", tool.get("slug", "")), font=("Segoe UI", 10, "bold"), fg=t["fg"], bg=t["panel"]).pack(
                side="left"
            )
            tk.Label(top, text=tool.get("category", ""), font=("Segoe UI", 8), fg=t["dim"], bg=t["panel"]).pack(side="right")

            tk.Label(
                card,
                text=tool.get("description", "") or tool.get("target", ""),
                font=("Segoe UI", 8),
                fg=t["muted"],
                bg=t["panel"],
                anchor="w",
                wraplength=360,
                justify="left",
            ).pack(fill="x", padx=10, pady=(2, 8))

            actions = tk.Frame(card, bg=t["panel"])
            actions.pack(fill="x", padx=10, pady=(0, 8))

            self.make_btn(actions, "▶ Run", lambda tl=tool: self.run_registered_tool(tl), bg=t["mint"], fg=t["bg"], bold=True, padx=10, pady=3).pack(
                side="left", padx=(0, 6)
            )
            if ttype in ("powershell", "python", "batch", "command"):
                self.make_btn(
                    actions,
                    "Ω Terminal",
                    lambda tl=tool: self.run_tool_in_terminal(tl),
                    bg=t["surface"],
                    fg=t["gold"],
                    padx=8,
                    pady=3,
                ).pack(side="left", padx=(0, 6))
            self.make_btn(
                actions,
                "✕",
                lambda sl=tool.get("slug", ""): self.delete_tool(sl),
                bg=t["panel"],
                fg=t["dim"],
                padx=6,
                pady=3,
            ).pack(side="right")

    # ==========================================================================
    # ☆ TAB 2: FRIENDLY SCRIPT PAD (MINI-ISE)
    # ==========================================================================
    def build_scriptpad_tab(self):
        t = self.t
        wrap = tk.Frame(self.tab_scriptpad, bg=t["bg"])
        wrap.pack(fill="both", expand=True, padx=4, pady=6)

        bar = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        bar.pack(fill="x", pady=(0, 6))

        tk.Label(bar, text="Runtime:", font=("Segoe UI", 9), fg=t["muted"], bg=t["panel"]).pack(side="left", padx=(10, 4), pady=6)
        lang_menu = ttk.Combobox(
            bar,
            textvariable=self.script_lang_var,
            values=list(STARTER_SCRIPTS.keys()),
            state="readonly",
            width=18,
        )
        lang_menu.pack(side="left", padx=(0, 8), pady=6)
        lang_menu.bind("<<ComboboxSelected>>", lambda _e: self.maybe_load_starter())

        self.make_btn(bar, "▶ Run (F5)", self.run_script_pad, bg=t["mint"], fg=t["bg"], bold=True, padx=12, pady=4).pack(side="left", padx=3)
        self.make_btn(bar, "■ Stop", self.stop_active_process, bg=t["coral"], fg=t["bg"], bold=True, padx=10, pady=4).pack(side="left", padx=3)
        self.make_btn(bar, "Open...", self.open_script_file, bg=t["surface"], fg=t["fg"], padx=9, pady=4).pack(side="left", padx=3)
        self.make_btn(bar, "Save As...", self.save_script_file, bg=t["surface"], fg=t["fg"], padx=9, pady=4).pack(side="left", padx=3)
        self.make_btn(bar, "☆ Save to Launchpad", self.promote_script_to_tool, bg=t["surface"], fg=t["gold"], padx=9, pady=4).pack(
            side="right", padx=8
        )

        ed_frame = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        ed_frame.pack(fill="both", expand=True)

        self.script_editor = tk.Text(
            ed_frame,
            font=("Cascadia Code", 10),
            bg=t["panel"],
            fg=t["fg"],
            insertbackground=t["gold"],
            selectbackground=t["active"],
            relief="flat",
            bd=0,
            padx=12,
            pady=10,
            undo=True,
            wrap="none",
        )
        ed_scroll = ttk.Scrollbar(ed_frame, orient="vertical", command=self.script_editor.yview)
        self.script_editor.configure(yscrollcommand=ed_scroll.set)
        self.script_editor.pack(side="left", fill="both", expand=True)
        ed_scroll.pack(side="right", fill="y")

        # Insert 4 spaces on Tab
        self.script_editor.bind("<Tab>", self._insert_spaces)
        self.script_editor.insert("1.0", STARTER_SCRIPTS[self.script_lang_var.get()])

    def _insert_spaces(self, _event):
        self.script_editor.insert("insert", "    ")
        return "break"

    def maybe_load_starter(self):
        cur = self.script_editor.get("1.0", "end-1c").strip()
        if not cur or cur in {v.strip() for v in STARTER_SCRIPTS.values()}:
            self.script_editor.delete("1.0", "end")
            self.script_editor.insert("1.0", STARTER_SCRIPTS[self.script_lang_var.get()])

    # ==========================================================================
    # ☆ TAB 3: MODULES & UTILITIES EXPLORER (FRIENDLY ISE COMMAND PANE)
    # ==========================================================================
    def build_explorer_tab(self):
        t = self.t
        wrap = tk.Frame(self.tab_explorer, bg=t["bg"])
        wrap.pack(fill="both", expand=True, padx=4, pady=6)

        hdr = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        hdr.pack(fill="x", pady=(0, 8))
        tk.Label(
            hdr,
            text="❖ Installed Modules & Commands — Click any command chip to run or send to Script Pad",
            font=("Segoe UI", 9, "bold"),
            fg=t["gold"],
            bg=t["panel"],
        ).pack(side="left", padx=12, pady=8)
        self.make_btn(hdr, "Open modules/", lambda: self.open_folder(MODULES_DIR), bg=t["surface"], fg=t["peach"], padx=9, pady=3).pack(
            side="right", padx=8, pady=5
        )

        canvas = tk.Canvas(wrap, bg=t["bg"], highlightthickness=0, bd=0)
        sb = ttk.Scrollbar(wrap, orient="vertical", command=canvas.yview)
        inner = tk.Frame(canvas, bg=t["bg"])
        inner.bind("<Configure>", lambda _e: canvas.configure(scrollregion=canvas.bbox("all")))
        win = canvas.create_window((0, 0), window=inner, anchor="nw")
        canvas.bind("<Configure>", lambda e: canvas.itemconfig(win, width=e.width))
        canvas.configure(yscrollcommand=sb.set)
        canvas.pack(side="left", fill="both", expand=True)
        sb.pack(side="right", fill="y")

        disabled_set = set(self.config.get("modules", {}).get("disabled", []))
        if os.path.isdir(MODULES_DIR):
            for slug in sorted(os.listdir(MODULES_DIR)):
                mod_path = os.path.join(MODULES_DIR, slug)
                if not os.path.isdir(mod_path) or slug.startswith(("_", ".")):
                    continue
                manifest = read_json(os.path.join(mod_path, "module.json"), {})
                name = manifest.get("name", slug)
                runtime = manifest.get("runtime", "powershell").lower()
                desc = manifest.get("description", "")
                cmds = manifest.get("commands") or ([manifest["command"]] if manifest.get("command") else [])
                is_disabled = slug in disabled_set or manifest.get("enabled") is False

                card = tk.Frame(inner, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
                card.pack(fill="x", pady=4, padx=2)

                top = tk.Frame(card, bg=t["panel"])
                top.pack(fill="x", padx=10, pady=(8, 2))

                rt_lbl = "PY" if runtime == "python" else "PS"
                rt_col = t["sky"] if runtime == "python" else t["lavender"]
                tk.Label(top, text=rt_lbl, font=("Consolas", 8, "bold"), fg=t["bg"], bg=rt_col, padx=6, pady=1).pack(
                    side="left", padx=(0, 8)
                )
                tk.Label(top, text=f"{name}  ({slug})", font=("Segoe UI", 10, "bold"), fg=t["fg"], bg=t["panel"]).pack(side="left")

                toggle_txt = "Disabled" if is_disabled else "Enabled"
                toggle_fg = t["coral"] if is_disabled else t["mint"]
                self.make_btn(
                    top,
                    toggle_txt,
                    lambda s=slug: self.toggle_module_enabled(s),
                    bg=t["surface"],
                    fg=toggle_fg,
                    bold=True,
                    padx=8,
                    pady=2,
                ).pack(side="right")

                if desc:
                    tk.Label(card, text=desc, font=("Segoe UI", 8), fg=t["muted"], bg=t["panel"], anchor="w").pack(
                        fill="x", padx=10, pady=(0, 6)
                    )

                if cmds:
                    chips = tk.Frame(card, bg=t["panel"])
                    chips.pack(fill="x", padx=10, pady=(0, 8))
                    for c in cmds:
                        self.make_btn(
                            chips,
                            f"▶ {c}",
                            lambda cmd=c: self.run_ps_snippet(cmd),
                            bg=t["surface"],
                            fg=t["peach"],
                            padx=8,
                            pady=2,
                        ).pack(side="left", padx=(0, 5), pady=2)

    # ==========================================================================
    # ☆ TAB 4: SETTINGS, OVERLAY STUDIO, STARTUP, & THEMES
    # ==========================================================================
    def build_studio_tab(self):
        t = self.t

        # Scrollable container so all Settings cards breathe cleanly
        canvas = tk.Canvas(self.tab_studio, bg=t["bg"], highlightthickness=0, bd=0)
        sb = ttk.Scrollbar(self.tab_studio, orient="vertical", command=canvas.yview)
        wrap = tk.Frame(canvas, bg=t["bg"])
        wrap.bind("<Configure>", lambda _e: canvas.configure(scrollregion=canvas.bbox("all")))
        win = canvas.create_window((0, 0), window=wrap, anchor="nw")
        canvas.bind("<Configure>", lambda e: canvas.itemconfig(win, width=e.width))
        canvas.configure(yscrollcommand=sb.set)
        canvas.pack(side="left", fill="both", expand=True, padx=4, pady=4)
        sb.pack(side="right", fill="y", pady=4)

        # ------------------------------------------------------------------
        # 1. FLOATING TELEMETRY OVERLAY SETTINGS
        # ------------------------------------------------------------------
        ov_card = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        ov_card.pack(fill="x", padx=4, pady=(4, 10))

        ov_hdr = tk.Frame(ov_card, bg=t["panel"])
        ov_hdr.pack(fill="x", padx=12, pady=(10, 6))
        tk.Label(
            ov_hdr,
            text="☆ Floating Telemetry Overlay (Clickthrough Desktop HUD)",
            font=("Segoe UI", 10, "bold"),
            fg=t["gold"],
            bg=t["panel"],
        ).pack(side="left")

        self.make_btn(ov_hdr, "■ Stop", self.stop_overlay_process, bg=t["surface"], fg=t["coral"], padx=9, pady=3).pack(side="right", padx=(4, 0))
        self.make_btn(ov_hdr, "▶ Launch Overlay", self.launch_overlay_process, bg=t["mint"], fg=t["bg"], bold=True, padx=10, pady=3).pack(
            side="right", padx=(4, 0)
        )

        ov = self.config.get("overlay", {})
        self.monitors_list = get_monitors()
        mon_labels = [m["label"] for m in self.monitors_list] or ["Monitor 1 (Primary)"]
        cur_mon = int(ov.get("monitor", 0))
        if cur_mon < 0 or cur_mon >= len(mon_labels):
            cur_mon = 0

        self.ov_monitor_var = tk.StringVar(value=mon_labels[cur_mon])
        self.ov_anchor_var = tk.StringVar(value=ov.get("anchor", "top-right"))
        self.ov_size_var = tk.StringVar(value=ov.get("size", "medium"))
        self.ov_scale_var = tk.DoubleVar(value=float(ov.get("scale", 1.0)))
        self.ov_opacity_var = tk.DoubleVar(value=float(ov.get("opacity", 0.88)))
        self.ov_margin_x_var = tk.IntVar(value=int(ov.get("margin_x", 24)))
        self.ov_margin_y_var = tk.IntVar(value=int(ov.get("margin_y", 24)))
        self.ov_custom_x_var = tk.IntVar(value=int(ov.get("custom_x", 40)))
        self.ov_custom_y_var = tk.IntVar(value=int(ov.get("custom_y", 40)))
        self.ov_clickthrough_var = tk.BooleanVar(value=bool(ov.get("clickthrough", True)))
        self.ov_topmost_var = tk.BooleanVar(value=bool(ov.get("always_on_top", True)))
        self.ov_24h_var = tk.BooleanVar(value=bool(ov.get("time_24h", False)))
        self.ov_seconds_var = tk.BooleanVar(value=bool(ov.get("show_seconds", False)))
        self.ov_date_var = tk.BooleanVar(value=bool(ov.get("show_date", True)))
        self.ov_cpu_var = tk.BooleanVar(value=bool(ov.get("show_cpu", True)))
        self.ov_ram_var = tk.BooleanVar(value=bool(ov.get("show_ram", True)))
        self.ov_disk_var = tk.BooleanVar(value=bool(ov.get("show_disk", True)))
        self.ov_net_var = tk.BooleanVar(value=bool(ov.get("show_net", True)))
        self.ov_uptime_var = tk.BooleanVar(value=bool(ov.get("show_uptime", True)))
        self.ov_drive_var = tk.StringVar(value=str(ov.get("disk_drive", "C:\\")))

        # Row A: Monitor + Anchor + Size (auto-applies live on change!)
        row_a = tk.Frame(ov_card, bg=t["panel"])
        row_a.pack(fill="x", padx=12, pady=4)
        tk.Label(row_a, text="Screen:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        mon_cb = ttk.Combobox(row_a, textvariable=self.ov_monitor_var, values=mon_labels, state="readonly", width=32)
        mon_cb.pack(side="left", padx=(4, 12))
        mon_cb.bind("<<ComboboxSelected>>", lambda _e: self.save_overlay_settings())

        tk.Label(row_a, text="Position:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        anchors = ["top-left", "top-center", "top-right", "center", "bottom-left", "bottom-center", "bottom-right", "custom"]
        anc_cb = ttk.Combobox(row_a, textvariable=self.ov_anchor_var, values=anchors, state="readonly", width=14)
        anc_cb.pack(side="left", padx=(4, 12))
        anc_cb.bind("<<ComboboxSelected>>", lambda _e: self.save_overlay_settings())

        tk.Label(row_a, text="Size:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        sz_cb = ttk.Combobox(row_a, textvariable=self.ov_size_var, values=["compact", "medium", "large", "xl"], state="readonly", width=10)
        sz_cb.pack(side="left", padx=(4, 0))
        sz_cb.bind("<<ComboboxSelected>>", lambda _e: self.save_overlay_settings())

        # Row B: Scale, Opacity, Offsets
        row_b = tk.Frame(ov_card, bg=t["panel"])
        row_b.pack(fill="x", padx=12, pady=4)
        tk.Label(row_b, text="Scale:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        tk.Scale(
            row_b,
            from_=0.7,
            to=1.8,
            resolution=0.05,
            orient="horizontal",
            variable=self.ov_scale_var,
            bg=t["panel"],
            fg=t["fg"],
            troughcolor=t["surface"],
            highlightthickness=0,
            length=120,
        ).pack(side="left", padx=(4, 14))

        tk.Label(row_b, text="Opacity:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        tk.Scale(
            row_b,
            from_=0.35,
            to=1.0,
            resolution=0.02,
            orient="horizontal",
            variable=self.ov_opacity_var,
            bg=t["panel"],
            fg=t["fg"],
            troughcolor=t["surface"],
            highlightthickness=0,
            length=120,
        ).pack(side="left", padx=(4, 14))

        tk.Label(row_b, text="Margin X/Y:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        tk.Spinbox(row_b, from_=0, to=400, textvariable=self.ov_margin_x_var, width=4, bg=t["surface"], fg=t["fg"], relief="flat").pack(
            side="left", padx=(4, 3)
        )
        tk.Spinbox(row_b, from_=0, to=400, textvariable=self.ov_margin_y_var, width=4, bg=t["surface"], fg=t["fg"], relief="flat").pack(
            side="left", padx=(0, 12)
        )

        tk.Label(row_b, text="Custom X/Y:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        tk.Spinbox(row_b, from_=0, to=3840, textvariable=self.ov_custom_x_var, width=5, bg=t["surface"], fg=t["fg"], relief="flat").pack(
            side="left", padx=(4, 3)
        )
        tk.Spinbox(row_b, from_=0, to=2160, textvariable=self.ov_custom_y_var, width=5, bg=t["surface"], fg=t["fg"], relief="flat").pack(
            side="left"
        )

        # Row C: Behavior toggles
        row_c = tk.Frame(ov_card, bg=t["panel"])
        row_c.pack(fill="x", padx=12, pady=4)
        for lbl, var in (
            ("Clickthrough (uncheck to drag)", self.ov_clickthrough_var),
            ("Always on Top", self.ov_topmost_var),
            ("24-Hour Clock", self.ov_24h_var),
            ("Show Seconds", self.ov_seconds_var),
        ):
            tk.Checkbutton(
                row_c,
                text=lbl,
                variable=var,
                command=self.save_overlay_settings,
                bg=t["panel"],
                fg=t["fg"],
                selectcolor=t["surface"],
                activebackground=t["panel"],
            ).pack(side="left", padx=(0, 14))

        # Row D: Visible telemetry fields
        row_d = tk.Frame(ov_card, bg=t["panel"])
        row_d.pack(fill="x", padx=12, pady=4)
        tk.Label(row_d, text="Telemetry:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left", padx=(0, 8))
        for lbl, var in (
            ("Date", self.ov_date_var),
            ("CPU", self.ov_cpu_var),
            ("RAM", self.ov_ram_var),
            ("Disk", self.ov_disk_var),
            ("Network", self.ov_net_var),
            ("Uptime/Bat", self.ov_uptime_var),
        ):
            tk.Checkbutton(
                row_d, text=lbl, variable=var, bg=t["panel"], fg=t["fg"], selectcolor=t["surface"], activebackground=t["panel"]
            ).pack(side="left", padx=(0, 10))
        tk.Label(row_d, text="Drive:", fg=t["muted"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left", padx=(6, 4))
        tk.Entry(row_d, textvariable=self.ov_drive_var, width=5, bg=t["surface"], fg=t["fg"], relief="flat").pack(side="left")

        row_e = tk.Frame(ov_card, bg=t["panel"])
        row_e.pack(fill="x", padx=12, pady=(8, 12))
        self.make_btn(row_e, "✓ Apply Overlay Settings (Live)", self.save_overlay_settings, bg=t["gold"], fg=t["bg"], bold=True).pack(
            side="left", padx=(0, 8)
        )
        self.make_btn(row_e, "🔓 Toggle Drag / Lock", self.toggle_overlay_clickthrough, bg=t["surface"], fg=t["peach"], bold=True).pack(
            side="left"
        )

        # ------------------------------------------------------------------
        # 2. WINDOWS STARTUP SETTINGS (HKCU Run)
        # ------------------------------------------------------------------
        st_card = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        st_card.pack(fill="x", padx=4, pady=(0, 10))

        tk.Label(
            st_card,
            text="⚡ Windows Startup (Run Automatically at Login)",
            font=("Segoe UI", 10, "bold"),
            fg=t["mint"],
            bg=t["panel"],
        ).pack(anchor="w", padx=12, pady=(10, 6))

        st_cfg = self.config.get("startup", {})
        self.st_enabled_var = tk.BooleanVar(value=bool(st_cfg.get("enabled", False)))
        self.st_overlay_var = tk.BooleanVar(value=bool(st_cfg.get("launch_overlay", True)))
        self.st_deck_var = tk.BooleanVar(value=bool(st_cfg.get("launch_deck", False)))
        self.st_term_var = tk.BooleanVar(value=bool(st_cfg.get("launch_terminal", False)))

        st_row1 = tk.Frame(st_card, bg=t["panel"])
        st_row1.pack(fill="x", padx=12, pady=2)
        tk.Checkbutton(
            st_row1,
            text="Enable Møthership Ω at Windows Startup",
            variable=self.st_enabled_var,
            font=("Segoe UI", 9, "bold"),
            bg=t["panel"],
            fg=t["fg"],
            selectcolor=t["surface"],
            activebackground=t["panel"],
        ).pack(side="left")

        st_row2 = tk.Frame(st_card, bg=t["panel"])
        st_row2.pack(fill="x", padx=28, pady=4)
        for lbl, var in (
            ("Launch Telemetry Overlay", self.st_overlay_var),
            ("Launch Command Deck GUI", self.st_deck_var),
            ("Launch Møthership Terminal", self.st_term_var),
        ):
            tk.Checkbutton(
                st_row2, text=lbl, variable=var, bg=t["panel"], fg=t["muted"], selectcolor=t["surface"], activebackground=t["panel"]
            ).pack(side="left", padx=(0, 16))

        st_row3 = tk.Frame(st_card, bg=t["panel"])
        st_row3.pack(fill="x", padx=12, pady=(6, 12))
        self.make_btn(st_row3, "✓ Save & Sync Windows Startup", self.save_startup_settings, bg=t["mint"], fg=t["bg"], bold=True).pack(
            side="left"
        )

        # ------------------------------------------------------------------
        # 3. WARM COSMIC THEME PRESETS
        # ------------------------------------------------------------------
        tk.Label(wrap, text="☾ Warm Cosmic Theme Presets", font=("Segoe UI", 10, "bold"), fg=t["gold"], bg=t["bg"]).pack(
            anchor="w", padx=6, pady=(2, 6)
        )

        grid = tk.Frame(wrap, bg=t["bg"])
        grid.pack(fill="x", padx=2, pady=(0, 10))
        grid.grid_columnconfigure(0, weight=1, uniform="th")
        grid.grid_columnconfigure(1, weight=1, uniform="th")

        for idx, (key, pal) in enumerate(THEMES.items()):
            r, c = divmod(idx, 2)
            active = key == self.palette_key
            card = tk.Frame(
                grid,
                bg=pal["panel"],
                highlightthickness=2 if active else 1,
                highlightbackground=pal["gold"] if active else pal["border"],
            )
            card.grid(row=r, column=c, sticky="nsew", padx=5, pady=5)

            top = tk.Frame(card, bg=pal["panel"])
            top.pack(fill="x", padx=10, pady=(8, 4))
            title_txt = f"☆ {pal['label']}" + ("  (Active)" if active else "")
            tk.Label(top, text=title_txt, font=("Segoe UI", 10, "bold"), fg=pal["gold"], bg=pal["panel"]).pack(side="left")
            tk.Button(
                top,
                text="Apply",
                command=lambda k=key: self.apply_theme_preset(k),
                font=("Segoe UI", 8, "bold"),
                bg=pal["gold"],
                fg=pal["bg"],
                relief="flat",
                padx=10,
                pady=2,
                cursor="hand2",
            ).pack(side="right")

            tk.Label(card, text=pal["desc"], font=("Segoe UI", 8), fg=pal["muted"], bg=pal["panel"], anchor="w").pack(
                fill="x", padx=10, pady=(0, 6)
            )

            swatches = tk.Frame(card, bg=pal["panel"])
            swatches.pack(fill="x", padx=10, pady=(0, 10))
            for sw_key in ("bg", "gold", "peach", "mint", "lavender", "sky", "coral"):
                tk.Label(swatches, text="   ", bg=pal[sw_key], relief="flat").pack(side="left", padx=2)

        # ------------------------------------------------------------------
        # 4. SHELL PROMPT & STARTUP GREETING PREFERENCES
        # ------------------------------------------------------------------
        prefs = tk.Frame(wrap, bg=t["panel"], highlightthickness=1, highlightbackground=t["border"])
        prefs.pack(fill="x", padx=4, pady=(0, 10))
        tk.Label(prefs, text="☆ Shell Prompt & Terminal Greeting", font=("Segoe UI", 10, "bold"), fg=t["peach"], bg=t["panel"]).pack(
            anchor="w", padx=12, pady=(10, 6)
        )

        p_cfg = self.config.get("prompt", {})
        s_cfg = self.config.get("shell", {})
        self.pref_layout = tk.StringVar(value=p_cfg.get("layout", "single"))
        self.pref_greeting = tk.StringVar(value=s_cfg.get("greeting_style", "minimal"))
        self.pref_git = tk.BooleanVar(value=p_cfg.get("show_git", True))
        self.pref_venv = tk.BooleanVar(value=p_cfg.get("show_venv", True))
        self.pref_dur = tk.BooleanVar(value=p_cfg.get("show_duration", True))

        row1 = tk.Frame(prefs, bg=t["panel"])
        row1.pack(fill="x", padx=12, pady=4)
        tk.Label(row1, text="Prompt Layout:", fg=t["fg"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        for opt in ("single", "two-line"):
            tk.Radiobutton(
                row1, text=opt, variable=self.pref_layout, value=opt, bg=t["panel"], fg=t["fg"], selectcolor=t["surface"], activebackground=t["panel"]
            ).pack(side="left", padx=8)

        tk.Label(row1, text="   Startup Greeting:", fg=t["fg"], bg=t["panel"], font=("Segoe UI", 9)).pack(side="left")
        for opt in ("minimal", "hud"):
            tk.Radiobutton(
                row1, text=opt, variable=self.pref_greeting, value=opt, bg=t["panel"], fg=t["fg"], selectcolor=t["surface"], activebackground=t["panel"]
            ).pack(side="left", padx=8)

        row2 = tk.Frame(prefs, bg=t["panel"])
        row2.pack(fill="x", padx=12, pady=4)
        for lbl, var in (("Show Git Branch", self.pref_git), ("Show Python Venv", self.pref_venv), ("Show Slow Cmd Duration", self.pref_dur)):
            tk.Checkbutton(
                row2, text=lbl, variable=var, bg=t["panel"], fg=t["fg"], selectcolor=t["surface"], activebackground=t["panel"]
            ).pack(side="left", padx=(0, 14))

        row3 = tk.Frame(prefs, bg=t["panel"])
        row3.pack(fill="x", padx=12, pady=(8, 12))
        self.make_btn(row3, "✓ Save Shell Preferences", self.save_studio_prefs, bg=t["mint"], fg=t["bg"], bold=True).pack(side="left", padx=(0, 8))
        self.make_btn(
            row3,
            "↻ Sync Theme to Windows Terminal",
            lambda: self.sync_wt_theme(self.palette_key),
            bg=t["surface"],
            fg=t["gold"],
            bold=True,
        ).pack(side="left")

    # ==========================================================================
    # ☆ SHARED LIVE OUTPUT CONSOLE & STATUS BAR
    # ==========================================================================
    def build_console_pane(self, parent):
        t = self.t
        bar = tk.Frame(parent, bg=t["surface"])
        bar.pack(fill="x")
        tk.Label(bar, text="  Ω >_ Live Output Console", font=("Cascadia Code", 9, "bold"), fg=t["gold"], bg=t["surface"]).pack(
            side="left", pady=4
        )
        self.make_btn(bar, "Clear", self.clear_console, bg=t["surface"], fg=t["muted"], padx=8, pady=2).pack(side="right", padx=4)
        self.make_btn(bar, "Copy", self.copy_console, bg=t["surface"], fg=t["fg"], padx=8, pady=2).pack(side="right")

        body = tk.Frame(parent, bg=t["bg"])
        body.pack(fill="both", expand=True)

        self.console_text = tk.Text(
            body,
            font=("Cascadia Code", 9),
            bg=t["bg"],
            fg=t["fg"],
            relief="flat",
            bd=0,
            padx=10,
            pady=6,
            state="disabled",
            wrap="word",
        )
        sb = ttk.Scrollbar(body, orient="vertical", command=self.console_text.yview)
        self.console_text.configure(yscrollcommand=sb.set)
        self.console_text.pack(side="left", fill="both", expand=True)
        sb.pack(side="right", fill="y")

        for tag_name in ("fg", "gold", "peach", "mint", "lavender", "coral", "sky", "muted"):
            self.console_text.tag_configure(tag_name, foreground=t[tag_name])

    def build_statusbar(self):
        t = self.t
        sb = tk.Frame(self.root, bg=t["panel"], height=26, highlightthickness=1, highlightbackground=t["border"])
        sb.pack(fill="x", padx=12, pady=(0, 8))
        sb.pack_propagate(False)

        self.status_lbl = tk.Label(
            sb,
            text=f"☆ Home: {BASE_DIR}  •  Press F5 in Script Pad to run",
            font=("Segoe UI", 8),
            fg=t["muted"],
            bg=t["panel"],
        )
        self.status_lbl.pack(side="left", padx=10)

    # ==========================================================================
    # ☆ EXECUTION ENGINE (THREAD-SAFE STREAMING)
    # ==========================================================================
    def log_console(self, message, tag="fg"):
        clean = ANSI_RE.sub("", str(message))
        self.output_queue.put(("log", clean, tag))

    def set_running(self, running, label="READY"):
        self.output_queue.put(("state", running, label))

    def poll_output(self):
        try:
            while True:
                kind, a, b = self.output_queue.get_nowait()
                if kind == "log":
                    self.console_text.configure(state="normal")
                    self.console_text.insert("end", a + "\n", b)
                    self.console_text.see("end")
                    self.console_text.configure(state="disabled")
                elif kind == "state":
                    t = self.t
                    if a:
                        self.status_pill.configure(text=f"● {b}", fg=t["gold"])
                    else:
                        self.status_pill.configure(text=f"● {b}", fg=t["mint"])
        except queue.Empty:
            pass
        self.root.after(70, self.poll_output)

    def clear_console(self):
        self.console_text.configure(state="normal")
        self.console_text.delete("1.0", "end")
        self.console_text.configure(state="disabled")

    def copy_console(self):
        text = self.console_text.get("1.0", "end-1c")
        self.root.clipboard_clear()
        self.root.clipboard_append(text)
        self.log_console("☆ Console output copied to clipboard.", "mint")

    def run_process_async(self, cmd, cwd=None, label="RUNNING"):
        if self.active_proc and self.active_proc.poll() is None:
            self.log_console("[!] Another task is currently running. Click Stop first.", "coral")
            return

        def worker():
            self.set_running(True, label)
            ts = datetime.now().strftime("%H:%M:%S")
            self.log_console(f"[{ts}] ▶ {label}", "peach")
            env = os.environ.copy()
            env["PYTHONUTF8"] = "1"
            env["PYTHONIOENCODING"] = "utf-8"
            env["NO_COLOR"] = "1"
            try:
                creationflags = subprocess.CREATE_NO_WINDOW if sys.platform == "win32" else 0
                proc = subprocess.Popen(
                    cmd,
                    cwd=cwd or BASE_DIR,
                    stdout=subprocess.PIPE,
                    stderr=subprocess.STDOUT,
                    text=True,
                    encoding="utf-8",
                    errors="replace",
                    env=env,
                    creationflags=creationflags,
                )
                self.active_proc = proc
                for line in proc.stdout:
                    self.log_console(line.rstrip("\r\n"), "fg")
                code = proc.wait()
                tag = "mint" if code == 0 else "coral"
                self.log_console(f"☆ Finished (exit {code}).", tag)
            except Exception as e:
                self.log_console(f"[!] Execution error: {e}", "coral")
            finally:
                self.active_proc = None
                self.set_running(False, "READY")

        threading.Thread(target=worker, daemon=True).start()

    def stop_active_process(self):
        if self.active_proc and self.active_proc.poll() is None:
            try:
                self.active_proc.terminate()
                self.log_console("■ Process stopped.", "coral")
            except Exception as e:
                self.log_console(f"[!] Could not stop process: {e}", "coral")

    def run_ps_snippet(self, ps_code, cwd=None):
        shell = find_pwsh()
        wrapped = f"& '{BOOTSTRAP_PS1}' -Quiet; {ps_code}"
        self.run_process_async(
            [shell, "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", wrapped],
            cwd=cwd or BASE_DIR,
            label=f"PS: {ps_code[:40]}",
        )

    def run_registered_tool(self, tool):
        ttype = tool.get("type", "command").lower()
        target = expand_tokens(tool.get("target", ""))
        args = expand_tokens(tool.get("args", ""))
        cwd = expand_tokens(tool.get("cwd", "")) or BASE_DIR
        name = tool.get("name", tool.get("slug", "tool"))

        if ttype == "folder":
            self.open_folder(target)
        elif ttype == "url":
            os.startfile(target)
            self.log_console(f"☆ Opened URL: {target}", "sky")
        elif ttype == "exe":
            try:
                arg_list = args.split() if args else []
                subprocess.Popen([target] + arg_list, cwd=cwd if os.path.isdir(cwd) else BASE_DIR)
                self.log_console(f"☆ Launched app: {name}", "mint")
            except Exception as e:
                self.log_console(f"[!] Failed to launch {target}: {e}", "coral")
        elif ttype == "python":
            arg_list = args.split() if args else []
            self.run_process_async([sys.executable, target] + arg_list, cwd=cwd, label=name)
        elif ttype == "powershell":
            shell = find_pwsh()
            arg_list = args.split() if args else []
            self.run_process_async(
                [shell, "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", target] + arg_list,
                cwd=cwd,
                label=name,
            )
        elif ttype == "batch":
            cmd_line = f'"{target}" {args}'.strip()
            self.run_process_async(["cmd.exe", "/c", cmd_line], cwd=cwd, label=name)
        else:
            full_cmd = f"{target} {args}".strip()
            self.run_ps_snippet(full_cmd, cwd=cwd)

    def run_tool_in_terminal(self, tool):
        slug = tool.get("slug", "")
        wt = find_wt()
        shell = find_pwsh()
        cmd = f"& '{BOOTSTRAP_PS1}'; run-tool '{slug}'"
        if wt:
            subprocess.Popen([wt, "-p", "{e94f4d8e-7b21-4c9a-9f12-03a900f80001}", "-d", BASE_DIR, shell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", cmd])
        else:
            subprocess.Popen([shell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", cmd], cwd=BASE_DIR)
        self.log_console(f"☆ Opened '{slug}' in Møthership Ω Terminal.", "gold")

    def run_script_pad(self):
        code = self.script_editor.get("1.0", "end-1c")
        if not code.strip():
            return
        lang = self.script_lang_var.get()
        if "PowerShell" in lang:
            tmp = tempfile.NamedTemporaryFile(delete=False, suffix=".ps1", mode="w", encoding="utf-8-sig")
            tmp.write(f"& '{BOOTSTRAP_PS1}' -Quiet\n" + code)
            tmp.close()
            shell = find_pwsh()
            self.run_process_async(
                [shell, "-NoLogo", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", tmp.name],
                cwd=BASE_DIR,
                label="Script Pad (PowerShell)",
            )
        elif "Python" in lang:
            tmp = tempfile.NamedTemporaryFile(delete=False, suffix=".py", mode="w", encoding="utf-8")
            tmp.write(code)
            tmp.close()
            self.run_process_async([sys.executable, tmp.name], cwd=BASE_DIR, label="Script Pad (Python)")
        else:
            tmp = tempfile.NamedTemporaryFile(delete=False, suffix=".cmd", mode="w", encoding="utf-8")
            tmp.write(code)
            tmp.close()
            self.run_process_async(["cmd.exe", "/c", tmp.name], cwd=BASE_DIR, label="Script Pad (Batch)")

    # ==========================================================================
    # ☆ DIALOGS & ACTIONS
    # ==========================================================================
    def open_in_mship_terminal(self, target_dir):
        target_dir = target_dir if os.path.isdir(target_dir) else BASE_DIR
        wt = find_wt()
        if wt:
            subprocess.Popen([wt, "-p", "{e94f4d8e-7b21-4c9a-9f12-03a900f80001}", "-d", target_dir])
        else:
            shell = find_pwsh()
            subprocess.Popen([shell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", BOOTSTRAP_PS1], cwd=target_dir)
        self.log_console(f"☆ Opened Møthership Ω Terminal at {target_dir}", "gold")

    def open_folder(self, path):
        if os.path.exists(path):
            os.startfile(path)
            self.log_console(f"☆ Opened Explorer: {path}", "mint")
        else:
            self.log_console(f"[!] Folder not found: {path}", "coral")

    def open_vscode(self, path):
        code_exe = shutil.which("code")
        if code_exe:
            subprocess.Popen([code_exe, path])
            self.log_console(f"☆ Opened VS Code: {path}", "sky")
        else:
            self.log_console("[!] VS Code CLI ('code') not found in PATH.", "coral")

    def open_script_file(self):
        fp = filedialog.askopenfilename(
            title="Open Script",
            filetypes=[("Scripts", "*.ps1 *.py *.bat *.cmd"), ("All files", "*.*")],
        )
        if not fp:
            return
        with open(fp, "r", encoding="utf-8", errors="replace") as f:
            content = f.read()
        self.script_editor.delete("1.0", "end")
        self.script_editor.insert("1.0", content)
        self.current_script_file = fp
        ext = os.path.splitext(fp)[1].lower()
        if ext == ".py":
            self.script_lang_var.set("Python (.py)")
        elif ext in (".bat", ".cmd"):
            self.script_lang_var.set("Batch (.cmd)")
        else:
            self.script_lang_var.set("PowerShell (.ps1)")
        self.log_console(f"☆ Loaded script: {fp}", "mint")

    def save_script_file(self):
        lang = self.script_lang_var.get()
        ext = ".py" if "Python" in lang else (".cmd" if "Batch" in lang else ".ps1")
        fp = filedialog.asksaveasfilename(title="Save Script As", defaultextension=ext)
        if not fp:
            return
        with open(fp, "w", encoding="utf-8") as f:
            f.write(self.script_editor.get("1.0", "end-1c"))
        self.current_script_file = fp
        self.log_console(f"☆ Saved script: {fp}", "mint")

    def promote_script_to_tool(self):
        if not self.current_script_file:
            self.save_script_file()
        if not self.current_script_file:
            return
        lang = self.script_lang_var.get()
        ttype = "python" if "Python" in lang else ("batch" if "Batch" in lang else "powershell")
        base = os.path.splitext(os.path.basename(self.current_script_file))[0]
        slug = re.sub(r"[^a-z0-9\-_]", "-", base.lower())
        tools = [x for x in self.tools_data.get("tools", []) if x.get("slug") != slug]
        tools.append(
            {
                "slug": slug,
                "name": base,
                "type": ttype,
                "category": "Scripts",
                "target": self.current_script_file,
                "args": "",
                "cwd": os.path.dirname(self.current_script_file),
                "description": f"Promoted from Script Pad ({os.path.basename(self.current_script_file)})",
            }
        )
        self.tools_data["tools"] = tools
        write_json(TOOLS_PATH, self.tools_data)
        self.render_tool_cards()
        self.log_console(f"☆ Added '{base}' to Launchpad (tools.json).", "gold")

    def open_add_tool_dialog(self):
        t = self.t
        dlg = tk.Toplevel(self.root)
        dlg.title("Register Tool in Møthership Ω")
        dlg.geometry("460x360")
        dlg.configure(bg=t["panel"])
        dlg.transient(self.root)
        dlg.grab_set()

        fields = {}
        specs = [
            ("Name", "My Utility"),
            ("Slug (ASCII)", "my-utility"),
            ("Target (path / command / URL)", ""),
            ("Args (optional)", ""),
            ("Description", ""),
        ]

        type_var = tk.StringVar(value="powershell")
        cat_var = tk.StringVar(value="Utilities")

        row_top = tk.Frame(dlg, bg=t["panel"])
        row_top.pack(fill="x", padx=16, pady=(14, 6))
        tk.Label(row_top, text="Type:", fg=t["fg"], bg=t["panel"]).pack(side="left")
        ttk.Combobox(row_top, textvariable=type_var, values=list(TYPE_META.keys()), state="readonly", width=13).pack(side="left", padx=6)
        tk.Label(row_top, text="Category:", fg=t["fg"], bg=t["panel"]).pack(side="left", padx=(10, 0))
        ttk.Combobox(row_top, textvariable=cat_var, values=["Utilities", "Scripts", "Apps", "Projects", "Snippets", "Links"], state="readonly", width=13).pack(
            side="left", padx=6
        )

        for lbl, default in specs:
            f = tk.Frame(dlg, bg=t["panel"])
            f.pack(fill="x", padx=16, pady=4)
            tk.Label(f, text=lbl, font=("Segoe UI", 8), fg=t["muted"], bg=t["panel"]).pack(anchor="w")
            e = tk.Entry(f, bg=t["surface"], fg=t["fg"], insertbackground=t["gold"], relief="flat")
            e.insert(0, default)
            e.pack(fill="x", ipady=3)
            fields[lbl] = e

        def browse():
            if type_var.get() == "folder":
                p = filedialog.askdirectory(title="Select Folder")
            else:
                p = filedialog.askopenfilename(title="Select Script or Executable")
            if p:
                fields["Target (path / command / URL)"].delete(0, "end")
                fields["Target (path / command / URL)"].insert(0, p)

        def save():
            name = fields["Name"].get().strip()
            slug = re.sub(r"[^a-z0-9\-_]", "-", fields["Slug (ASCII)"].get().strip().lower())
            target = fields["Target (path / command / URL)"].get().strip()
            if not name or not slug or not target:
                messagebox.showwarning("Missing Info", "Name, Slug, and Target are required.", parent=dlg)
                return
            tools = [x for x in self.tools_data.get("tools", []) if x.get("slug") != slug]
            tools.append(
                {
                    "slug": slug,
                    "name": name,
                    "type": type_var.get(),
                    "category": cat_var.get(),
                    "target": target,
                    "args": fields["Args (optional)"].get().strip(),
                    "cwd": "",
                    "description": fields["Description"].get().strip(),
                }
            )
            self.tools_data["tools"] = tools
            write_json(TOOLS_PATH, self.tools_data)
            self.render_tool_cards()
            self.log_console(f"☆ Registered tool '{name}' ({slug}).", "mint")
            dlg.destroy()

        btns = tk.Frame(dlg, bg=t["panel"])
        btns.pack(fill="x", padx=16, pady=12)
        self.make_btn(btns, "Browse...", browse, bg=t["surface"], fg=t["sky"]).pack(side="left")
        self.make_btn(btns, "✓ Save Tool", save, bg=t["mint"], fg=t["bg"], bold=True).pack(side="right")

    def delete_tool(self, slug):
        if not slug:
            return
        self.tools_data["tools"] = [x for x in self.tools_data.get("tools", []) if x.get("slug") != slug]
        write_json(TOOLS_PATH, self.tools_data)
        self.render_tool_cards()
        self.log_console(f"☆ Removed tool '{slug}'.", "muted")

    def add_dock_dialog(self):
        folder = filedialog.askdirectory(title="Select Project Folder to Dock")
        if not folder:
            return
        name = re.sub(r"[^a-z0-9\-_]", "-", os.path.basename(folder).lower())
        projects = [p for p in self.dock_data.get("projects", []) if p.get("name") != name]
        projects.append({"name": name, "path": folder, "description": ""})
        self.dock_data["projects"] = projects
        write_json(DOCK_PATH, self.dock_data)
        self.render_dock_list()
        self.log_console(f"☆ Docked project '{name}' -> {folder}", "mint")

    def toggle_module_enabled(self, slug):
        mods_cfg = self.config.setdefault("modules", {"auto_load": True, "disabled": []})
        disabled = list(mods_cfg.get("disabled", []))
        if slug in disabled:
            disabled.remove(slug)
            self.log_console(f"☆ Enabled module '{slug}' (run 'mship reload' in active shells).", "mint")
        else:
            disabled.append(slug)
            self.log_console(f"☆ Disabled module '{slug}'.", "peach")
        mods_cfg["disabled"] = disabled
        write_json(CONFIG_PATH, self.config)
        self.build_all()
        self.notebook.select(2)

    def apply_theme_preset(self, key):
        if key not in THEMES:
            return
        self.palette_key = key
        self.t = THEMES[key]
        self.config.setdefault("theme", {})["palette"] = key
        write_json(CONFIG_PATH, self.config)
        self.build_all()
        self.notebook.select(3)
        self.log_console(f"☆ Switched theme to '{THEMES[key]['label']}' ({key}).", "gold")

    def save_studio_prefs(self):
        self.config.setdefault("prompt", {})["layout"] = self.pref_layout.get()
        self.config["prompt"]["show_git"] = bool(self.pref_git.get())
        self.config["prompt"]["show_venv"] = bool(self.pref_venv.get())
        self.config["prompt"]["show_duration"] = bool(self.pref_dur.get())
        self.config.setdefault("shell", {})["greeting_style"] = self.pref_greeting.get()
        write_json(CONFIG_PATH, self.config)
        self.log_console("☆ Saved shell preferences to config.json.", "mint")

    def _get_running_overlay_pid(self):
        if not os.path.exists(OVERLAY_PID_PATH):
            return None
        try:
            with open(OVERLAY_PID_PATH, "r", encoding="ascii") as f:
                pid = int(f.read().strip())
            # Verify process is alive
            res = subprocess.run(
                ["tasklist", "/FI", f"PID eq {pid}", "/NH"],
                capture_output=True,
                text=True,
                creationflags=subprocess.CREATE_NO_WINDOW if sys.platform == "win32" else 0,
            )
            if str(pid) in (res.stdout or ""):
                return pid
        except Exception:
            pass
        return None

    def launch_overlay_process(self):
        if not os.path.exists(OVERLAY_PY):
            self.log_console("[!] overlay.py not found.", "coral")
            return
        if self._get_running_overlay_pid():
            self.log_console("☆ Telemetry Overlay is already running (changes hot-reload automatically).", "gold")
            return
        pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
        exe = pyw if os.path.exists(pyw) else sys.executable
        subprocess.Popen([exe, OVERLAY_PY], cwd=BASE_DIR)
        self.log_console("☆ Launched Møthership Ω Telemetry Overlay.", "mint")

    def stop_overlay_process(self):
        pid = self._get_running_overlay_pid()
        if not pid:
            self.log_console("☆ Telemetry Overlay is not currently running.", "muted")
            return
        try:
            subprocess.run(
                ["taskkill", "/PID", str(pid), "/F"],
                capture_output=True,
                creationflags=subprocess.CREATE_NO_WINDOW if sys.platform == "win32" else 0,
            )
            if os.path.exists(OVERLAY_PID_PATH):
                os.remove(OVERLAY_PID_PATH)
            self.log_console(f"☆ Stopped Telemetry Overlay (PID {pid}).", "peach")
        except Exception as e:
            self.log_console(f"[!] Could not stop overlay: {e}", "coral")

    def toggle_overlay_process(self):
        if self._get_running_overlay_pid():
            self.stop_overlay_process()
        else:
            self.launch_overlay_process()

    def save_overlay_settings(self):
        mon_labels = [m["label"] for m in self.monitors_list]
        chosen_lbl = self.ov_monitor_var.get()
        mon_idx = mon_labels.index(chosen_lbl) if chosen_lbl in mon_labels else 0

        ov = self.config.setdefault("overlay", {})
        ov.update(
            {
                "enabled": True,
                "monitor": mon_idx,
                "anchor": self.ov_anchor_var.get(),
                "size": self.ov_size_var.get(),
                "scale": round(float(self.ov_scale_var.get()), 2),
                "opacity": round(float(self.ov_opacity_var.get()), 2),
                "margin_x": int(self.ov_margin_x_var.get()),
                "margin_y": int(self.ov_margin_y_var.get()),
                "custom_x": int(self.ov_custom_x_var.get()),
                "custom_y": int(self.ov_custom_y_var.get()),
                "clickthrough": bool(self.ov_clickthrough_var.get()),
                "always_on_top": bool(self.ov_topmost_var.get()),
                "time_24h": bool(self.ov_24h_var.get()),
                "show_seconds": bool(self.ov_seconds_var.get()),
                "show_date": bool(self.ov_date_var.get()),
                "show_cpu": bool(self.ov_cpu_var.get()),
                "show_ram": bool(self.ov_ram_var.get()),
                "show_disk": bool(self.ov_disk_var.get()),
                "show_net": bool(self.ov_net_var.get()),
                "show_uptime": bool(self.ov_uptime_var.get()),
                "disk_drive": self.ov_drive_var.get().strip() or "C:\\",
            }
        )
        write_json(CONFIG_PATH, self.config)
        self.log_console(
            f"☆ Saved Overlay settings (Monitor {mon_idx + 1}, {ov['anchor']}, {ov['size']}, clickthrough={ov['clickthrough']}).",
            "gold",
        )

    def toggle_overlay_clickthrough(self):
        new_val = not bool(self.ov_clickthrough_var.get())
        self.ov_clickthrough_var.set(new_val)
        self.save_overlay_settings()
        if not new_val:
            self.log_console("🔓 Overlay unlocked — drag it anywhere on any monitor, then lock again!", "peach")
        else:
            self.log_console("🔒 Overlay clickthrough locked.", "mint")

    def save_startup_settings(self):
        self.config["startup"] = {
            "enabled": bool(self.st_enabled_var.get()),
            "launch_overlay": bool(self.st_overlay_var.get()),
            "launch_deck": bool(self.st_deck_var.get()),
            "launch_terminal": bool(self.st_term_var.get()),
        }
        write_json(CONFIG_PATH, self.config)
        if os.path.exists(SETUP_PY):
            self.run_process_async([sys.executable, SETUP_PY, "--sync-startup"], cwd=BASE_DIR, label="Sync Windows Startup")

    def sync_wt_theme(self, key):
        if os.path.exists(SETUP_PY):
            self.run_process_async([sys.executable, SETUP_PY, "--sync-theme", key], cwd=BASE_DIR, label=f"Sync WT Theme ({key})")

    def reload_all_data(self):
        self.config = read_json(CONFIG_PATH, {})
        self.tools_data = read_json(TOOLS_PATH, {"tools": []})
        self.dock_data = read_json(DOCK_PATH, {"projects": []})
        self.render_dock_list()
        self.render_tool_cards()
        self.log_console("☆ Reloaded config.json, tools.json, and dock.json.", "mint")

    def on_close(self):
        self.stop_active_process()
        self.root.destroy()


def main():
    root = tk.Tk()
    MothershipDeckApp(root)
    root.mainloop()


if __name__ == "__main__":
    main()
