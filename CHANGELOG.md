# Flight Log (Changelog)

Notable changes to **Møthership Ω** by **Paper Saucer Softworks** (a division of Cassiopeia Studios).

---

## [2.1.0] — 2027-01-02

### Added
- **📡 Holodeck Revamp:** Replaced the airspace-clipped drawer with a docked resizable Queue / Favorites / History side column, added SQLite queue persistence, 50-item searchable timestamped History, Play Next, Shuffle, Auto-Next, 3-state Loop (`Off → Track → Queue`), smart `+` clipboard queueing, and a floating Volume slider popup with presets and **`🔒 Lock volume across tracks`**.
- **📱 QR & Barcodes Engine & Prism Studio:** Pure C# ISO/IEC 18004 QR Code (phone-scannable), Code 128B, and Code 39 PNG generator wired into **🧰 Prism** (`📱 QR & Barcodes` mode) and the terminal (`mship qr`, `mship barcode`).
- **🖼️ Native Terminal Image Preview Cards:** CozyGlass Terminal now renders crisp inline image cards (above scanlines, with Copy Image / Open / Close controls) for `mship qr`, `mship barcode`, `mship img <file>`, and `mship clip save`.
- **💬 Lexicon Text Translator:** Added full multi-language text translation (21 languages + Auto-Detect, paragraph chunking, Romaji/Pinyin pronunciation readout, auto-translate debounce, 1-click swap, `.txt`/`.md`/`.srt` drag-and-drop, recent chips, copy & save) alongside Bulk File & Folder Name translation.
- **⚡ True PowerShell Autocomplete:** Context-aware `Tab` / `Ctrl+Space` `MenuComplete` argument completers for `mship`, `dock`, and `run-tool`, plus PSReadLine inline ghost predictions.
- **🛸 Bridge Tools & Space-Bridge CLI Commands:** Added `mship speedtest`, `mship fetch` (Paper Saucer tractor-beam art + all drives in GB/TB), `mship ping`, `mship timer`, `mship weather`, `mship watch`, `mship hash`, `mship uuid`, `mship pass`, `mship cheat`, `mship serve`, `mship killport`, `mship json`, `mship clip`, `mship calc`, `mship diff`, `mship warp`, `mship rain`/`starfall`, `mship banner`, `mship roll`, `mship flip`, `mship pet`, `mship signal`, `mship bye`/`goodbye` (animated farewell + full app shutdown), and space-themed `mship shutdown` / `mship restart` with mandatory `[y/N]` confirmation and `cancel` abort.

### Fixed
- **Holodeck Volume Drift & Startup Crash:** Fixed two-way YouTube/HTML5 volume sync guards so volume never drifts on its own, and guarded `SliderHolodeckVolume_ValueChanged` during `InitializeComponent()` to prevent a `NullReferenceException` when opening Holodeck.
- **Launcher `Alt+F4` Crash:** Guarded `LauncherWindow.Closing` so closing it hides instead of invalidating future `Alt+Space` summons.
- **PowerShell Lint Cleanups:** Resolved PSScriptAnalyzer warnings across `core-commands` and `bridge-tools`.

---

## [2.0.0] — 2026-12-31

### Added
- **Explorer Batch Renamer (`Ctrl+Shift+R`) & Checksums:** Dry-run batch renamer with Find/Replace, Regex, Prefix/Suffix, numbering, case/space rules, tag migration, and atomic `Ctrl+Z` undo. Added async SHA-256 and MD5 checksum calculation and live paste-to-verify in the Preview Pane and right-click menu.
- **Expanded Inspector Workstation:** Added rendered previews and telemetry for Markdown (`.md`), Word (`.docx`), OpenDocument (`.odt`), E-Books (`.epub`), HTML/SVG, PDF, and RTF — with a Rendered / Source toggle and text copy.
- **🧪 Alchemy (Image & Texture Lab):** Batch image converter and resizer with power-of-2 presets (128–2048px, square, scale, custom), PNG/JPG/BMP/TIFF and multi-size `.ico` output, EXIF stripping, grayscale, invert, flip, and rotation. Integrated with Explorer right-click (`Send to Alchemy`).
- **🧰 Prism (Crypto, Encoding & Code Formatter):** 3-column transform pipeline with 47 chainable operations across encryption & hashing (`AES-256-GCM`, `HMAC-SHA256`, `SHA`, `MD5`, `XOR`, ciphers, password/UUID), encoding & compression (`Base64`, `Hex`, `Binary`, `URL`, `HTML`, `Unicode`, `JWT`, `GZip`), code formatting (`JSON`, `XML/XAML`, `HTML`, `CSS`, `JS/C-Style`, `SQL`), and text/regex utilities.
- **✦ Glyphs (Character Map, Kaomoji & Special ASCII):** Curated symbol picker, 129 kaomoji across 12 moods, ASCII dividers/borders/mini art, 28-block Unicode browser with `U+XXXX` jump, live font preview, glyph inspector chips (`U+`, HTML, `\u`, CSS, UTF-8), SQLite Favorites & Recent history, and a Compose bar with Unicode text styles and direct Terminal/Forge send.
- **Animated Terminal Saucer Greeting & `mship hello`:** Startup Paper Saucer greeting card now unfurls and beams in smoothly on launch; added `mship hello` animated saucer `Hello World!` beam-down easter egg.
- **Ship's Manual Wiki (`docs/wiki/`):** Concise, space-themed reference documentation covering every bay, shortcut, CLI flag, widget format, and architecture note.

---

## [1.5.0] — 2026-12-30

### Added — 📡 Holodeck
- Toggleable link & local media player docked beside the Terminal, with resizable splitter and floating picture-in-picture (`⧉`).
- Supports YouTube, Twitch, Vimeo, Streamable, SoundCloud, direct media streams, and local files (drag-and-drop or Explorer right-click), plus a Direct Web fallback (`🌐`).
- Curved CRT screen effect, Paste & Play (`📋`), Queue, Favorites, History, Loop, Speed (`0.5x`–`2x`), independent Volume/Mute, PiP opacity slider, and click-through lock (`🔒`).
- Continues playing when hidden and syncs with the bottom Media Pill (`📡 ⇄ ♫`) and **Routines**.

---

## [1.4.1] — 2026-12-29

### Changed
- Tightened UI labels and Settings descriptions.
- Renamed `Invoke-MshipForge` parameter `$Profile` to `$Tier` (keeping `[Alias("Profile")]`) to clear PowerShell analyzer warnings.

---

## [1.4.0] — 2026-12-29

### Added
- **Full Explorer Feature Set:** `+ New ▾` folder/file creation, `F2` rename with tag migration, per-tab `Ctrl+Z` undo, `Shift+Delete`, live `FileSystemWatcher`, native Windows clipboard Cut/Copy/Paste, `Ctrl+Wheel` zoom into HD Thumbnail Grid View (`IShellItemImageFactory`), ZIP compress/extract, clickable column sorting, `Ctrl+H` hidden files, Quick Access pinning, Recycle Bin, Folder Size calc, breadcrumb subfolder menus, and `%ENV%`/`~` path expansion.
- **Auto-Updater:** Quiet opt-out GitHub Releases check on launch with bottom-right Update Toast and in-place self-update.
- **Public Repo Readiness:** Added `CONTRIBUTING.md` and `SECURITY.md`, generalized Forge templates, and sanitized git history.

---

## [1.3.0] — 2026-12-20

### Added
- **New & Expanded Bays:** **Jiggler** (wake-lock + 4 trajectories), **Purge** (Restart Manager lock scanner + force delete), **Sweeper** Network Cleanup & Port Radar, **Lexicon** (bulk filename translator with undo), **Inspector** (3D FBX/OBJ/STL/GLB/PLY, RGBA textures, fonts, WAV audio, CSV/ZIP/Hex), **Snapshot & Color Lab** (snip, annotate, eyedropper, theme generator), and **Routines** (1-click workspace scenes).
- **Cross-Bay Tools:** `Space` Quick-Peek in Explorer, inline `Alt+Space` calculator/color/unit/shell queries, and folder Asset Pipeline menu.
- **Desktop & Ecosystem:** Wallpaper-adaptive accent tinting, `Shift+Drag` system-wide Window Snap Zones, hybrid sideloadable desktop widgets (`web` & `script`), 3-step first-run onboarding, `.mship-profile.zip` export/import, and user-level AppData CLI modules.

### Changed
- Simplified Command Bay names (`Journal`, `Snooper`, `Sweeper`, `Jiggler`, `Inspector`, `Purge`, `Lexicon`) and moved `Alt+Space` search to an in-memory cache (`~0.5ms`/keystroke).

---

## [1.1.3] — 2026-12-20
- Added Paper Saucer terminal greeting (`saucer | copilot | sakura | minimal | off`), clickable OSC 8 terminal links, configurable Desktop startup landing pad, live bottom clock, and clean fresh-install defaults.
- Fixed PS 5.1 script encoding/parsing, Cosmic Start Menu wheel scrolling, and watermark presets.

---

## [1.1.0] — 2026-12-19
- Added native WASAPI **Audio Deck**, **Cosmic Start Pill**, Inno Setup 6 Windows Installer, Portable ZIP packager, and Paper Saucer Softworks / Gold Sakura branding.
