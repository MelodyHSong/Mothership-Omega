# `Ω >_` Møthership Ω ☆

> A warm, cozy alien PowerShell 7 development workbench — combining a native smart `Ω > ` terminal environment, everyday developer utilities, a Universal Tool Launchpad, and a Friendly PowerShell-ISE-style Command Deck GUI.

---

## ☆ Highlights

- **4 Warm Cosmic Themes:** `warm_cosmic`, `nebula_peach`, `starlight_mint`, and `midnight_lavender` — live-switchable with Windows Terminal sync (`mship theme`).
- **Native Smart `Ω > ` Prompt:** Pure PowerShell 7 (and 5.1 fallback) with compact path, fast Git branch & dirty markers, active Python `venv`/`conda`, slow-command timer, tab title (`Ω <folder>`), and Gold/Coral exit feedback.
- **Friendly ISE Command Deck (`deck.py` / `mship deck`):**
  - **Launchpad:** Run any registered `.ps1`, `.py`, `.bat`, `.exe`, shell snippet, folder, or URL — inline with live streaming output or popped into a Møthership Ω terminal tab — plus a live Project Dock rail.
  - **Script Pad (Mini-ISE):** Scratchpad for PowerShell, Python, and Batch (`F5` to run, `Save to Launchpad`).
  - **Modules & Utilities Explorer:** Browse every installed module, click any command chip to run, or toggle modules on/off.
  - **Theme & Settings Studio:** Visual palette cards, prompt/HUD toggles, and 1-click Windows Terminal sync.
- **Everyday Utility Bays (8 built-in drop-in modules):**
  - `utils`: `ports` (`-Kill`), `path-list`, `sizes`, `search`, `clean-cache`, `open-here`, `clip-path`, `myip`
  - `dock`: Interactive arrow-key project jump (`dock`, `dock <query>`, `dock add`, `dock scan`, `dock code`, `dock open`)
  - `git-bay`: `gs`, `gl`, `gnew`, `gquick`, `gundo`
  - `py-bay`: `vact`, `vnew`, `vinfo`
  - `tools`: Universal tool runner & snippet manager (`run-tool`, `snip`, `mship launch`)
  - `forge`: Scaffold new desktop tools from `_DesktopToolTemplate` (`forge <Name>`)
  - `doctor`: Environment telemetry (`mship doctor` / `mship-doctor`)
  - `core-commands`: `mship` / `mothership` CLI & module scaffolder (`mship new-module`)

---

## Quick Start

### Launch Terminal or Command Deck
- **Windows Terminal:** Pick **Møthership Ω** from the profile dropdown, or right-click any folder → **`Ω Open in Møthership`**.
- **From any shell:** Type `mship` (opens terminal) or `mship deck` (opens the Friendly ISE Command Deck GUI).
- **Direct launchers:** Double-click `run.bat` (terminal) or `deck.bat` (Command Deck GUI).

### Manage Tier 2 Windows Integration
```powershell
python setup_integration.py --check       # Read-only status check
python setup_integration.py --install     # Install WT profile, 4 schemes, context menu, shortcuts, PATH shims
python setup_integration.py --uninstall   # Cleanly remove all integrations
```

---

## Built-In Commands (`mship` / `mothership`)

| Command | Description |
| :--- | :--- |
| `mship deck` / `mship gui` | Launch the Friendly ISE Command Deck GUI |
| `mship launch` | Open interactive arrow-key Universal Tool Launchpad |
| `mship status` | Display compact Workspace HUD |
| `mship theme [preset]` | Switch between 4 warm-cosmic themes & sync Windows Terminal |
| `mship modules` | List discovered PowerShell `[PS]` & Python `[PY]` modules |
| `mship reload` | Hot-reload `config.json`, prompt, theme, and modules |
| `mship prompt single \| two-line` | Toggle single-line or two-line prompt |
| `mship hud minimal \| hud \| off` | Configure startup greeting style |
| `mship new-module <slug> [--py]` | Scaffold a drop-in PowerShell or Python module |
| `mship doctor` | Run environment & toolchain telemetry check |

---

## License

MIT License — Copyright (c) 2026 Melody H. Song / Cassiopeia Studios.
