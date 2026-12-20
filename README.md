# `Ω >_` Møthership Ω — v1.1 ☆

> A native `.NET 10 LTS` **ClearGlass** cozy-alien Command Deck, multi-pane file explorer, GPU CRT-bloom ConPTY terminal, runnable Forge IDE, Stellar Suite bays, native Audio Deck, Cosmic Start Pill, desktop widgets, and Windows Setup Installer.

---

## ☆ Highlights (v1.1)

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
- **♫ Audio Deck:** Native Windows Core Audio (WASAPI) controller — master & mic volume, 1-click output/input device switching, per-app volume mixer (Spotify, Steam, Chrome, Discord, games), Cozy Audio Profiles, global **`Ctrl+Shift+M`** mic mute, and a compact bottom-bar `🔊` Audio Pill (scroll-wheel volume + Quick-Mixer flyout).
- **📊 Impact Map:** Live CPU & RAM process-tree treemap.

### ❖ Cosmic Start Pill ("Start Menu" Program Launcher)
- Dedicated **`❖ Apps`** pill in the Command Deck top bar **and** an optional draggable **Floating Desktop Launch Pill** (`❖ Apps • 🔊 53%`) so you can launch programs and adjust volume even while the Deck is minimized.
- ClearGlass Start Menu flyout with **☆ Pinned Programs** tile grid (real native Windows icons via `IShellItemImageFactory`), **🕒 Recently Launched** apps, instant search over all installed Win32 & Store apps, and Quick System Footer (`Settings`, `Home`, `Clipboard`, `Audio`, `Lock PC`).

### ⚡ Everyday Productivity & Widgets
- **`Alt+Space` Global Fuzzy Launcher:** Searches installed Windows apps, docked workspaces, tools, themes, Stellar Notes, pinned clipboard snippets, and local files.
- **`Ctrl+Shift+V` Cosmic Clipboard & Snippet Vault:** Native Win32 `WM_CLIPBOARDUPDATE` listener, SQLite deduplicated history, privacy pause mode, permanent **☆ Pinned Snippets**, and 1-click paste directly to active Terminal or Forge.
- **Now-Playing Media Mini-Pill:** Native Windows SMTC integration (zero API keys — Spotify, YouTube, VLC, browser audio).
- **Native Desktop Widgets:** Clickthrough **Orbital Telemetry HUD** (Time, CPU, RAM, Disk, Network & Alien Mood) and **🌱 Orbital Focus Terrarium** (Pomodoro countdown with evolving cosmic sprout), both surviving `Win+D`.
- **Workspace Session Restore:** Automatically restores Explorer tabs, dual-pane mode, Forge workspace + open tabs, and active Bay on restart.

---

## Quick Start

### Build, Run & Package
```bat
build.bat          :: Builds optimized Release binary (.NET 10 LTS)
run.bat            :: Launches MothershipCommandDeck.exe (auto-builds if missing)
package.bat        :: Builds self-contained Setup Wizard (dist\MothershipOmega-Setup-v1.1.0.exe) + Portable ZIP
```

### CLI Flags (Single-Instance Aware)
```bat
run.bat --start        :: Open Cosmic Start Menu (All Programs & Pinned Apps)
run.bat --audio        :: Jump directly to Audio Deck Bay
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
│   ├── Mothership.Audio        # Native WASAPI Audio Deck (Master, Mic, Switcher, Per-App Mixer)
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
├── build.bat / run.bat         # Release build & launch scripts
├── package.bat                 # Concrete self-contained Setup Wizard .exe + Portable .zip packager
├── installer/                  # Inno Setup 6 wizard script & pure-CMD mship CLI shim
├── install.bat / uninstall.bat # Dev-mode Windows integration installer/uninstaller
└── setup_integration.py        # Windows Terminal, Explorer menu, shortcuts & PATH shim manager
```

> **Note:** The earlier Python/Tkinter v2 prototype is archived on git tag `v0.2-python-prototype` and backed up outside this repository.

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
