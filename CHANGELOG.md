# Changelog — Møthership Ω

All notable changes to **Møthership Ω** by **Paper Saucer Softworks** (a division of Cassiopeia Studios).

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
