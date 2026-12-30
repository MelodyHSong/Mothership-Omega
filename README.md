# `Ω >_` Møthership Ω — v1.5.0 ☆

> A native `.NET 10 LTS` cozy-alien Command Deck, full Windows File Explorer replacement (Thumbnail Grid + `Ctrl+Wheel` Zoom, Native Clipboard, ZIP, Undo, Live Auto-Refresh), GPU CRT-bloom ConPTY terminal with clickable OSC 8 links, **📡 Holodeck** VRChat-style link video player with curved CRT screen & floating PiP, Forge IDE, 11 Command Bays, Hybrid Sideloadable Desktop Widgets, System-Wide Window Snap Zones, Self-Updater, and Windows Setup Installer.

---

## ☆ Highlights (v1.5.0)

### 📡 Holodeck — VRChat-Style Link Video Player & Floating PiP
- **Toggleable Right Beside Your Terminal:** Click **`📡 Holodeck`** on the Terminal header bar (or launch via `Alt+Space`), resize smoothly with a persisted splitter, and return the Terminal to 100% normal width whenever hidden or popped out.
- **Universal Link & Local Media Deck:** Paste any **YouTube** (`watch`, `youtu.be`, `shorts`, `live`, playlists), **Twitch** (channels & VODs), **Vimeo**, **Streamable**, **SoundCloud**, or direct `.mp4`/`.webm`/`.mp3` link — or drag-and-drop / right-click local media files in Explorer (**`📡 Play in Holodeck`** / **`+ Queue in Holodeck`**). Includes **`📋` Paste & Play**, **Up Next Queue** (with reorder), **☆ Saved Favorites**, **🕒 Recently Watched History**, **Loop (`↻`)**, **Speed (`0.5x`–`2x`)**, **Independent Volume/Mute (`🔊`)**, and a **`🌐` Direct Web** fallback toggle.
- **Curved CRT Monitor Mode:** Integrated recessed bezel with subtle radial SVG barrel-warp curvature, scanlines, specular glass sheen, and theme-accented phosphor glow (toggleable inside Holodeck or Settings).
- **Floating Pop-Out PiP (`⧉`) & Ghost Click-Through (`🔒`):** Pop the live video out without reloading into an always-on-top resizable window with an **Opacity Slider (`45%`–`100%`)** and **Click-Through Lock** for watching tutorials or streams over games/3D apps.
- **Background Playback & Multi-Source Media Pill:** Hiding Holodeck keeps audio playing smoothly in the background; the bottom Media Pill recognizes both **Holodeck (`📡`)** and **Windows System Media (`♫`)** with a 1-click source switcher (`⇄`) and **`⏹`** unload button. Also integrates directly with **⏱️ Routines**!

### 📂 Full Windows File Explorer Replacement (`List` | `Grid` | `Columns`)
- **Create, Rename, Undo & Live Auto-Refresh:** **`+ New ▾`** toolbar & empty-space context menu (`📁 New Folder`, `.txt`, `.md`, `.json`, `.ps1`, `.py`, `.html`, `Custom File...` with optional Forge open), **`F2`** ClearGlass Rename (stem selection, case-only renames, SQLite Color Tag & Folder Note migration), **`Ctrl+Z`** per-tab Undo, **`Shift+Delete`** Permanent Delete, and debounced live **`FileSystemWatcher`**.
- **Native Windows Clipboard Interop (`Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Ctrl+D`, `Ctrl+Shift+C`):** Full `FileDrop` + `Preferred DropEffect` bidirectional Cut/Copy/Paste with Windows Explorer, Desktop, VS Code, and browsers, dimmed cut visuals, Duplicate, and Copy as Path.
- **`Ctrl + Mouse Wheel` Smooth Zoom & HD Thumbnail Grid View:** Smoothly zoom List rows (`85%`–`150%`) and seamlessly transition up into **Thumbnail Grid View** (`82px`–`224px`) with async image thumbnails + crisp native **192×192 HD Windows Shell icons** (`IShellItemImageFactory`) for `.url` shortcuts, `.lnk`, `.exe`, `.afdesign`, videos, and folders (`Ctrl+0` resets zoom).
- **Built-In ZIP Archives, Sorting, Hidden Files & Quick Access:** Right-click **`📦 Compress to ZIP`**, **`📂 Extract Here`** / **`Extract to <Name>\`**, clickable `Name / Type / Size / Modified` column sorting (`▲` / `▼`), **`👁 Hidden`** (`Ctrl+H`), **`Open With...`**, **Pictures / Music / Videos / Recycle Bin** + SQLite **Pinned Quick Access**, and async Preview **Folder Size Calc**.
- **Power Navigation & Quick-Peek:** Clickable breadcrumb **`›`** subfolder dropdowns, **`%ENV%` & `~`** path bar expansion (`Ctrl+L` / `Alt+D`), type-ahead quick-jump, mouse `XButton1`/`XButton2` Back/Forward, middle-click folder tabs, **`Space` Quick-Peek**, and **`✦ Asset Pipeline`**.

### 🛸 Auto-Update Toast & One-Click Self-Updater
- Quiet opt-out check on launch (4s delayed, zero startup drag, zero offline nags) displaying a non-blocking **ClearGlass Update Toast** with live download progress bar, **`⬇ Download & Update`** (streams Inno Setup installer, upgrades cleanly in place preserving `%LOCALAPPDATA%\MothershipOmega`, and auto-relaunches), **`Skip`**, and **`Don't notify`** (configurable anytime in **⚙ Settings → About**).

### ✦ ClearGlass Cozy Alien Aesthetic & Desktop Polish
- **85% Unblurred ClearGlass** (`AllowsTransparency="True"`) with optional Acrylic / Mica / Solid backdrops, customizable behind-text PNG watermark (`Ω >_ Logo`, `✿ Gold Sakura`, `🛸 Paper Saucer`, or any PNG), and **5 live hot-reloading cosmic themes** (`bioluminescent-dusk`, `warm-cosmic`, `nebula-peach`, `starlight-mint`, `midnight-lavender`).
- **🌌 Wallpaper-Adaptive ClearGlass Theme:** Automatically samples your active Windows desktop wallpaper (`WM_SETTINGCHANGE` live-reactive!) to harmonize border glow and accents — with 1-click **Save Adapted as Theme**.
- **⊞ System-Wide Window Snap Zones (`Shift + Drag`):** Zero-idle-CPU native Win32 docking overlay across all monitors (6 layouts: `priority` 25/50/25, `halves`, `thirds`, `command` 62/38, `focus` 20/60/20, `quadrants` 2×2) with automatic Windows 11 DWM border compensation.
- **CozyGlass ConPTY Terminal:** Native Win32 `CreatePseudoConsole` + GPU-composited `xterm.js` with truecolor ANSI, per-character CRT phosphor bloom, tractor-beam **Paper Saucer** greeting (`saucer | copilot | sakura | minimal | off`), underline-free **clickable OSC 8 commands & links**, and multi-tab `PS 7` / `PS 5.1` / `Python` / `CMD` consoles.
- **Ambient Bioluminescent Starfield:** Automatically pauses to 0% GPU/CPU when a fullscreen game or video is active.

### 📂 Dual-Pane Explorer, Spacebar Quick-Peek & Asset Pipeline
- Tabbed, dual-pane & Miller Columns file explorer with SQLite color tags, folder notes, live filter, full Windows `FileDrop` drag-and-drop, and configurable **Startup Landing Pad** (`Desktop` default).
- **👁 Spacebar Quick-Peek:** Select any file in Explorer and press **`Space`** to pop a floating ClearGlass Inspector preview (`Space` / `Esc` closes, `↑`/`↓` steps live, 1-click promote to **Inspector** or **Forge**).
- **✦ Asset Pipeline Menu:** Right-click any folder to chain **Lexicon** (bulk filename translate) → **Inspector** (step through assets) → **Snooper** (audit heavy files).

### ⚒ Forge — Runnable Script, Config & Git Workbench
- VS Code–style workspace tree (full right-click file/folder operations & drag-in) + closeable multi-file tabs with cosmic dark pastel syntax highlighting and UTF-8 BOM / CRLF guardrails.
- **`Ctrl+P`** Fuzzy Quick-Open, **`Ctrl+F` / `Ctrl+H`** Find & Replace, and **`👁 Preview`** Live Split Markdown Preview.
- **Live Git Viewer:** Branch switcher, create branch, **`↓ Pull`**, **`↑ Push`**, **`⊟ Stash` / `⊞ Pop`**, unified diffs, commit history viewer, and quick stage/commit.
- **1-Click Run:** Execute scripts directly in PowerShell 7, Windows PowerShell 5.1, or Python.

### ✦ Command Bays (`✦ Bays ▾`)
| Bay | Capabilities | Real-World CLI / Aliases |
| :--- | :--- | :--- |
| ☆ **Journal** | Markdown & plain-text notebook (`%LOCALAPPDATA%\MothershipOmega\notes`), pins, instant search, & **Read Aloud** voice narration (`Ctrl+Space`) | `mship notes` / `mship journal` |
| 🔍 **Snooper** | Fast storage analyzer, relevance file search, & visual ASCII directory tree mapper (`├──`, `└──`) | `mship snooper` |
| 📡 **Sweeper** | Live network bandwidth & latency hologram charts, **🧹 Network Cache Cleanup** (DNS/IP/Winsock/ARP), & **🔌 Port & Localhost Radar** (listening TCP scanner + 1-click open/kill) | `mship visor` / `mship sweeper` / `mship net-clean` / `mship ports-ui` |
| ♫ **Audio Deck** | Native WASAPI master & mic volume, 1-click device switcher, per-app volume mixer, Cozy Profiles, **`Ctrl+Shift+M`** mic mute, & bottom-bar scroll-wheel Audio Pill | `mship audio` |
| 🖱️ **Jiggler** | Native Win32 `SetThreadExecutionState` wake-lock, 4 mouse trajectories (`subtle`, `zen`, `orbital`, `random`), Smart Activity Guard, & auto-hiding **`● Awake`** status pill | `mship jiggler` |
| 🔥 **Purge** | Windows Restart Manager (`rstrtmgr.dll`) lock scanner, OS-root safety guard, Robocopy mirror wipe, & Delete-on-Reboot | `mship purge` / `mship delete` |
| 🌐 **Lexicon** | Bulk file & folder name translator with Unicode script detection, 2-tier translation (Google + MyMemory fallback), smart pure-ASCII skip, dry-run inline editing, & 1-click Undo | `mship translate` / `mship lexicon` |
| 🧊 **Inspector** | Zero-dependency universal asset viewer: **3D** (FBX Binary & ASCII, OBJ, STL, glTF/GLB, PLY with Blender-style `MMB`/`Shift+MMB`/`Ctrl+MMB` & Numpad `1/3/7/0`), **Image/Texture** (RGBA channels, `Ctrl+Scroll` zoom, pixel eyedropper), **Fonts** (SFNT/WOFF waterfall & glyph grid), **Audio** (WAV waveform player), **CSV/ZIP/Code/Hex**, resizable Telemetry splitter, & `Ctrl+W` Close | `mship viewer [file]` / `mship inspector [file]` |
| 📸 **Snapshot & 🎨 Color Lab** | Multi-monitor **Region Snip**, Full Screen & 3s Delay capture with vector annotations (Arrow, Box, Highlight, Redact), **💧 Desktop Pixel Eyedropper** (9×9 magnified loupe), 6-color palette extractor with WCAG AA/AAA contrast, & **1-Click ClearGlass Theme Generator** | `mship capture` / `mship color` / `mship eyedropper` |
| ⏱️ **Routines** | 1-click **Workspace Scenes** chaining Theme, Audio Profile, Explorer/Forge folders, Jiggler, Focus Timer, & apps/URLs | `mship routines` / `mship scenes` |
| 📊 **Impact Map** | Live CPU & RAM process-tree treemap | `mship deck` |

### ⚡ Ultra-Fast Productivity, Cosmic Start & Hybrid Sideloadable Widgets
- **`Alt+Space` Zero-Lag Smart Launcher (`~0.5ms`/keystroke):** In-RAM cached search across installed apps, Bays, docked workspaces, Journal notes, Routines, pinned clipboard snippets, audio devices, & local files — plus inline **Calculator** (`= (1920*1080)/16`), **Color Swatch Converter** (`#5ED6C6`, `rgb(...)`), **Unit Converter** (`4.2 gb to mb`, `72 f to c`, `1080 px to rem`), and **Quick Shell Runner** (`> ipconfig /flushdns`).
- **❖ Cosmic Start Pill:** Top-bar **`❖ Apps`** launcher + optional floating desktop launch & volume pill with Pinned Programs, Recently Launched, and instant A–Z search.
- **`Ctrl+Shift+V` Cosmic Clipboard & Snippet Vault:** Native `WM_CLIPBOARDUPDATE` listener, SQLite deduplicated history, privacy pause, permanent **☆ Pinned Snippets**, and 1-click paste to Terminal or Forge.
- **🧩 Built-In & Hybrid Sideloadable Desktop Widgets:**
  - Built-in clickthrough **Orbital Telemetry HUD** and **🌱 Orbital Focus Terrarium** Pomodoro widget (surviving `Win+D`).
  - **Sideloadable Custom Widgets (`widgets/custom/<slug>/`):** Supports both **`"kind": "web"`** (transparent HTML/CSS/JS with live `--mship-*` theme CSS tokens & `mship-telemetry` events) and **`"kind": "script"`** (ultra-lightweight native WPF cards powered by PowerShell/Python) with live **Forge** hot-reload. Ships with two starter examples (`saucer-companion` & `quick-vitals`) and [widgets/custom/README.md](widgets/custom/README.md).
- **Shipping & Ecosystem Polish:** First-Run **3-Step Cozy Onboarding Wizard**, portable **`.mship-profile.zip`** Export/Import backup & sync, **Quiet GitHub Update Checker**, and user-level `%LOCALAPPDATA%\MothershipOmega\modules\` CLI drop-ins.

---

## Quick Start

### Install on Windows (End Users)
1. Download **`MothershipOmega-Setup-v1.5.0.exe`** (Windows Setup Wizard) or **`MothershipOmega-v1.5.0-win-x64-Portable.zip`** from GitHub Releases.
2. Installed binaries live in `%LOCALAPPDATA%\Programs\MothershipOmega\`; all personal themes, Journal notes, sideloaded widgets, CLI modules, and settings live safely in **`%LOCALAPPDATA%\MothershipOmega\`** and survive upgrades.

### Build, Run, Package & Clean Reset (Developers)
```bat
build.bat                       :: Builds optimized Release binary (.NET 10 LTS, 18 projects)
run.bat                         :: Launches MothershipCommandDeck.exe (auto-builds if missing)
package.bat                     :: Builds Setup Wizard (dist\MothershipOmega-Setup-v1.5.0.exe) + Portable ZIP
installer\clean-uninstall.bat   :: Dev-safe clean uninstall & fresh-install reset (never touches dev repo)
```

### CLI Flags (Single-Instance Aware)
```bat
run.bat --start                 :: Open Cosmic Start Menu (All Programs & Pinned Apps)
run.bat --launcher              :: Summon Alt+Space Smart Fuzzy Launcher
run.bat --clipboard             :: Summon Cosmic Clipboard & Snippet Vault
run.bat --journal               :: Open Journal Bay (or --notes)
run.bat --snooper               :: Open Snooper Bay
run.bat --sweeper               :: Open Sweeper Bay (or --visor / --net-clean / --ports)
run.bat --audio                 :: Open Audio Deck Bay
run.bat --jiggler               :: Open Jiggler Bay
run.bat --purge                 :: Open Purge (Force Deleter) Bay
run.bat --lexicon               :: Open Lexicon (Bulk Filename Translator) Bay (or --translate)
run.bat --inspector [file]      :: Open Inspector Bay (or --viewer [file])
run.bat --capture               :: Open Snapshot Studio (or --color / --eyedropper)
run.bat --routines              :: Open Routines (Workspace Scenes) Bay
run.bat --forge                 :: Open Forge IDE workspace
run.bat --settings              :: Open Settings Studio
run.bat --onboarding            :: Preview First-Run 3-Step Welcome Guide
run.bat --smoke-test            :: Run headless self-diagnostics & write smoke-test-report.txt
```

---

## Repository Layout

```text
MØTHERSHIP Ω/
├── Mothership.sln              # 18-project .NET 10 LTS solution
├── src/                        # Native C# / WPF Command Deck & Command Bays
│   ├── Mothership.App          # MainWindow, CozyGlass Terminal, Quick-Peek, Smart Launcher, Routines, Onboarding, Settings
│   ├── Mothership.Core         # SQLite DB, Themes, Routines, Ship Profiles, Update Checker, Paths
│   ├── Mothership.Explorer     # Dual-Pane & Miller Explorer, Spacebar Quick-Peek, Asset Pipeline, Drag & Drop
│   ├── Mothership.Editor       # Forge IDE (AvalonEdit, Git, Quick-Open, Find/Replace, MD Preview)
│   ├── Mothership.Notes        # Journal Bay + Talking Notes TTS
│   ├── Mothership.Snooper      # Snooper Bay (Storage, Search, ASCII Tree)
│   ├── Mothership.Visor        # Sweeper Bay (Network Hologram, Net Cleanup, Port & Localhost Radar)
│   ├── Mothership.Audio        # Native WASAPI Audio Deck (Master, Mic, Switcher, Per-App Mixer)
│   ├── Mothership.Jiggler      # Jiggler Bay (Win32 Wake-Lock, 4 Trajectories, Smart Activity Guard)
│   ├── Mothership.Maintenance  # Purge Bay (Restart Manager Lock Scanner, Robocopy Wipe, Reboot Erase)
│   ├── Mothership.Translator   # Lexicon Bay (Bulk Filename Translator with 429 Fallback, Preview & Undo)
│   ├── Mothership.Viewer       # Inspector Bay (3D FBX/OBJ/STL/GLB/PLY, RGBA, SFNT Font, WAV, CSV/ZIP/Hex)
│   ├── Mothership.Capture      # Snapshot & Color Lab Bay (Region Snip, Annotate, Desktop Eyedropper, Theme Forge)
│   ├── Mothership.Telemetry    # CPU/RAM/Disk & Process Impact Map
│   ├── Mothership.Widgets      # Telemetry HUD, Focus Terrarium, Hybrid Sideloaded Widgets & Snap Zones Overlay
│   ├── Mothership.PowerShell   # Dual PS 7 in-proc + PS 5.1 worker & ConPTY session
│   ├── Mothership.Search       # Zero-lag fuzzy search, SmartQueryEvaluator & local file indexer
│   └── Mothership.Win32        # Hotkeys, DWM glass, SMTC/Clipboard hooks, Snap Zones Hook, Monitor docking
├── core/ & modules/            # PowerShell 7 & 5.1 smart prompt + 8 everyday CLI modules (+ AppData user modules)
├── themes/                     # 5 hot-reloading JSON ClearGlass themes
├── widgets/custom/             # Sideloadable Hybrid Custom Widget examples (saucer-companion, quick-vitals) & README
├── assets/                     # Ω >_, Gold Sakura, & Paper Saucer artwork
├── bootstrap.ps1               # PowerShell profile entry point
├── build.bat / run.bat         # Release build & launch scripts
├── package.bat                 # Self-contained Setup Wizard .exe + Portable .zip packager
└── installer/                  # Inno Setup 6 wizard script, mship CLI shim, & dev-safe CleanUninstall.ps1
```

---

## Studio & Creator

<table>
  <tr>
    <td align="center" width="220">
      <a href="https://papersaucer.com">
        <img src="assets/paper-saucer-logo.png" alt="Paper Saucer Softworks" width="110" /><br />
        <strong>Paper Saucer Softworks</strong>
      </a><br />
      <sub>A division of Cassiopeia Studios</sub>
    </td>
    <td align="center" width="220">
      <a href="https://melodyhsong.com">
        <img src="assets/gold-sakura.png" alt="Gold Sakura — Melody H. Song" width="84" /><br />
        <strong>Melody H. Song</strong>
      </a><br />
      <a href="https://melodyhsong.com">melodyhsong.com</a> · <a href="https://github.com/melodyhsong">GitHub</a>
    </td>
  </tr>
</table>

---

## License & Copyright

© 2026 Paper Saucer Softworks, a division of Cassiopeia Studios. All rights reserved.

- **Source Code:** Licensed under the [MIT License](LICENSE).
- **Website, Branding & Assets:** © 2026 Paper Saucer Softworks, a division of Cassiopeia Studios. All rights reserved. The name, logos, and proprietary assets are not covered by the MIT License and may not be redistributed or used to represent derivative forks without permission.
