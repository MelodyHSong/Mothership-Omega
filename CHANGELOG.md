# Changelog — Møthership Ω

All notable changes to **Møthership Ω** by **Paper Saucer Softworks** (a division of Cassiopeia Studios).

---

## [1.5.0] — 2026-12-30

### Added — 📡 Holodeck (VRChat-Style Link Video Player & Floating PiP)
- **Toggleable Terminal Dock & Floating Pop-Out PiP (`⧉` / `⤓`):** Toggle Holodeck cleanly beside your Terminal with a resizable, persisted splitter; popping out reparents the live player with zero reload into an always-on-top floating window while immediately restoring the Terminal to full width.
- **Universal Link & Local Media Engine (`HolodeckUrlResolver` + `Assets/holodeck/player.html`):** Supports YouTube (`watch`, `youtu.be`, `shorts`, `live`, playlists via IFrame API), Twitch (channels & VODs), Vimeo, Streamable, SoundCloud, direct media streams, and drag-and-drop / Explorer right-click local files (`📡 Play in Holodeck`, `+ Queue in Holodeck`), plus a 1-click **`🌐` Direct Web** fallback mode.
- **Curved CRT Monitor Screen Effect:** Recessed dark bezel (zero edge/corner clipping) with pre-baked radial SVG `feDisplacementMap` barrel warp, scanlines, glass sheen, and theme-accented glow (toggleable inside Holodeck or Settings Studio).
- **VRChat-Style Queue, Favorites, History & Independent Controls:** **`📋` Paste & Play**, **Up Next Queue** (with `↑`/`↓` reorder), **☆ Saved Favorites**, **🕒 Recently Watched (last 15)**, crisp **`↻` Loop**, **Speed (`0.5x`–`2x`)**, and independent **Volume / Mute (`🔊`, scroll-wheel ±5%)**.
- **Pop-Out PiP Opacity (`45%`–`100%`) & Click-Through Lock (`🔒 Pass`):** Watch tutorials or streams transparently over games or 3D apps, with 1-click **`🔓 Unlock PiP`** back on the Command Deck.
- **Background Playback, Multi-Source Media Pill & Routines:** Hiding Holodeck continues audio seamlessly in the background; the bottom Media Pill detects both **Holodeck (`📡`)** and **Windows System Media (`♫`)** with a `⇄` source switcher and **`⏹`** unload button. **⏱️ Routines** scenes can now auto-launch a Holodeck link too!

---

## [1.4.1] — 2026-12-29

### Polish
- Trimmed redundant "ClearGlass" phrasing from UI tooltips, checkboxes, onboarding copy, and Settings descriptions for cleaner, crisper copy.
- Renamed `Invoke-MshipForge` parameter `$Profile` → `$Tier` (with `[Alias("Profile")]`) to eliminate PSScriptAnalyzer's automatic-variable warning.

---

## [1.4.0] — 2026-12-29

### Added — Full Windows File Explorer Replacement (`Mothership.Explorer`)
- **Create New Folders & Files (`+ New ▾` / `Ctrl+Shift+N`):** Toolbar dropdown and empty-space context menu for Folders, `.txt`, `.md`, `.json`, `.ps1` (UTF-8 BOM), `.py`, `.html`, and Custom Files with collision-safe naming and optional **Open in Forge**.
- **Fast Rename (`F2`), Undo (`Ctrl+Z`), Permanent Delete (`Shift+Delete`) & Live Auto-Refresh:** ClearGlass `ExplorerPromptDialog` (stem pre-selection, case-only renames, SQLite Color Tag & Folder Note migration), per-tab Undo stack (Create, Rename, Move, Copy), destructive Permanent Delete confirmation, and debounced `FileSystemWatcher`.
- **Native Windows Clipboard Interop (`Ctrl+C` / `Ctrl+X` / `Ctrl+V` / `Ctrl+D` / `Ctrl+Shift+C`):** Full `FileDrop` + `Preferred DropEffect` bidirectional Cut/Copy/Paste with Windows Explorer, Desktop, and external apps, dimmed cut items (`Esc` to cancel), Duplicate, Paste into Folder, and Copy as Path.
- **`Ctrl + Mouse Wheel` Smooth Zoom & HD Thumbnail Grid View (`List` | `Grid` | `Columns`):** Smooth List zoom (`85%`–`150%`) seamlessly transitioning into Thumbnail Grid View (`82px`–`224px`), `Ctrl+0` reset, async image thumbnails, and native **192×192 HD Windows Shell icons** (`IShellItemImageFactory`) with unique per-file `.url`/`.lnk`/`.exe`/custom-folder icon caching.
- **Built-In ZIP Archives, Clickable Column Sorting, Hidden Toggle & Quick Access:** Right-click `📦 Compress to ZIP`, `📂 Extract Here` / `Extract to <Name>\` (with zip-slip guard), clickable `Name / Type / Size / Modified` sorting (`▲` / `▼`), `👁 Hidden` (`Ctrl+H`), `Open With...`, Pictures/Music/Videos/Recycle Bin + SQLite Pinned Quick Access, and async Preview **Folder Size Calc**.
- **Power Navigation & Ergonomics:** Clickable breadcrumb `›` subfolder dropdowns, `%ENV%` & `~` path bar expansion (`Ctrl+L` / `Alt+D`), type-ahead quick-jump, mouse `XButton1`/`XButton2` Back/Forward, middle-click folder tabs, `Alt+Left`/`Alt+Right`/`Alt+Up`/`Alt+Enter`/`Ctrl+A`/`Ctrl+W`/`Ctrl+Tab`, and live selection count & size footer.

### Added — Auto-Update Toast & One-Click Self-Updater
- Quiet opt-out GitHub Releases check on launch (4s delayed, zero startup drag, zero offline nags) with a ClearGlass bottom-right **Update Toast** (`⬇ Download & Update`, `Notes`, `Skip`, `Don't notify`).
- Streaming `.exe` installer download with live progress bar + Cancel, atomic rename, seamless silent Inno Setup upgrade + auto-relaunch on installed builds, and Settings Studio launch-check toggle.

### Added — Open-Source Public Repository Readiness
- Added `CONTRIBUTING.md` and `SECURITY.md`, hardened `.gitignore`, generalized `modules/forge/forge.psm1` to use `$env:MOTHERSHIP_FORGE_TEMPLATE_DIR`, and sanitized repository history for public release.

---

## [1.3.0] — 2026-12-20

### Added — Cross-Bay Synergy ("One Brain")
- **👁 Spacebar Quick-Peek (`QuickLookWindow`):** Press `Space` on any file in Explorer for a floating ClearGlass Inspector preview (`Space`/`Esc` closes, `↑`/`↓` steps live, 1-click promote to Inspector or Forge).
- **⚡ Smart Inline `Alt+Space` Launcher (`SmartQueryEvaluator`):**
  - Live recursive-descent **Calculator** (`= (1920*1080)/16`, `sqrt(144) + 2^8`, `0xFF + 1`).
  - Live **Color Converter + Swatch** (`#5ED6C6`, `rgb(94, 214, 198)` → HEX, RGB, HSL).
  - Live **Unit Converter** (Data `GB/MB/KB`, Length, Mass, Temperature `F/C/K`, CSS `px/rem/pt`, Time).
  - Instant **Shell Command Runner** (`> ipconfig /flushdns`).
- **✦ Batch Asset Pipeline Context Menu:** Folder right-click submenu chaining **Lexicon → Inspector → Snooper**.

### Added — Command Bays Expansion (7 New/Upgraded Bays)
- **🖱️ Jiggler:** Native Win32 `SetThreadExecutionState` wake-lock, Smart Activity Guard (`GetLastInputInfo`), 4 mouse trajectories (`subtle`, `zen`, `orbital`, `random`), tray toggle, and auto-hiding **`● Awake`** status bar pill.
- **🔥 Purge (Force Deleter):** Native Windows Restart Manager (`rstrtmgr.dll`) lock scanner, strict OS/drive-root safety guard, attribute strip, Robocopy mirror wipe, Delete-on-Reboot, and Explorer right-click **`🔥 Force Unlock & Delete...`**.
- **🧹 Network Cache Cleanup & 🔌 Port Radar (inside Sweeper):** Collapsible Network Cleanup drawer (`DNS`, `IP`, `Winsock`, `TCP/IP`, `ARP` + `net-clean` CLI) and native `GetExtendedTcpTable` **Port & Localhost Radar** with clickable `http://localhost:PORT` and 1-click Kill Process.
- **🌐 Lexicon (Bulk Filename Translator):** Native Unicode script detection, 2-tier resilient translation (Google with 10-min HTTP 429 circuit-breaker + automatic MyMemory fallback), smart pure-ASCII skip, dry-run inline preview editor, and 1-click Undo Last Batch.
- **🧊 Inspector (Universal Asset Studio):** Pure C# zero-dependency parsers for **3D** (Kaydara FBX Binary 6.x/7.5+ & ASCII, OBJ, STL, glTF/GLB, PLY) with Blender-style `MMB` / `Shift+MMB` / `Ctrl+MMB` & Numpad `1/3/7/0` controls, **Image/Texture** RGBA channel isolation + `Ctrl+Scroll` zoom + pixel eyedropper, **SFNT/WOFF Font Studio**, **WAV Waveform Player**, **CSV/ZIP/Code/Hex**, resizable Telemetry splitter, and `✕ Close` (`Ctrl+W`).
- **📸 Snapshot & 🎨 Color Lab:** Multi-monitor **Region Snip**, Full Screen & 3s Delay capture with vector annotations (Arrow, Box, Highlight, Redact), **💧 Desktop Pixel Eyedropper** (9×9 magnified loupe), 6-color harmony palette extractor with WCAG AA/AAA contrast, and **1-Click ClearGlass Theme Generator**.
- **⏱️ Routines (Workspace Scenes):** Customizable 1-click workspace scenes chaining Theme, Audio Profile, Explorer/Forge folders, Jiggler, Orbital Focus timer, and custom apps/URLs.

### Added — Cozy Desktop Polish, Sideloadable Widgets & Ecosystem
- **🌌 Wallpaper-Adaptive ClearGlass Theme:** Harmonizes ClearGlass accents & borders with your active Windows wallpaper (auto-updates on `WM_SETTINGCHANGE`).
- **⊞ System-Wide Window Snap Zones (`Shift + Drag`):** Zero-idle-CPU native Win32 `SetWinEventHook` docking zones across all monitors (6 layouts + DWM invisible-border compensation + 3s preview).
- **🧩 Hybrid Sideloadable Custom Widgets (`widgets/custom/`):** Drop-in `"kind": "web"` (transparent HTML/CSS/JS with live `--mship-*` CSS tokens & `mship-telemetry` events) and `"kind": "script"` (ultra-lightweight native WPF cards powered by `.ps1`/`.py`), bundled with `saucer-companion`, `quick-vitals`, and `widgets/custom/README.md`, live Forge hot-reload, and Settings Studio manager.
- **✨ First-Run 3-Step Cozy Onboarding Wizard**, **📦 `.mship-profile.zip` Export/Import** (themes, widgets, custom widgets, watermarks, routines, audio profiles, sidebar), **📡 Quiet GitHub Update Checker**, **📂 Open User Data Folder** button, user-level `%LOCALAPPDATA%\MothershipOmega\modules\` CLI auto-loading, and dev-safe `installer/CleanUninstall.ps1`.

### Changed & Performance
- **1-Word Command Bay Names:** Dropped the "Stellar" prefix across the UI (`Journal`, `Snooper`, `Sweeper`, `Jiggler`, `Inspector`, `Purge`, `Lexicon`) while preserving all real-world CLI commands and Launcher keywords.
- **`Alt+Space` Zero-Lag Fix (`~0.51ms`/keystroke):** Moved catalog construction (WASAPI audio, disk notes, SQLite) off the per-keystroke UI hot path into an in-RAM snapshot cache with debounced async file search and decoupled shadow rendering.
- **Journal Vault Isolation:** Defaults cleanly to `%LOCALAPPDATA%\MothershipOmega\notes` and seeds `Journal_Guide.md` with controls & keyboard shortcuts.

---

## [1.1.3] — 2026-12-20
- Tractor-beam **Paper Saucer** startup greeting (`saucer | copilot | sakura | minimal | off`), dynamic `$env:USERNAME`, and underline-free clickable **OSC 8** terminal links.
- Startup Landing Pad (`Desktop` default), de-duplicated live bottom clock, clean fresh-install factory defaults, and polished EULA.
- Fixed PowerShell 5.1 BOM/em-dash parsing across all modules, Cosmic Start Menu mouse-wheel scrolling over the app list, built-in watermark preset packaging, and installed-mode `mship deck` lookup.

---

## [1.1.0] — 2026-12-19
- Native WASAPI **Audio Deck**, **Cosmic Start Pill** & floating desktop launcher, concrete **Inno Setup 6** Windows Installer & Portable ZIP packager, and Paper Saucer Softworks / Gold Sakura branding.
