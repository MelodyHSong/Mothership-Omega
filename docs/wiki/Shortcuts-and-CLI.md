# Shortcuts & CLI Reference

[← Command Bays & Forge](Command-Bays.md) · [Ship's Manual](Home.md) · [Customization & Widgets →](Customization-and-Widgets.md)

---

## Global Hotkeys

| Shortcut | Action |
| :--- | :--- |
| `Alt + Space` | Summon Smart Fuzzy Launcher |
| `Ctrl + Shift + V` | Summon Cosmic Clipboard & Snippet Vault |
| `Ctrl + Shift + M` | Toggle default microphone mute |
| `Shift + Drag` (any window) | Show system-wide Window Snap Zones |

---

## Smart `Alt + Space` Queries

Type normally to search installed apps, Command Bays, docked workspaces, Journal notes, Routines, pinned snippets, audio devices, themes, and local files — or use inline prefixes:

| Prefix / Input | Behavior | Example |
| :--- | :--- | :--- |
| `= <expr>` | Inline calculator (`Enter` copies result) | `= (1920 * 1080) / 16` |
| `#RRGGBB` / `rgb(...)` | Color preview swatch + HEX / RGB / HSL | `#5ED6C6` |
| `<val> <unit> to <unit>` | Unit conversion (data, length, mass, temp, px/rem, time) | `4.2 gb to mb` · `72 f to c` |
| `> <command>` | Run directly in a PowerShell 7 deck tab | `> ipconfig /flushdns` |

---

## Explorer Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Ctrl + Shift + N` | New Folder |
| `F2` | Rename selected item |
| `Ctrl + Shift + R` | Batch Rename selected items (or current folder) |
| `Ctrl + C` / `Ctrl + X` / `Ctrl + V` | Native Windows Copy / Cut / Paste |
| `Ctrl + D` | Duplicate selected item(s) |
| `Ctrl + Z` | Undo last Create / Rename / Batch Rename / Move / Copy |
| `Ctrl + Shift + C` | Copy selected path(s) quoted |
| `Delete` / `Shift + Delete` | Recycle / Permanent Delete |
| `Space` | Floating Quick-Peek preview |
| `Ctrl + Mouse Wheel` / `Ctrl + 0` | Zoom List ↔ Thumbnail Grid / Reset zoom |
| `Ctrl + H` | Toggle hidden files |
| `Ctrl + L` / `Alt + D` | Focus path bar (`%ENV%` and `~` supported) |
| `Alt + Left` / `Alt + Right` / `Alt + Up` | Back / Forward / Up one folder |
| `Ctrl + T` / `Ctrl + W` / `Ctrl + Tab` | New tab / Close tab / Next tab |
| `F5` | Refresh current folder |

---

## Forge, Inspector & Journal Shortcuts

| Area | Shortcut | Action |
| :--- | :--- | :--- |
| **Forge** | `Ctrl + P` | Fuzzy Quick-Open file in workspace |
| **Forge** | `Ctrl + F` / `Ctrl + H` | Find / Find & Replace |
| **Forge** | `Ctrl + S` | Save active file |
| **Inspector** | `Ctrl + W` | Close current asset |
| **Inspector (3D)** | `MMB` / `Shift+MMB` / `Ctrl+MMB` | Orbit / Pan / Zoom |
| **Inspector (3D)** | `Numpad 1 / 3 / 7 / 0` | Front / Right / Top / Reset camera |
| **Inspector (Image)** | `Ctrl + Scroll` | Zoom texture |
| **Journal** | `Ctrl + Space` | Start / Stop Read Aloud narration |

---

## CLI Launch Flags (Single-Instance Aware)

Works with `MothershipCommandDeck.exe`, `run.bat`, or the installed `mship` shim:

```bat
run.bat --start               :: Cosmic Start Menu
run.bat --launcher            :: Alt+Space Launcher
run.bat --clipboard           :: Clipboard Vault
run.bat --journal             :: Journal Bay (alias: --notes)
run.bat --snooper             :: Snooper Bay
run.bat --sweeper             :: Sweeper Bay (aliases: --visor, --net-clean, --ports)
run.bat --audio               :: Audio Deck
run.bat --jiggler             :: Jiggler Bay
run.bat --purge               :: Purge (Force Deleter)
run.bat --lexicon             :: Lexicon Translator (alias: --translate)
run.bat --inspector [file]    :: Inspector Workstation (aliases: --viewer, --preview)
run.bat --capture             :: Snapshot Studio (aliases: --color, --eyedropper)
run.bat --alchemy             :: Alchemy Texture & Image Batch Lab
run.bat --prism               :: Prism Crypto, Encoding & Code Formatter (alias: --cipher)
run.bat --glyphs              :: Glyphs Character Map, Kaomoji & ASCII (aliases: --charmap, --kaomoji)
run.bat --routines            :: Routines (Workspace Scenes)
run.bat --forge               :: Forge Workbench
run.bat --settings            :: Settings Studio
run.bat --onboarding          :: First-Run Guide
run.bat --smoke-test          :: Headless self-diagnostics
run.bat <file-or-folder>      :: Open file in Forge or folder in Explorer
```

### Interactive PowerShell Commands (`mship`) & True Autocomplete
Inside any Møthership Ω PowerShell tab (press **`Tab`** / **`Ctrl+Space`** for context-aware menu completion with descriptions, or **`→`** to accept inline predictions):

**Space-Bridge & Fun**
- `mship bye` *(or `mship goodbye`)* — animated saucer departure that gracefully closes Møthership Ω and its processes.
- `mship shutdown [sec|cancel]` / `mship restart [sec|cancel]` *(aliases: `poweroff`, `reboot`)* — space-themed PC power-down or restart with mandatory `[y/N]` confirmation and `cancel` abort.
- `mship warp [sector]` — animated hyperspace star-streak jump + cosmic sector arrival.
- `mship rain` *(or `mship starfall`)* — bioluminescent cosmic starfall screensaver (press any key to return).
- `mship banner <text> [-Copy]` — 5-row block-letter ASCII banner in theme gradient.
- `mship roll [2d20]` / `mship flip` — tabletop dice roller (with nat-20/nat-1 callouts) & animated coin flip.
- `mship pet [boop|feed|dance|sleep]` / `mship signal` — animated Paper Saucer companion & cozy cosmic transmission card.

**Dev & System Utilities**
- `mship speedtest` / `mship fetch` — native Ping/Jitter/Down/Up speed test & Paper Saucer system summary card.
- `mship qr <text> [-Save file.png]` / `mship barcode <text> [128|39]` / `mship img <file>` — displays crisp PNG image cards right inside the terminal (and saves QR/barcodes to PNG).
- `mship serve [port] [dir]` / `mship killport <port>` — instant local HTTP static server & 1-command port killer.
- `mship json <file>` / `mship diff <fileA> <fileB>` / `mship calc <expr>` / `mship clip [save]` — pretty-colored JSON, file diff, math/hex/bin calculator & clipboard image exporter.
- `mship ping [host]` / `mship timer <5m|90s> [label]` / `mship weather [city]` / `mship watch [sec] <cmd>` — sparkline latency radar, countdown bar, forecast & live watch.
- `mship hash <file> [expected]` / `mship uuid [count]` / `mship pass [len]` / `mship cheat <topic>` — checksum verify, UUID v4, strong passwords & dev cheatsheets.
- `mship help` / `mship status` / `mship modules` / `mship reload` / `mship theme` / `mship hud` / `mship doctor` / `mship version`.
