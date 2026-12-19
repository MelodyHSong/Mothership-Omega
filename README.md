# `Ω >_` Møthership Ω — v1.0 ☆

> A native `.NET 10 LTS` **ClearGlass** cozy-alien Command Deck, multi-pane file explorer, GPU CRT-bloom ConPTY terminal, runnable Forge IDE, Stellar Suite bays, desktop widgets, and PowerShell 7 / 5.1 development workbench.

---

## ☆ Highlights (v1.0)

### ✦ ClearGlass Cozy Alien Aesthetic
- **85% Unblurred ClearGlass** (`AllowsTransparency="True"`) with optional Acrylic / Mica / Solid backdrops, customizable behind-text PNG watermark, and **5 live hot-reloading cosmic themes** (`bioluminescent-dusk`, `warm-cosmic`, `nebula-peach`, `starlight-mint`, `midnight-lavender`).
- **Ambient Bioluminescent Starfield** that automatically pauses to 0% GPU/CPU when a fullscreen game or video is active on Monitor 1.
- **CozyGlass ConPTY Terminal:** Native Win32 `CreatePseudoConsole` + GPU-composited `xterm.js` with truecolor ANSI, per-character CRT phosphor bloom, strictly contained scanlines, and multi-tab `PS 7` / `PS 5.1` / `Python` / `CMD` consoles.

### 📂 Dual-Pane Explorer & Drag-and-Drop
- Tabbed, dual-pane & Miller Columns file explorer with SQLite color tags, folder notes, live filter, file preview, and full Windows `FileDrop` drag-and-drop (Move / `Ctrl`-Copy across subfolders, favorites, breadcrumbs, dual panes, and external apps).

### ⚒ Forge — Runnable Script, Config & Git Workbench
- VS Code–style workspace tree (with full right-click file/folder operations & drag-in) + closeable multi-file tabs with cosmic dark pastel syntax highlighting and UTF-8 BOM / CRLF guardrails.
- **`Ctrl+P`** Fuzzy Quick-Open, **`Ctrl+F` / `Ctrl+H`** Find & Replace, and **`👁 Preview`** Live Split Markdown Preview.
- **Live Git Viewer:** Branch switcher, create branch, **`↓ Pull`**, **`↑ Push`**, **`⊟ Stash` / `⊞ Pop`**, color-coded unified diffs, commit history patch viewer, and quick stage/commit.
- **1-Click Run:** Execute scripts directly in PowerShell 7, Windows PowerShell 5.1, or Python.

### ✦ Integrated Stellar Bays (`✦ Bays ▾`)
- **☆ Stellar Notes:** Shares `..\StellarNotes\notes` & `.stellar_metadata.json`, with pinned notes, live search, and native Talking Notes audio (`System.Speech`).
- **🔍 Stellar Snooper:** Fast storage analyzer, relevance file searcher, and visual ASCII directory tree mapper (`├──`, `└──`).
- **📡 Stellar Visor:** Live network bandwidth & latency hologram charts + alien co-pilot lore (`..\StellarVisor\data.json`).
- **📊 Impact Map:** Live CPU & RAM process-tree treemap.

### ⚡ Everyday Productivity & Widgets
- **`Alt+Space` Global Fuzzy Launcher:** Searches installed Windows apps, docked workspaces, tools, themes, Stellar Notes, pinned clipboard snippets, and local files.
- **`Ctrl+Shift+V` Cosmic Clipboard & Snippet Vault:** Native Win32 `WM_CLIPBOARDUPDATE` listener, SQLite deduplicated history, privacy pause mode, permanent **☆ Pinned Snippets**, and 1-click paste directly to active Terminal or Forge.
- **Now-Playing Media Mini-Pill:** Native Windows SMTC integration (zero API keys — Spotify, YouTube, VLC, browser audio).
- **Native Desktop Widgets:** Clickthrough **Orbital Telemetry HUD** (Time, CPU, RAM, Disk, Network & Alien Mood) and **🌱 Orbital Focus Terrarium** (Pomodoro countdown with evolving cosmic sprout), both surviving `Win+D`.
- **Workspace Session Restore:** Automatically restores Explorer tabs, dual-pane mode, Forge workspace + open tabs, and active Bay on restart.

---

## Quick Start

### Build & Run
```bat
build.bat          :: Builds optimized Release v1.0 binary (.NET 10 LTS)
run.bat            :: Launches MothershipCommandDeck.exe (auto-builds if missing)
```

### CLI Flags (Single-Instance Aware)
```bat
run.bat --notes        :: Jump directly to Stellar Notes Bay
run.bat --snooper      :: Jump directly to Stellar Snooper Bay
run.bat --visor        :: Jump directly to Stellar Visor Bay
run.bat --forge        :: Open Forge IDE workspace
run.bat --clipboard    :: Summon Cosmic Clipboard & Snippet Vault
run.bat --launcher     :: Summon Alt+Space Fuzzy Launcher
```

### Windows Integration (`install.bat` / `uninstall.bat`)
```bat
install.bat            :: Installs WT profile, 4 schemes, Explorer context menu, shortcuts & mship PATH shims
uninstall.bat          :: Cleanly removes all Windows integrations
```

---

## Repository Layout

```text
MØTHERSHIP Ω/
├── Mothership.sln              # 12-project .NET 10 LTS solution
├── src/                        # Native C# / WPF Command Deck & Stellar Bays
│   ├── Mothership.App          # MainWindow, CozyGlass Terminal, Launcher, Clipboard Vault, Settings
│   ├── Mothership.Core         # SQLite DB, Themes, Session Restore, Customization
│   ├── Mothership.Explorer     # Dual-Pane & Miller Explorer + Drag & Drop
│   ├── Mothership.Editor       # Forge IDE (AvalonEdit, Git, Quick-Open, Find/Replace, MD Preview)
│   ├── Mothership.Notes        # Stellar Notes Bay + Talking Notes TTS
│   ├── Mothership.Snooper      # Stellar Snooper Bay (Storage, Search, ASCII Tree)
│   ├── Mothership.Visor        # Stellar Visor Bay (Network Hologram & Alien Co-Pilot)
│   ├── Mothership.Telemetry    # CPU/RAM/Disk & Process Impact Map
│   ├── Mothership.Widgets      # Orbital Telemetry HUD & Focus Terrarium Desktop Widgets
│   ├── Mothership.PowerShell   # Dual PS 7 in-proc + PS 5.1 worker & ConPTY session
│   ├── Mothership.Search       # Instant fuzzy & local file indexer
│   └── Mothership.Win32        # Hotkeys, DWM glass, SMTC/Clipboard hooks, Monitor docking
├── core/ & modules/            # PowerShell 7 & 5.1 smart prompt + 8 everyday CLI modules
├── themes/                     # 5 hot-reloading JSON themes
├── widgets/                    # Desktop widget JSON configs
├── assets/                     # Ω >_ icons & artwork
├── bootstrap.ps1               # PowerShell profile entry point
├── build.bat / run.bat         # Release v1.0 build & launch scripts
├── install.bat / uninstall.bat # Windows integration installer/uninstaller
└── setup_integration.py        # Windows Terminal, Explorer menu, shortcuts & PATH shim manager
```

> **Note:** The earlier Python/Tkinter v2 prototype is archived on git tag `v0.2-python-prototype` and backed up outside this repository.

---

## License

MIT License — Copyright (c) 2026 Melody H. Song / Cassiopeia Studios.
