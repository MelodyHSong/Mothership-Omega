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
- `mship hello [msg]` — animated Paper Saucer `Hello World!` beam-down sequence.
- `mship speedtest` — native Ping, Jitter, Download & Upload Mbps speed test with live bars.
- `mship fetch` — compact Paper Saucer system summary card (OS, CPU, GPU, RAM, Disk, Uptime, Theme).
- `mship ping [host] [-Count N]` — live latency radar with Unicode sparkline (`▁▂▃▄▅▆▇█`), jitter & loss %.
- `mship timer <5m|90s> [label]` — in-place countdown bar with completion chime.
- `mship weather [city]` — current conditions + 3-day atmospheric forecast.
- `mship watch [sec] <cmd>` — auto-rerun any command in place (`Ctrl+C` stops).
- `mship qr <text> [-Save file.png] [-NoSave]` — renders scannable half-block QR in terminal **and** saves a crisp PNG.
- `mship barcode <text> [-Format 128|39] [-Save file.png]` — renders Code 128 / Code 39 barcode and saves PNG.
- `mship hash <file> [expected]` / `mship uuid [count]` / `mship pass [len]` — checksum verification, UUID v4 & strong passwords (copied to clipboard).
- `mship cheat <topic>` — quick terminal dev cheatsheet (`git`, `ffmpeg`, `tar`, etc.).
- `mship help` / `mship status` / `mship modules` / `mship reload` / `mship theme` / `mship hud` / `mship doctor` / `mship version`.
