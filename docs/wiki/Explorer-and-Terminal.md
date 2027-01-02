# Explorer, Terminal & Holodeck

[← Getting Started](Getting-Started.md) · [Ship's Manual](Home.md) · [Command Bays & Forge →](Command-Bays.md)

---

## File Explorer

Built to replace day-to-day Windows File Explorer work while staying synced with the Terminal and Bays.

### Views & Zoom
- **List, Grid & Miller Columns:** Switch views from the top-right bar or enable **◫ Dual** for side-by-side panes.
- **`Ctrl + Mouse Wheel` Zoom:** Scales List rows (`85%`–`150%`), transitions smoothly into **Thumbnail Grid** (`82px`–`224px`) with async image thumbnails and 192px native shell icons (`.url`, `.lnk`, `.exe`, folders, media). Press `Ctrl+0` to reset.
- **Navigation:** Click breadcrumb `›` arrows for subfolder menus, press `Ctrl+L` or `Alt+D` to type paths (supports `%ENV%` and `~`), use mouse side buttons (`Back`/`Forward`), middle-click folders to open tabs, or type characters to jump to a match.

### File Operations
- **Create (`+ New ▾` / `Ctrl+Shift+N`):** New folder or file (`.txt`, `.md`, `.json`, `.ps1`, `.py`, `.html`, or custom) with an option to open immediately in Forge.
- **Clipboard & Undo:** Full native Windows `FileDrop` Cut/Copy/Paste (`Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Ctrl+D` Duplicate, `Ctrl+Shift+C` Copy as Path), drag-and-drop between panes or desktop, `F2` Rename, `Shift+Delete` permanent delete, and per-tab **`Ctrl+Z` Undo**.
- **ZIP Archives:** Right-click to compress selected items to `.zip` or extract (`Extract Here` / `Extract to <Name>\`).
- **Batch Rename (`Ctrl+Shift+R`):** Live 2-column dry-run renamer with Find/Replace, Regex, Prefix/Suffix, sequential numbering, case transforms (`lower`, `UPPER`, `Title`, `snake_case`, `kebab-case`), space cleanup, and conflict checks. Runs via two-pass staging, migrates tags, and undoes as one `Ctrl+Z` action.
- **SHA-256 / MD5 Checksums:** Right-click any file → `# Checksum` or click **`# Hash`** in the Preview Pane to compute SHA-256 and MD5 asynchronously and paste an expected hash for instant match/mismatch verification.
- **Organization & Quick-Peek:** Right-click to apply SQLite color tags, pin folders to Quick Access, add per-folder notes, press **`Space`** for floating Quick-Peek, or use **✦ Asset Pipeline** to send folders to Lexicon, Inspector, Alchemy, or Snooper.

---

## ConPTY Terminal

- **Multi-Tab Runtimes:** Open `PowerShell 7`, `Windows PowerShell 5.1`, `Python`, or `CMD` tabs from the Command Rail or right-click any folder in Explorer.
- **Sync with Explorer:** Click **`Ω Sync`** on the Explorer bar to `cd` the active terminal to your current folder.
- **Greeting & Clickable Links:** Displays a compact status card with selectable mascot (`saucer`, `copilot`, `sakura`, `minimal`, `off`), live drive telemetry, and clickable OSC 8 shortcuts (`[✦ Help]`, `[❖ Projects]`, `[☆ Forge]`, `[♫ Audio]`).
- **Retro CRT Mode:** Optional phosphor glow and scanlines, configurable in **Settings**.

---

## 📡 Holodeck (Link & Local Video Deck)

A toggleable media screen that docks beside the Terminal or floats as picture-in-picture.

- **Supported Sources:** YouTube (`watch`, `youtu.be`, `shorts`, `live`, playlists), Twitch (channels & VODs), Vimeo, Streamable, SoundCloud, direct media links, and local audio/video files (drag-and-drop or Explorer right-click `Play in Holodeck` / `+ Queue in Holodeck`). Use **`🌐`** to fall back to direct web mode if an embed is restricted.
- **Controls:** **`📋`** Paste & Play, smart **`+`** Queue button, tabbed **Queue / Favorites / History** side panel (persistent queue, search, Play Next, Shuffle, Auto-Next, 3-state Loop `Off → Track → Queue`, 50-item timestamped history), Speed (`0.5x`–`2x`), floating **Volume Popover** (two-way sync + `🔒 Lock volume across tracks`), and **`CRT`** curved bezel toggle.
- **Floating PiP (`⧉`) & Ghost Mode (`🔒`):** Pops the live player out without reloading while returning the Terminal to full width. Includes an opacity slider (`45%`–`100%`) and click-through lock (`🔒 Pass`) for watching over games or 3D apps; click **`🔓 Unlock PiP`** on the Command Deck to regain mouse control.
- **Background Playback:** Hiding Holodeck keeps audio playing. The bottom Media Pill shows whichever source is active (`📡` Holodeck or `♫` System Media) with a `⇄` switcher when both are active.
