# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆
# ☆ Author: ☆ MelodyHSong ☆
# ☆ Language: Python
# ☆ File Name: setup_integration.py
# ☆ Description: Tier 2 Windows integration manager for Møthership Ω.
#                Manages Windows Terminal profile + 4 warm-cosmic color schemes,
#                Explorer folder context menus, Desktop/Start Menu shortcuts,
#                and global mship / mothership CLI launcher shims.
# ☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆☆

import argparse
import ctypes
import json
import os
import re
import shutil
import subprocess
import sys
import winreg

if sys.platform == "win32":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass

# ==============================================================================
# ☆ CONFIGURATION & CONSTANTS
# ==============================================================================
APP_TITLE = "Møthership Ω"
APP_SLUG = "mothership_omega"
APP_DESCRIPTION = "Møthership Ω — Cozy Alien PowerShell Development Workbench"

WT_PROFILE_GUID = "{e94f4d8e-7b21-4c9a-9f12-03a900f80001}"
WT_PROFILE_NAME = "Møthership Ω"

CONTEXT_MENU_VERB = APP_SLUG
CONTEXT_MENU_LABEL = "Ω Open in Møthership"
SHORTCUT_NAME = "Møthership Ω.lnk"

BASE_DIR = os.path.dirname(os.path.abspath(__file__))
BOOTSTRAP_PS1 = os.path.join(BASE_DIR, "bootstrap.ps1")
CONFIG_JSON = os.path.join(BASE_DIR, "config.json")
DECK_EXE_RELEASE = os.path.join(
    BASE_DIR,
    "src",
    "Mothership.App",
    "bin",
    "Release",
    "net10.0-windows10.0.19041.0",
    "MothershipCommandDeck.exe",
)
DECK_EXE_DEBUG = os.path.join(
    BASE_DIR,
    "src",
    "Mothership.App",
    "bin",
    "Debug",
    "net10.0-windows10.0.19041.0",
    "MothershipCommandDeck.exe",
)
ASSET_ICO = os.path.join(BASE_DIR, "assets", "app_icon.ico")
ASSET_PNG = os.path.join(BASE_DIR, "assets", "app_icon.png")


def find_deck_executable():
    """Locate the native .NET 10 MothershipCommandDeck.exe (Release preferred, Debug fallback)."""
    if os.path.exists(DECK_EXE_RELEASE):
        return DECK_EXE_RELEASE
    if os.path.exists(DECK_EXE_DEBUG):
        return DECK_EXE_DEBUG
    return DECK_EXE_RELEASE

RUN_REG_KEY = r"Software\Microsoft\Windows\CurrentVersion\Run"
STARTUP_REG_NAMES = {
    "launch_overlay": "MothershipOmega_Overlay",
    "launch_deck": "MothershipOmega_Deck",
    "launch_terminal": "MothershipOmega_Terminal",
}

SHIM_BIN_DIR = os.path.join(
    os.environ.get("LOCALAPPDATA", os.path.expanduser("~")),
    "MothershipOmega",
    "bin",
)

WT_SCHEMES = {
    "warm_cosmic": {
        "name": "Møthership Warm Cosmic",
        "background": "#14121B",
        "foreground": "#ECE6DF",
        "cursorColor": "#F3D285",
        "selectionBackground": "#2D2742",
        "black": "#1E1A2B",
        "red": "#F28B82",
        "green": "#98E2C6",
        "yellow": "#F3D285",
        "blue": "#A5D8FF",
        "purple": "#C4B5FD",
        "cyan": "#9BE3DE",
        "white": "#ECE6DF",
        "brightBlack": "#625B72",
        "brightRed": "#FFABA3",
        "brightGreen": "#B5F2DB",
        "brightYellow": "#FBE3A6",
        "brightBlue": "#C2E5FF",
        "brightPurple": "#DDD2FE",
        "brightCyan": "#BAF0EC",
        "brightWhite": "#FFFBF5",
    },
    "nebula_peach": {
        "name": "Møthership Nebula Peach",
        "background": "#191418",
        "foreground": "#F5EBE4",
        "cursorColor": "#FAD692",
        "selectionBackground": "#3A2B35",
        "black": "#241C22",
        "red": "#F57E82",
        "green": "#A8E0BA",
        "yellow": "#FAD692",
        "blue": "#B8DAFF",
        "purple": "#EEB3D7",
        "cyan": "#A8E0D8",
        "white": "#F5EBE4",
        "brightBlack": "#726066",
        "brightRed": "#FFA2A5",
        "brightGreen": "#C4F0D2",
        "brightYellow": "#FFE5B5",
        "brightBlue": "#D4E8FF",
        "brightPurple": "#F7CFE7",
        "brightCyan": "#C6F2EC",
        "brightWhite": "#FFF9F5",
    },
    "starlight_mint": {
        "name": "Møthership Starlight Mint",
        "background": "#10181B",
        "foreground": "#E6F2EF",
        "cursorColor": "#F2DE94",
        "selectionBackground": "#21363C",
        "black": "#182428",
        "red": "#F49090",
        "green": "#A2F0B6",
        "yellow": "#F2DE94",
        "blue": "#94DAFF",
        "purple": "#BDC4FF",
        "cyan": "#8AE6CE",
        "white": "#E6F2EF",
        "brightBlack": "#546C70",
        "brightRed": "#FFB0B0",
        "brightGreen": "#C2FAD0",
        "brightYellow": "#FAECB5",
        "brightBlue": "#B8E8FF",
        "brightPurple": "#D9DDFF",
        "brightCyan": "#B2F5E4",
        "brightWhite": "#F5FFFD",
    },
    "midnight_lavender": {
        "name": "Møthership Midnight Lavender",
        "background": "#13111E",
        "foreground": "#EEEAF8",
        "cursorColor": "#F7E29A",
        "selectionBackground": "#2B2547",
        "black": "#1C182D",
        "red": "#F58694",
        "green": "#9AE8D4",
        "yellow": "#F7E29A",
        "blue": "#A8D2FF",
        "purple": "#CDB6FF",
        "cyan": "#A5E4E8",
        "white": "#EEEAF8",
        "brightBlack": "#665D80",
        "brightRed": "#FFAAB5",
        "brightGreen": "#B8F5E6",
        "brightYellow": "#FCEFBE",
        "brightBlue": "#C7E2FF",
        "brightPurple": "#E3D6FF",
        "brightCyan": "#C4F2F5",
        "brightWhite": "#FAF8FF",
    },
}

ALL_SCHEME_NAMES = {s["name"] for s in WT_SCHEMES.values()}


# ==============================================================================
# ☆ ENVIRONMENT & PATH HELPERS
# ==============================================================================
def get_active_palette_key():
    if os.path.exists(CONFIG_JSON):
        try:
            with open(CONFIG_JSON, "r", encoding="utf-8") as f:
                cfg = json.load(f)
            key = cfg.get("theme", {}).get("palette", "warm_cosmic")
            if key in WT_SCHEMES:
                return key
        except Exception:
            pass
    return "warm_cosmic"


def find_shell_executable():
    """Prefer PowerShell 7 (pwsh.exe via PATH, WindowsApps, or Program Files), fall back to PS 5.1."""
    pwsh = shutil.which("pwsh")
    if pwsh:
        return pwsh, "pwsh"

    candidates = [
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "pwsh.exe"),
        r"C:\Program Files\PowerShell\7\pwsh.exe",
        r"C:\Program Files\PowerShell\7-preview\pwsh.exe",
    ]
    for cand in candidates:
        if cand and os.path.exists(cand):
            return cand, "pwsh"

    ps5 = shutil.which("powershell") or r"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
    return ps5, "powershell"


def find_windows_terminal():
    wt = shutil.which("wt")
    if wt:
        return wt
    cand = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "wt.exe")
    return cand if os.path.exists(cand) else None


def find_wt_settings_path():
    local_app = os.environ.get("LOCALAPPDATA", "")
    candidates = [
        os.path.join(local_app, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
        os.path.join(local_app, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json"),
        os.path.join(local_app, "Microsoft", "Windows Terminal", "settings.json"),
    ]
    for path in candidates:
        if os.path.exists(path):
            return path
    return None


def get_desktop_path():
    return os.path.join(os.path.expanduser("~"), "Desktop")


def get_start_menu_path():
    appdata = os.environ.get("APPDATA", "")
    if appdata:
        p = os.path.join(appdata, "Microsoft", "Windows", "Start Menu", "Programs")
        if os.path.exists(p):
            return p
    return None


def build_shell_commandline():
    shell_exe, _ = find_shell_executable()
    return f'"{shell_exe}" -NoLogo -NoExit -ExecutionPolicy Bypass -File "{BOOTSTRAP_PS1}"'


def strip_jsonc(text):
    out = []
    i = 0
    n = len(text)
    in_str = False
    escape = False
    while i < n:
        ch = text[i]
        if in_str:
            out.append(ch)
            if escape:
                escape = False
            elif ch == "\\":
                escape = True
            elif ch == '"':
                in_str = False
            i += 1
        else:
            if ch == '"':
                in_str = True
                out.append(ch)
                i += 1
            elif ch == "/" and i + 1 < n and text[i + 1] == "/":
                i += 2
                while i < n and text[i] not in ("\r", "\n"):
                    i += 1
            elif ch == "/" and i + 1 < n and text[i + 1] == "*":
                i += 2
                while i + 1 < n and not (text[i] == "*" and text[i + 1] == "/"):
                    i += 1
                i += 2
            else:
                out.append(ch)
                i += 1
    cleaned = "".join(out)
    cleaned = re.sub(r",\s*([}\]])", r"\1", cleaned)
    return cleaned


def load_wt_settings(path):
    with open(path, "r", encoding="utf-8-sig") as f:
        raw = f.read()
    try:
        return json.loads(raw)
    except json.JSONDecodeError:
        return json.loads(strip_jsonc(raw))


def refresh_explorer():
    try:
        ctypes.windll.shell32.SHChangeNotify(0x08000000, 0x0000, None, None)
    except Exception:
        pass


def broadcast_env_change():
    try:
        ctypes.windll.user32.SendMessageTimeoutW(
            0xFFFF, 0x001A, 0, "Environment", 0x0002, 2000, None
        )
    except Exception:
        pass


def delete_key_recursive(root_hkey, subkey_path):
    try:
        key = winreg.OpenKey(root_hkey, subkey_path, 0, winreg.KEY_ALL_ACCESS)
    except FileNotFoundError:
        return True
    except PermissionError:
        return False

    while True:
        try:
            sub = winreg.EnumKey(key, 0)
            delete_key_recursive(root_hkey, f"{subkey_path}\\{sub}")
        except OSError:
            break
    winreg.CloseKey(key)

    try:
        winreg.DeleteKey(root_hkey, subkey_path)
        return True
    except OSError:
        return False


def get_ascii_safe_icon():
    """Copy app_icon.ico to pure-ASCII %LOCALAPPDATA%\\MothershipOmega so COM shortcuts never mangle Ω."""
    if not os.path.exists(ASSET_ICO):
        return ASSET_ICO
    safe_dir = os.path.dirname(SHIM_BIN_DIR)
    os.makedirs(safe_dir, exist_ok=True)
    safe_ico = os.path.join(safe_dir, "app_icon.ico")
    try:
        shutil.copy2(ASSET_ICO, safe_ico)
        return safe_ico
    except Exception:
        return ASSET_ICO


def create_shortcut(target_path, arguments, shortcut_path, icon_path, working_dir, description):
    """Create a .lnk at an ASCII temp path then move with Unicode MoveFileW so Ω stays intact."""
    import tempfile

    tmp_lnk = os.path.join(tempfile.gettempdir(), "mothership_omega_tmp.lnk")
    if os.path.exists(tmp_lnk):
        try:
            os.remove(tmp_lnk)
        except OSError:
            pass

    ps_script = (
        "$ws = New-Object -ComObject WScript.Shell; "
        "$s = $ws.CreateShortcut($env:MSHIP_LNK_PATH); "
        "$s.TargetPath = $env:MSHIP_LNK_TARGET; "
        "$s.Arguments = $env:MSHIP_LNK_ARGS; "
        "$s.WorkingDirectory = $env:MSHIP_LNK_WORKDIR; "
        "$s.IconLocation = $env:MSHIP_LNK_ICON; "
        "$s.Description = $env:MSHIP_LNK_DESC; "
        "$s.Save();"
    )
    env = os.environ.copy()
    env["MSHIP_LNK_PATH"] = tmp_lnk
    env["MSHIP_LNK_TARGET"] = target_path
    env["MSHIP_LNK_ARGS"] = arguments
    env["MSHIP_LNK_WORKDIR"] = working_dir
    env["MSHIP_LNK_ICON"] = f"{icon_path},0"
    env["MSHIP_LNK_DESC"] = description

    try:
        shell_exe, _ = find_shell_executable()
        res = subprocess.run(
            [shell_exe, "-NoProfile", "-WindowStyle", "Hidden", "-Command", ps_script],
            capture_output=True,
            text=True,
            env=env,
        )
        if res.returncode == 0 and os.path.exists(tmp_lnk):
            os.makedirs(os.path.dirname(shortcut_path), exist_ok=True)
            shutil.move(tmp_lnk, shortcut_path)
            return True
        return False
    except Exception as e:
        print(f"  [!] Error creating shortcut {shortcut_path}: {e}")
        return False


# ==============================================================================
# ☆ WINDOWS TERMINAL INTEGRATION & LIVE THEME SYNC
# ==============================================================================
def install_wt_profile(palette_key=None):
    wt_settings = find_wt_settings_path()
    if not wt_settings:
        print("  [!] Windows Terminal settings.json not found — skipping WT profile.")
        return False

    palette_key = palette_key if palette_key in WT_SCHEMES else get_active_palette_key()
    active_scheme_name = WT_SCHEMES[palette_key]["name"]

    backup_path = wt_settings + ".mothership.bak"
    shutil.copy2(wt_settings, backup_path)

    data = load_wt_settings(wt_settings)

    # 1. Upsert all 4 Warm Cosmic schemes
    schemes = data.setdefault("schemes", [])
    schemes = [s for s in schemes if s.get("name") not in ALL_SCHEME_NAMES]
    for scheme in WT_SCHEMES.values():
        schemes.append(scheme)
    data["schemes"] = schemes

    # 2. Upsert Møthership Ω profile
    profiles_obj = data.setdefault("profiles", {})
    profile_list = profiles_obj if isinstance(profiles_obj, list) else profiles_obj.setdefault("list", [])

    icon_file = ASSET_PNG if os.path.exists(ASSET_PNG) else ASSET_ICO
    new_profile = {
        "guid": WT_PROFILE_GUID,
        "name": WT_PROFILE_NAME,
        "commandline": build_shell_commandline(),
        "startingDirectory": "%USERPROFILE%",
        "icon": icon_file,
        "tabTitle": "Ω Møthership",
        "colorScheme": active_scheme_name,
        "font": {
            "face": "Cascadia Code",
            "size": 11,
        },
        "padding": "12, 12, 12, 12",
        "useAcrylic": False,
        "opacity": 96,
        "cursorShape": "bar",
        "hidden": False,
    }

    updated = False
    for idx, p in enumerate(profile_list):
        if p.get("guid") == WT_PROFILE_GUID or p.get("name") == WT_PROFILE_NAME:
            profile_list[idx] = new_profile
            updated = True
            break
    if not updated:
        profile_list.append(new_profile)

    with open(wt_settings, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=4, ensure_ascii=False)
        f.write("\n")

    print(f"  [✓] Windows Terminal profile '{WT_PROFILE_NAME}' installed (scheme: '{active_scheme_name}').")
    print(f"      Backup saved to: {backup_path}")
    return True


def sync_wt_theme(palette_key):
    """Switch the Windows Terminal profile colorScheme to one of the 4 presets cleanly."""
    if palette_key not in WT_SCHEMES:
        print(f"  [!] Unknown palette '{palette_key}'. Valid: {', '.join(WT_SCHEMES.keys())}")
        return False

    wt_settings = find_wt_settings_path()
    if not wt_settings:
        return False

    data = load_wt_settings(wt_settings)
    schemes = data.setdefault("schemes", [])
    schemes = [s for s in schemes if s.get("name") not in ALL_SCHEME_NAMES]
    for scheme in WT_SCHEMES.values():
        schemes.append(scheme)
    data["schemes"] = schemes

    scheme_name = WT_SCHEMES[palette_key]["name"]
    profiles_obj = data.get("profiles", {})
    profile_list = profiles_obj if isinstance(profiles_obj, list) else profiles_obj.get("list", [])
    for p in profile_list:
        if p.get("guid") == WT_PROFILE_GUID or p.get("name") == WT_PROFILE_NAME:
            p["colorScheme"] = scheme_name
            break

    with open(wt_settings, "w", encoding="utf-8") as f:
        json.dump(data, f, indent=4, ensure_ascii=False)
        f.write("\n")

    print(f"  [✓] Synced Windows Terminal color scheme -> '{scheme_name}'.")
    return True


def uninstall_wt_profile():
    wt_settings = find_wt_settings_path()
    if not wt_settings:
        return False

    try:
        data = load_wt_settings(wt_settings)
    except Exception as e:
        print(f"  [!] Could not read Windows Terminal settings.json: {e}")
        return False

    changed = False
    schemes = data.get("schemes", [])
    new_schemes = [s for s in schemes if s.get("name") not in ALL_SCHEME_NAMES]
    if len(new_schemes) != len(schemes):
        data["schemes"] = new_schemes
        changed = True

    profiles_obj = data.get("profiles", {})
    profile_list = profiles_obj if isinstance(profiles_obj, list) else profiles_obj.get("list", [])
    new_profiles = [
        p for p in profile_list
        if p.get("guid") != WT_PROFILE_GUID and p.get("name") != WT_PROFILE_NAME
    ]
    if len(new_profiles) != len(profile_list):
        if isinstance(profiles_obj, list):
            data["profiles"] = new_profiles
        else:
            profiles_obj["list"] = new_profiles
        changed = True

    if changed:
        shutil.copy2(wt_settings, wt_settings + ".mothership.uninstall.bak")
        with open(wt_settings, "w", encoding="utf-8") as f:
            json.dump(data, f, indent=4, ensure_ascii=False)
            f.write("\n")
        print(f"  [✓] Removed Windows Terminal profile '{WT_PROFILE_NAME}' & color schemes.")
    else:
        print("  [ ] Windows Terminal profile was not present.")
    return changed


# ==============================================================================
# ☆ EXPLORER CONTEXT MENU (HKCU)
# ==============================================================================
CONTEXT_MENU_KEYS = [
    f"Software\\Classes\\Directory\\Background\\shell\\{CONTEXT_MENU_VERB}",
    f"Software\\Classes\\Directory\\shell\\{CONTEXT_MENU_VERB}",
]


def install_context_menus():
    wt_exe = find_windows_terminal()
    safe_icon = get_ascii_safe_icon()
    if wt_exe:
        cmd_bg = f'"{wt_exe}" -p "{WT_PROFILE_GUID}" -d "%V"'
        cmd_dir = f'"{wt_exe}" -p "{WT_PROFILE_GUID}" -d "%1"'
    else:
        shell_exe, _ = find_shell_executable()
        cmd_bg = f'"{shell_exe}" -NoLogo -NoExit -ExecutionPolicy Bypass -Command "Set-Location -LiteralPath \'%V\'; & \'{BOOTSTRAP_PS1}\'"'
        cmd_dir = f'"{shell_exe}" -NoLogo -NoExit -ExecutionPolicy Bypass -Command "Set-Location -LiteralPath \'%1\'; & \'{BOOTSTRAP_PS1}\'"'

    pairs = [
        (CONTEXT_MENU_KEYS[0], cmd_bg),
        (CONTEXT_MENU_KEYS[1], cmd_dir),
    ]

    count = 0
    for key_path, command_str in pairs:
        try:
            with winreg.CreateKey(winreg.HKEY_CURRENT_USER, key_path) as k:
                winreg.SetValueEx(k, "", 0, winreg.REG_SZ, CONTEXT_MENU_LABEL)
                if os.path.exists(safe_icon):
                    winreg.SetValueEx(k, "Icon", 0, winreg.REG_SZ, safe_icon)
            with winreg.CreateKey(winreg.HKEY_CURRENT_USER, f"{key_path}\\command") as ck:
                winreg.SetValueEx(ck, "", 0, winreg.REG_SZ, command_str)
            count += 1
        except Exception as e:
            print(f"  [!] Failed to register {key_path}: {e}")

    print(f"  [✓] Explorer right-click menu registered ({count}/2 entries: '{CONTEXT_MENU_LABEL}').")
    return count > 0


def uninstall_context_menus():
    for key_path in CONTEXT_MENU_KEYS:
        delete_key_recursive(winreg.HKEY_CURRENT_USER, key_path)
    print("  [✓] Explorer right-click context menus removed.")


# ==============================================================================
# ☆ GLOBAL CLI SHIM (mship / mothership) IN USER PATH
# ==============================================================================
def get_user_path():
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment", 0, winreg.KEY_READ) as k:
            val, reg_type = winreg.QueryValueEx(k, "Path")
            return val, reg_type
    except FileNotFoundError:
        return "", winreg.REG_EXPAND_SZ


def install_cli_shims():
    os.makedirs(SHIM_BIN_DIR, exist_ok=True)

    deck_exe = find_deck_executable()
    pointer_path = os.path.join(SHIM_BIN_DIR, "mothership_home.json")
    with open(pointer_path, "w", encoding="utf-8") as f:
        json.dump(
            {
                "root": BASE_DIR,
                "bootstrap": BOOTSTRAP_PS1,
                "deck_exe": deck_exe,
                "wt_profile": WT_PROFILE_GUID,
            },
            f,
            indent=2,
            ensure_ascii=False,
        )

    launcher_py = os.path.join(SHIM_BIN_DIR, "launch.py")
    launcher_code = '''import json
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, "mothership_home.json"), "r", encoding="utf-8") as f:
    META = json.load(f)

DECK_FLAGS = {
    "deck": [],
    "gui": [],
    "launcher": ["--launcher"],
    "notes": ["--notes"],
    "snooper": ["--snooper"],
    "visor": ["--visor"],
    "forge": ["--forge"],
    "clip": ["--clipboard"],
    "clipboard": ["--clipboard"],
}

if len(sys.argv) > 1 and sys.argv[1].lower() in DECK_FLAGS:
    exe = META.get("deck_exe", "")
    if exe and os.path.exists(exe):
        extra = DECK_FLAGS[sys.argv[1].lower()] + sys.argv[2:]
        subprocess.Popen([exe, *extra], cwd=META["root"])
        raise SystemExit(0)
    print(f"[!] MothershipCommandDeck.exe not found at: {exe}")
    print("    Run build.bat in the Mothership Omega folder first.")
    raise SystemExit(1)

target_dir = os.getcwd()
if len(sys.argv) > 1 and os.path.isdir(sys.argv[1]):
    target_dir = os.path.abspath(sys.argv[1])

wt = shutil.which("wt") or os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "wt.exe")
if wt and os.path.exists(wt):
    subprocess.Popen([wt, "-p", META["wt_profile"], "-d", target_dir])
else:
    pwsh = shutil.which("pwsh") or os.path.join(os.environ.get("LOCALAPPDATA", ""), "Microsoft", "WindowsApps", "pwsh.exe")
    shell = pwsh if (pwsh and os.path.exists(pwsh)) else (shutil.which("powershell") or "powershell")
    subprocess.Popen(
        [shell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", META["bootstrap"]],
        cwd=target_dir,
    )
'''
    with open(launcher_py, "w", encoding="utf-8") as f:
        f.write(launcher_code)

    shim_cmd = '@echo off\r\npython "%~dp0launch.py" %*\r\n'
    for name in ("mship.cmd", "mothership.cmd"):
        with open(os.path.join(SHIM_BIN_DIR, name), "w", encoding="ascii") as f:
            f.write(shim_cmd)

    cur_path, reg_type = get_user_path()
    parts = [p for p in cur_path.split(";") if p.strip()]
    normalized = [os.path.normcase(os.path.normpath(p)) for p in parts]
    target_norm = os.path.normcase(os.path.normpath(SHIM_BIN_DIR))

    if target_norm not in normalized:
        parts.append(SHIM_BIN_DIR)
        new_path = ";".join(parts)
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment", 0, winreg.KEY_SET_VALUE) as k:
            winreg.SetValueEx(k, "Path", 0, reg_type, new_path)
        broadcast_env_change()
        print(f"  [✓] Added '{SHIM_BIN_DIR}' to user PATH (mship / mothership).")
    else:
        print(f"  [✓] CLI shims refreshed in '{SHIM_BIN_DIR}' (already in user PATH).")


def uninstall_cli_shims():
    cur_path, reg_type = get_user_path()
    parts = [p for p in cur_path.split(";") if p.strip()]
    target_norm = os.path.normcase(os.path.normpath(SHIM_BIN_DIR))
    filtered = [p for p in parts if os.path.normcase(os.path.normpath(p)) != target_norm]

    if len(filtered) != len(parts):
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment", 0, winreg.KEY_SET_VALUE) as k:
            winreg.SetValueEx(k, "Path", 0, reg_type, ";".join(filtered))
        broadcast_env_change()
        print(f"  [✓] Removed '{SHIM_BIN_DIR}' from user PATH.")

    if os.path.isdir(SHIM_BIN_DIR):
        shutil.rmtree(SHIM_BIN_DIR, ignore_errors=True)
        print("  [✓] Removed CLI launcher shims (mship / mothership).")


# ==============================================================================
# ☆ SHORTCUTS (DESKTOP & START MENU)
# ==============================================================================
def install_shortcuts():
    deck_exe = find_deck_executable()
    if os.path.exists(deck_exe):
        target = deck_exe
        args = ""
        work_dir = BASE_DIR
    else:
        wt_exe = find_windows_terminal()
        if wt_exe:
            target = wt_exe
            args = f'-p "{WT_PROFILE_GUID}"'
        else:
            target, _ = find_shell_executable()
            args = f'-NoLogo -NoExit -ExecutionPolicy Bypass -File "{BOOTSTRAP_PS1}"'
        work_dir = os.path.expanduser("~")

    icon_target = get_ascii_safe_icon() if os.path.exists(ASSET_ICO) else target

    placed = 0
    desk_lnk = os.path.join(get_desktop_path(), SHORTCUT_NAME)
    if create_shortcut(target, args, desk_lnk, icon_target, work_dir, APP_DESCRIPTION):
        print(f"  [✓] Desktop shortcut created: {desk_lnk}")
        placed += 1

    sm = get_start_menu_path()
    if sm:
        sm_lnk = os.path.join(sm, SHORTCUT_NAME)
        if create_shortcut(target, args, sm_lnk, icon_target, work_dir, APP_DESCRIPTION):
            print(f"  [✓] Start Menu shortcut created: {sm_lnk}")
            placed += 1
    return placed


def uninstall_shortcuts():
    targets = [os.path.join(get_desktop_path(), SHORTCUT_NAME)]
    sm = get_start_menu_path()
    if sm:
        targets.append(os.path.join(sm, SHORTCUT_NAME))
    for lnk in targets:
        if os.path.exists(lnk):
            try:
                os.remove(lnk)
                print(f"  [✓] Removed shortcut: {lnk}")
            except OSError as e:
                print(f"  [!] Could not remove {lnk}: {e}")


# ==============================================================================
# ☆ WINDOWS STARTUP MANAGEMENT (HKCU\...\CurrentVersion\Run)
# ==============================================================================
def get_pythonw_exe():
    py_dir = os.path.dirname(sys.executable)
    pyw = os.path.join(py_dir, "pythonw.exe")
    return pyw if os.path.exists(pyw) else sys.executable


def get_startup_status():
    """Read which Møthership Ω entries are currently active in HKCU Run."""
    status = {}
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, RUN_REG_KEY, 0, winreg.KEY_READ) as k:
            for key_name, reg_val_name in STARTUP_REG_NAMES.items():
                try:
                    val, _ = winreg.QueryValueEx(k, reg_val_name)
                    status[key_name] = bool(val)
                except FileNotFoundError:
                    status[key_name] = False
    except OSError:
        for key_name in STARTUP_REG_NAMES:
            status[key_name] = False
    return status


def sync_startup_entries(startup_cfg=None):
    """Sync HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run with config.json."""
    if startup_cfg is None:
        startup_cfg = {}
        if os.path.exists(CONFIG_JSON):
            try:
                with open(CONFIG_JSON, "r", encoding="utf-8") as f:
                    startup_cfg = json.load(f).get("startup", {})
            except Exception:
                startup_cfg = {}

    master_enabled = bool(startup_cfg.get("enabled", False))
    deck_exe = find_deck_executable()
    wt = find_windows_terminal()
    shell_exe, _ = find_shell_executable()

    commands = {
        "launch_overlay": f'"{deck_exe}"',
        "launch_deck": f'"{deck_exe}"',
        "launch_terminal": (
            f'"{wt}" -p "{WT_PROFILE_GUID}"'
            if wt
            else f'"{shell_exe}" -NoLogo -NoExit -ExecutionPolicy Bypass -File "{BOOTSTRAP_PS1}"'
        ),
    }

    active_labels = []
    with winreg.CreateKey(winreg.HKEY_CURRENT_USER, RUN_REG_KEY) as k:
        for key_name, reg_val_name in STARTUP_REG_NAMES.items():
            should_run = master_enabled and bool(startup_cfg.get(key_name, False))
            if should_run:
                winreg.SetValueEx(k, reg_val_name, 0, winreg.REG_SZ, commands[key_name])
                active_labels.append(key_name.replace("launch_", ""))
            else:
                try:
                    winreg.DeleteValue(k, reg_val_name)
                except FileNotFoundError:
                    pass

    if active_labels:
        print(f"  [✓] Windows Startup ENABLED for: {', '.join(active_labels)}")
    else:
        print("  [✓] Windows Startup DISABLED (all Møthership Ω startup entries cleared).")
    return active_labels


def uninstall_startup_entries():
    sync_startup_entries({"enabled": False})


# ==============================================================================
# ☆ STATUS / DRY-RUN CHECK
# ==============================================================================
def check_status():
    print(f"\n☆ {APP_TITLE} — Tier 2 Integration Status (Read-Only Check)\n")

    shell_exe, shell_kind = find_shell_executable()
    wt_exe = find_windows_terminal()
    wt_settings = find_wt_settings_path()

    print("--- Local Environment ---")
    print(f"  [i] Home Directory     : {BASE_DIR}")
    print(f"  [i] Selected Shell     : {shell_kind} ({shell_exe})")
    print(f"  [{'✓' if wt_exe else ' '}] Windows Terminal   : {wt_exe or 'Not found'}")
    print(f"  [{'✓' if os.path.exists(ASSET_ICO) else ' '}] ICO Asset          : {ASSET_ICO}")
    print(f"  [{'✓' if os.path.exists(ASSET_PNG) else ' '}] PNG Asset          : {ASSET_PNG}")

    print("\n--- Windows Terminal Profile ---")
    wt_installed = False
    if wt_settings:
        try:
            data = load_wt_settings(wt_settings)
            profiles_obj = data.get("profiles", {})
            plist = profiles_obj if isinstance(profiles_obj, list) else profiles_obj.get("list", [])
            prof = next((p for p in plist if p.get("guid") == WT_PROFILE_GUID or p.get("name") == WT_PROFILE_NAME), None)
            wt_installed = prof is not None
            schemes_found = sum(1 for s in data.get("schemes", []) if s.get("name") in ALL_SCHEME_NAMES)
            active_scheme = prof.get("colorScheme", "") if prof else ""
            print(f"  [{'✓' if wt_installed else ' '}] Profile '{WT_PROFILE_NAME}' ({active_scheme or 'not installed'})")
            print(f"  [{'✓' if schemes_found > 0 else ' '}] Warm Cosmic Schemes ({schemes_found}/{len(WT_SCHEMES)} installed)")
        except Exception as e:
            print(f"  [!] Could not parse WT settings.json: {e}")
    else:
        print("  [ ] Windows Terminal settings.json not found")

    print("\n--- Explorer Right-Click Menu ---")
    ctx_count = 0
    for key_path in CONTEXT_MENU_KEYS:
        label = "Folder Background" if "Background" in key_path else "Folder Item"
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, key_path, 0, winreg.KEY_READ) as k:
                val, _ = winreg.QueryValueEx(k, "")
                print(f"  [✓] {label:<18} -> '{val}'")
                ctx_count += 1
        except FileNotFoundError:
            print(f"  [ ] {label:<18} -> Not registered")

    print("\n--- Shortcuts & Global CLI Shims ---")
    desk_lnk = os.path.join(get_desktop_path(), SHORTCUT_NAME)
    print(f"  [{'✓' if os.path.exists(desk_lnk) else ' '}] Desktop Shortcut   -> {desk_lnk}")
    sm = get_start_menu_path()
    if sm:
        sm_lnk = os.path.join(sm, SHORTCUT_NAME)
        print(f"  [{'✓' if os.path.exists(sm_lnk) else ' '}] Start Menu         -> {sm_lnk}")

    shim_ok = os.path.exists(os.path.join(SHIM_BIN_DIR, "mship.cmd"))
    cur_path, _ = get_user_path()
    in_path = any(
        os.path.normcase(os.path.normpath(p)) == os.path.normcase(os.path.normpath(SHIM_BIN_DIR))
        for p in cur_path.split(";") if p.strip()
    )
    print(f"  [{'✓' if shim_ok else ' '}] CLI Shims          -> {SHIM_BIN_DIR}")
    print(f"  [{'✓' if in_path else ' '}] User PATH Entry    -> {'Present' if in_path else 'Not added'}")

    print("\n--- Windows Startup (HKCU Run) ---")
    st = get_startup_status()
    for k_name, label in (
        ("launch_overlay", "Telemetry Overlay"),
        ("launch_deck", "Command Deck GUI"),
        ("launch_terminal", "Møthership Terminal"),
    ):
        print(f"  [{'✓' if st.get(k_name) else ' '}] Run at Login       -> {label}")

    active = wt_installed or ctx_count > 0 or shim_ok
    print(f"\n{'✨' if active else '💤'} Status: {'ACTIVE' if active else 'NOT INSTALLED (run install.bat or --install)'}\n")
    return active


# ==============================================================================
# ☆ INSTALL & UNINSTALL ORCHESTRATION
# ==============================================================================
def install(args):
    print(f"\n☆ Installing {APP_TITLE} Tier 2 Windows Integration...\n")

    if not os.path.exists(ASSET_ICO) or not os.path.exists(ASSET_PNG):
        gen_script = os.path.join(BASE_DIR, "generate_icon.py")
        if os.path.exists(gen_script):
            print("  [+] Generating Ω >_ icon assets...")
            subprocess.run([sys.executable, gen_script], check=False)

    if not args.no_wt:
        install_wt_profile()
    if not args.no_context_menu:
        install_context_menus()
    if not args.no_shortcuts:
        install_shortcuts()
    if not args.no_path:
        install_cli_shims()

    refresh_explorer()
    print(f"\n✨ {APP_TITLE} integration installed! Open Windows Terminal, type 'mship', or right-click any folder.\n")


def uninstall():
    print(f"\n☆ Uninstalling {APP_TITLE} Tier 2 Windows Integration...\n")
    uninstall_wt_profile()
    uninstall_context_menus()
    uninstall_shortcuts()
    uninstall_cli_shims()
    uninstall_startup_entries()
    refresh_explorer()
    print(f"\n✨ {APP_TITLE} integration cleanly removed.\n")


def main():
    parser = argparse.ArgumentParser(description=f"{APP_TITLE} Tier 2 Windows Integration Manager")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--check", action="store_true", help="Inspect current integration status (read-only)")
    group.add_argument("--install", action="store_true", help="Install WT profile, Explorer menu, shortcuts, and CLI shims")
    group.add_argument("--uninstall", action="store_true", help="Cleanly remove all Windows integrations")
    group.add_argument("--sync-theme", metavar="PRESET", help="Sync active Windows Terminal colorScheme to a preset")
    group.add_argument("--sync-startup", action="store_true", help="Sync Windows Startup (HKCU Run) entries from config.json")

    parser.add_argument("--no-wt", action="store_true", help="Skip Windows Terminal profile & color schemes")
    parser.add_argument("--no-context-menu", action="store_true", help="Skip Explorer right-click menu")
    parser.add_argument("--no-shortcuts", action="store_true", help="Skip Desktop & Start Menu shortcuts")
    parser.add_argument("--no-path", action="store_true", help="Skip global mship/mothership PATH shim")

    args = parser.parse_args()

    if args.install:
        install(args)
    elif args.uninstall:
        uninstall()
    elif args.sync_theme:
        sync_wt_theme(args.sync_theme)
    elif args.sync_startup:
        sync_startup_entries()
    else:
        check_status()


if __name__ == "__main__":
    main()
