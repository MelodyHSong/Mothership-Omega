# Command Bays & Forge

[← Explorer & Terminal](Explorer-and-Terminal.md) · [Ship's Manual](Home.md) · [Shortcuts & CLI →](Shortcuts-and-CLI.md)

---

## ⚒ Forge (Script, Config & Git Workbench)

Accessible from the top bar (`⚒ Forge`) or by right-clicking any file/folder in Explorer:

- **Workspace Tree & Tabs:** Browse folders with full right-click file/folder ops, open closeable tabs, jump with `Ctrl+P` Quick-Open, search with `Ctrl+F` / `Ctrl+H`, and toggle live split Markdown Preview (`👁 Preview`).
- **Encoding Guardrails:** Automatically preserves UTF-8 BOM and CRLF/LF endings so PowerShell and batch scripts stay intact.
- **Live Git Panel:** Switch or create branches, Pull, Push, Stash/Pop, inspect unified diffs, review commit history, and stage/commit changes.
- **Run Directly:** Execute scripts in PowerShell 7, PowerShell 5.1, or Python in one click.

---

## ✦ The 14 Command Bays (`✦ Bays ▾`)

### ☆ Journal
Markdown and plain-text notebook stored in `%LOCALAPPDATA%\MothershipOmega\notes`. Supports pinned notes, instant search, live autosave, and built-in **Read Aloud** voice narration (`Ctrl+Space`).

### 🔍 Snooper
Three-mode storage toolkit:
1. **Storage Analyzer** — find the heaviest folders and files fast.
2. **Relevance Search** — filter by filename and extension across deep trees.
3. **ASCII Tree Mapper** — generate copyable `├──` / `└──` directory maps.

### 📡 Sweeper
Live network telemetry and troubleshooting bay:
- Real-time bandwidth and ping charts.
- **🧹 Network Cache Cleanup** — flush DNS, release/renew IP, clear ARP, reset Winsock & TCP/IP.
- **🔌 Port & Localhost Radar** — inspect listening TCP ports, open `http://localhost:PORT` in one click, or terminate stuck dev servers.

### ♫ Audio Deck
Native Windows WASAPI mixer: master and microphone volume, 1-click output/input device switching, per-app volume sliders, saved audio profiles, global `Ctrl+Shift+M` mic mute, and the bottom-bar scroll-wheel Audio Pill.

### 🖱️ Jiggler
Keep-awake utility using native `SetThreadExecutionState` wake-lock plus 4 mouse trajectories (`subtle`, `zen`, `orbital`, `random`), Smart Activity Guard (pauses while you're using the PC), and a bottom-bar `● Awake` pill (right-click to stop).

### 🔥 Purge
Locked-file removal bay: scans active file handles via Windows Restart Manager (`rstrtmgr.dll`), protects OS and drive roots, strips read-only attributes, offers Robocopy mirror wipe, and schedules delete-on-reboot when needed.

### 🌐 Lexicon
Dual-mode translator bay:
- **💬 Text Translator:** Live auto-translate across 21 languages with Auto-Detect, 1-click language swap, Romanization/pronunciation display (Romaji/Pinyin), `.txt`/`.md`/`.srt` drag-and-drop, recent history chips, copy, and save.
- **📁 Bulk File & Folder Names:** Detects non-ASCII scripts, skips pure-ASCII names, previews every proposed rename with inline editing, and provides 1-click batch Undo.

### 🧊 Inspector
Universal local file and asset workstation:
- **3D Models:** FBX (Binary & ASCII), OBJ, STL, glTF/GLB, PLY with Blender-style viewport navigation (`MMB` orbit, `Shift+MMB` pan, `Ctrl+MMB`/wheel zoom, Numpad `1/3/7/0`).
- **Images & Textures:** RGBA channel isolation, `Ctrl+Scroll` zoom, pixel eyedropper, and dimensions/format telemetry.
- **Documents & Web:** Rendered previews (with `👁 Rendered` ↔ `</> Source` toggle and word/section telemetry) for **Markdown** (`.md`), **Word** (`.docx`), **OpenDocument** (`.odt`), **E-Books** (`.epub`), **HTML & SVG**, **PDF**, and **RTF**.
- **Fonts, Audio & Data:** SFNT/WOFF font waterfall & glyph grid, WAV waveform player, CSV tables, ZIP contents, code viewer, and raw Hex dump.
- Resizable telemetry panel and `Ctrl+W` quick close.

### 📸 Snapshot & 🎨 Color Lab
- **Snapshot:** Multi-monitor Region Snip, Full Screen, and 3-second delayed capture with vector annotations (Arrow, Box, Highlight, Redact).
- **Color Lab:** Desktop pixel eyedropper (9×9 magnified loupe), 6-color harmony palette extractor with WCAG AA/AAA contrast checks, and 1-click theme generation.

### 🧪 Alchemy
Batch image and texture processor (also accessible via Explorer right-click **`🧪 Send to Alchemy`**):
- **Resize Presets:** Power-of-2 limits (`2048`, `1024`, `512`, `256`, `128`), `Square 1024` / `512`, `50%` / `25%`, or custom dimensions.
- **Conversion & Pixel Ops:** PNG, JPG (quality slider), BMP, TIFF, and **multi-size Windows `.ico`** (16–256px frames), plus EXIF stripping, grayscale, invert, horizontal flip, and 90°/180°/270° rotation.

### 🧰 Prism
Independent 3-column transform pipeline with 47 chainable operations, Quick Presets, Auto-Bake, `⇄ Swap to Input`, drag-and-drop file loading, plus a built-in **📱 QR & Barcodes Studio**:
- **Crypto:** `AES-256-GCM` Encrypt/Decrypt (PBKDF2-SHA256), `HMAC-SHA256`, `SHA-256/512/1`, `MD5`, `XOR`, `ROT13`, `Caesar`, `Atbash`, Password generator, UUID v4 generator.
- **Encoding & Compression:** `Base64`, `Base64URL`, `Hex`, `Binary`, `URL`, `HTML Entities`, `Unicode \uXXXX`, `JWT` decoder (header/payload/expiry), `GZip` compress/decompress.
- **Code Tidy:** `JSON` (Prettify, Minify, Sort Keys), `XML / XAML` (Prettify, Minify), `HTML Tidy`, `CSS` (Tidy, Minify), `JS / C-Style Tidy`, `SQL Prettify`.
- **Text & Regex:** Regex Extract, Regex Find & Replace, Sort, Deduplicate, Reverse, Trim/Normalize, and Byte/Word Telemetry.
- **QR & Barcodes Studio:** Live scannable **QR Code**, **Code 128**, and **Code 39** generator with URL/Wi-Fi/Email/SKU templates, scale & contrast controls, terminal half-block preview, **Copy Image**, and **Save PNG**.

### ✦ Glyphs
Native character map, kaomoji library, and special ASCII picker:
- **Symbols & Scripts:** Cosmic/stars, arrows & keycaps, box-drawing & block elements, math/technical operators, currency & marks, European Latin accents, Greek & Cyrillic, and full Hiragana/Katakana charts.
- **Kaomoji & Special ASCII:** 130+ kaomoji sorted into 12 moods plus ready-to-copy ASCII dividers, borders, badges, and mini art.
- **Unicode Block Browser:** Inspect 28 Unicode ranges or jump straight to any `U+XXXX` codepoint in any installed Windows font (`Ctrl+Scroll` resizes tiles).
- **Inspector & Compose Bar:** Single-click copies and updates clickable metadata chips (`U+`, HTML, `\u`, CSS, UTF-8); double-click appends to the Compose bar with Unicode text styles (`Bold`, `Italic`, `Monospace`, `Double-Struck`, `Fullwidth`, `Circled`, `Small Caps`, `Superscript`, `Upside Down`), SQLite Favorites/Recent, and direct send to Terminal or Forge.

### ⏱️ Routines
One-click Workspace Scenes that apply a Theme, Audio Profile, Explorer & Forge folders, Holodeck stream, Jiggler state, Focus timer, and custom apps/URLs together.

### 📊 Impact Map
Live treemap of active Windows processes grouped by CPU and RAM footprint, with quick folder jump and PowerShell inspection.
