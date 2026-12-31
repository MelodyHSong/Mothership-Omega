# Architecture & Build Guide

[← Customization & Widgets](Customization-and-Widgets.md) · [Ship's Manual](Home.md)

---

## Solution Map (18 `.NET 10` Projects)

```text
Mothership.sln
├── src/
│   ├── Mothership.App          # MainWindow, CozyGlass Terminal, Holodeck, Prism, Glyphs, Launcher, Routines, Settings, Onboarding
│   ├── Mothership.Core         # SQLite DB, Themes, Routines, Ship Profiles, Auto-Updater, Paths
│   ├── Mothership.Explorer     # List/Grid/Columns Explorer, Batch Renamer, Checksums, ZIP, Undo, Quick-Peek
│   ├── Mothership.Editor       # Forge IDE (AvalonEdit, Live Git, Quick-Open, Find/Replace, Markdown Preview)
│   ├── Mothership.Notes        # Journal Bay + Talking Notes TTS
│   ├── Mothership.Snooper      # Storage Analyzer, Relevance Search & ASCII Tree Mapper
│   ├── Mothership.Visor        # Sweeper Bay (Network Telemetry, Cache Cleanup, Port Radar)
│   ├── Mothership.Audio        # Native WASAPI Audio Deck (Master, Mic, Switcher, Per-App Mixer)
│   ├── Mothership.Jiggler      # Wake-Lock, Mouse Trajectories & Activity Guard
│   ├── Mothership.Maintenance  # Purge Bay (Restart Manager Lock Scanner, Robocopy Wipe, Reboot Erase)
│   ├── Mothership.Translator   # Lexicon Bulk Filename Translator & Undo
│   ├── Mothership.Viewer       # Inspector Workstation (3D, RGBA, Docs/MD/HTML/PDF/RTF, Fonts, WAV, CSV/ZIP/Hex)
│   ├── Mothership.Capture      # Snapshot Studio, Color Lab & Alchemy Image Batch Lab
│   ├── Mothership.Telemetry    # CPU/RAM/Disk metrics & Process Impact Map
│   ├── Mothership.Widgets      # Telemetry HUD, Focus Terrarium, Sideloaded Widgets & Snap Zones Overlay
│   ├── Mothership.PowerShell   # Dual PS 7 (in-proc) + PS 5.1 (worker) router & Win32 ConPTY session
│   ├── Mothership.Search       # In-memory fuzzy matcher, inline SmartQueryEvaluator & file indexer
│   └── Mothership.Win32        # Global hotkeys, DWM glass, SMTC, Clipboard listener, Snap Zones hook, Monitors
├── core/ & modules/            # PowerShell 7 & 5.1 prompt engine and built-in CLI modules
├── themes/                     # Hot-reloading JSON theme definitions
├── widgets/custom/             # Starter sideloaded widget examples
└── installer/                  # Inno Setup 6 script, mship CLI shim & CleanUninstall.ps1
```

---

## Runtimes & Design Principles

- **UI Shell:** Native WPF on `.NET 10` (`net10.0-windows10.0.19041.0`) with hardware-composited WebView2 hosts sharing one data directory (`%LOCALAPPDATA%\MothershipOmega\WebView2Data`).
- **Dual PowerShell Router:** Runs PowerShell 7 in-process via the SDK and dispatches legacy Windows PowerShell 5.1 commands to a dedicated worker process.
- **On-Demand Python:** Invoked only when a Python tool, module, or script widget runs.
- **Zero-Idle Overhead:** Timers, starfield rendering, and hooks stay quiet when hidden or minimized.

---

## Building, Testing & Packaging

```powershell
# 1. Clean Release build (target: 0 warnings, 0 errors)
dotnet build Mothership.sln -c Release --nologo

# 2. Run headless smoke tests (writes %LOCALAPPDATA%\MothershipOmega\smoke-test-report.txt)
.\src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe --smoke-test

# 3. Package Setup .exe + Portable .zip into dist\ (requires Inno Setup 6)
.\package.bat
```

### What `--smoke-test` Verifies
SQLite, themes, monitors, installed apps, PS 7 + PS 5.1 + Python runtimes, native ConPTY, file search, `Alt+Space` latency & inline queries, Explorer (create/rename/tag migration/undo/clipboard/ZIP/sort/hidden/env paths/batch rename/SHA-256 & MD5), Forge Git/Markdown, Clipboard Vault, WASAPI Audio, Jiggler, Purge, Lexicon, Inspector (3D/CSV/ZIP/Hex/Markdown/DOCX), Snapshot/Color Lab, Alchemy (resize/JPG/ICO), Prism (AES-256-GCM/GZip/JSON/HTML/SQL), Glyphs (catalog/kaomoji/ASCII/Unicode blocks/text styler), Snap Zones, Wallpaper tinting, Ship Profiles, Auto-Updater JSON parser, and Holodeck URL resolver.
