# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python
# ☆ File Name: modules/doctor/doctor.py
# ☆ Description: Drop-in Python module for Møthership Ω — checks local dev
#                environment, runtimes, Windows Terminal, and cozy fonts.
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import json
import os
import shutil
import subprocess
import sys

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

USE_COLOR = not bool(os.environ.get("NO_COLOR"))

def ansi(r, g, b, bold=False):
    if not USE_COLOR:
        return ""
    prefix = "1;" if bold else ""
    return f"\x1b[{prefix}38;2;{r};{g};{b}m"

RESET = "\x1b[0m" if USE_COLOR else ""
GOLD = ansi(243, 210, 133, bold=True)
GOLD_SOFT = ansi(243, 210, 133)
PEACH = ansi(245, 184, 149)
MINT = ansi(152, 226, 198)
LAVENDER = ansi(196, 181, 253)
CORAL = ansi(242, 139, 130)
MUTED = ansi(142, 134, 158)
FG = ansi(236, 230, 223)


def run_version(cmd):
    try:
        res = subprocess.run(cmd, capture_output=True, text=True, timeout=4)
        out = (res.stdout or res.stderr or "").strip().splitlines()
        return out[0].strip() if out else ""
    except Exception:
        return ""


def check_tool(label, exe_names, version_args=None, optional=False, hint="", extra_paths=None):
    found = None
    for name in exe_names:
        found = shutil.which(name)
        if found:
            break
    if not found and extra_paths:
        for p in extra_paths:
            if p and os.path.exists(p):
                found = p
                break

    if found:
        ver = run_version([found] + version_args) if version_args else found
        return ("ok", label, ver or found, "")

    status = "warn" if optional else "fail"
    return (status, label, "Not found", hint)


def check_pillow():
    try:
        import PIL
        return ("ok", "Pillow (icon gen)", f"v{PIL.__version__}", "")
    except ImportError:
        return ("warn", "Pillow (icon gen)", "Not installed", "pip install pillow")


def check_wt_settings():
    local_app = os.environ.get("LOCALAPPDATA", "")
    candidates = [
        os.path.join(local_app, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
        os.path.join(local_app, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
        os.path.join(local_app, "Microsoft", "Windows Terminal", "settings.json"),
    ]
    for path in candidates:
        if os.path.exists(path):
            try:
                with open(path, "r", encoding="utf-8") as f:
                    data = json.load(f)
                profiles = data.get("profiles", {}).get("list", [])
                installed = any(p.get("name") == "Møthership Ω" for p in profiles)
                detail = "Profile active" if installed else "WT ready (run install.bat to add profile)"
                return ("ok" if installed else "warn", "WT Profile", detail, "")
            except Exception:
                return ("warn", "WT Profile", "settings.json found (could not parse)", "")
    return ("warn", "WT Profile", "Windows Terminal settings.json not found", "")


def check_fonts():
    preferred = [
        ("Cascadia Code", "cascadia code"),
        ("Cascadia Mono", "cascadia mono"),
        ("JetBrains Mono", "jetbrains mono"),
        ("Fira Code", "fira code"),
    ]
    found = set()

    # Query installed Windows font families via GDI (includes MSIX / Windows Terminal fonts)
    if sys.platform == "win32":
        try:
            import ctypes
            from ctypes import wintypes

            class LOGFONTW(ctypes.Structure):
                _fields_ = [
                    ("lfHeight", wintypes.LONG),
                    ("lfWidth", wintypes.LONG),
                    ("lfEscapement", wintypes.LONG),
                    ("lfOrientation", wintypes.LONG),
                    ("lfWeight", wintypes.LONG),
                    ("lfItalic", wintypes.BYTE),
                    ("lfUnderline", wintypes.BYTE),
                    ("lfStrikeOut", wintypes.BYTE),
                    ("lfCharSet", wintypes.BYTE),
                    ("lfOutPrecision", wintypes.BYTE),
                    ("lfClipPrecision", wintypes.BYTE),
                    ("lfQuality", wintypes.BYTE),
                    ("lfPitchAndFamily", wintypes.BYTE),
                    ("lfFaceName", wintypes.WCHAR * 32),
                ]

            ENUMFONTPROC = ctypes.WINFUNCTYPE(
                ctypes.c_int,
                ctypes.POINTER(LOGFONTW),
                ctypes.c_void_p,
                wintypes.DWORD,
                wintypes.LPARAM,
            )

            seen = set()

            def _cb(lpelfe, _lpntme, _font_type, _lparam):
                face = lpelfe.contents.lfFaceName
                if face:
                    seen.add(face.lower())
                return 1

            hdc = ctypes.windll.user32.GetDC(0)
            try:
                lf = LOGFONTW()
                lf.lfCharSet = 1  # DEFAULT_CHARSET
                ctypes.windll.gdi32.EnumFontFamiliesExW(hdc, ctypes.byref(lf), ENUMFONTPROC(_cb), 0, 0)
            finally:
                ctypes.windll.user32.ReleaseDC(0, hdc)

            for face in seen:
                for display, token in preferred:
                    if token in face:
                        found.add(display)
        except Exception:
            pass

    if found:
        return ("ok", "Monospace Fonts", ", ".join(sorted(found)), "")
    return ("warn", "Monospace Fonts", "Cascadia/JetBrains not detected", "Install Cascadia Code or JetBrains Mono")


def main():
    print()
    print(f"  {GOLD}Ω >_{RESET}  {FG}Møthership Ω Doctor{RESET}  {GOLD_SOFT}☆{RESET}  {MUTED}Environment Telemetry{RESET}")
    print()

    pwsh_extras = [
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "pwsh.exe"),
        r"C:\Program Files\PowerShell\7\pwsh.exe",
    ]
    checks = [
        check_tool("PowerShell 7", ["pwsh"], ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"],
                   optional=True, hint="Optional upgrade: winget install Microsoft.PowerShell", extra_paths=pwsh_extras),
        check_tool("Windows PS 5.1", ["powershell"], ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"]),
        check_tool("Windows Terminal", ["wt"], None, optional=True, hint="Install from Microsoft Store"),
        check_tool("Git", ["git"], ["--version"], optional=True),
        check_tool("Python", ["python", "py"], ["--version"]),
        check_pillow(),
        check_fonts(),
        check_wt_settings(),
    ]

    for status, label, detail, hint in checks:
        if status == "ok":
            mark = f"{MINT}✓{RESET}"
        elif status == "warn":
            mark = f"{GOLD_SOFT}☆{RESET}"
        else:
            mark = f"{CORAL}✗{RESET}"

        print(f"  {mark}  {PEACH}{label:<18}{RESET} {FG}{detail}{RESET}")
        if hint:
            print(f"     {MUTED}→ {hint}{RESET}")

    print()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
