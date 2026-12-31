# Customization, Widgets & Extensions

[← Shortcuts & CLI](Shortcuts-and-CLI.md) · [Ship's Manual](Home.md) · [Architecture & Build →](Architecture.md)

---

## Hull Appearance & Themes

Open **⚙ Settings** to tune the Command Deck live:

- **Backdrop:** Translucent glass (`ClearGlass`), `Acrylic`, `Mica`, `MicaAlt`, or `Solid`, plus adjustable panel & window opacity.
- **Themes (`themes/*.json`):** Five built-in palettes (`bioluminescent-dusk`, `warm-cosmic`, `nebula-peach`, `starlight-mint`, `midnight-lavender`). Saving edits in Forge hot-reloads the deck immediately.
- **Wallpaper-Adaptive Tint:** Samples your active Windows wallpaper (and updates automatically if you change wallpapers) to harmonize borders and accents — with 1-click **Save Adapted as Theme**.
- **Glass Watermark:** Pick from built-in presets (`Ω >_`, `Gold Sakura`, `Paper Saucer`) or any PNG, with adjustable opacity, size, and corner anchor.
- **CRT & Starfield:** Toggle terminal phosphor glow/scanlines, Holodeck curved CRT screen, and the ambient starfield (which auto-pauses to 0% GPU/CPU when a fullscreen app runs).
- **Startup Landing Pad:** Choose `Desktop`, `Home`, `LastSession`, or any custom folder.

---

## Window Snap Zones (`Shift + Drag`)

Hold **`Shift`** while dragging any Windows application to reveal docking zones on the current monitor. Configure in **Settings → Snap Zones**:

- **Layouts:** `priority` (25/50/25), `halves`, `thirds`, `command` (62/38), `focus` (20/60/20), `quadrants` (2×2).
- **Gap:** Adjustable pixel spacing, with automatic Windows 11 invisible-border compensation.

---

## Desktop Widgets

### Built-In Widgets
Toggle from the left Command Rail:
- **Orbital Telemetry HUD** — CPU, RAM, disk, and network readouts (supports drag lock & pin-to-desktop surviving `Win+D`).
- **🌱 Orbital Focus Terrarium** — Pomodoro timer that grows through orbit stages.
- **❖ Desktop Launch Pill** — Floating Start Menu + scroll-wheel volume pill.

### Sideloaded Custom Widgets
Drop a folder with `widget.json` into `widgets/custom/<slug>/` (repo) or `%LOCALAPPDATA%\MothershipOmega\widgets\custom\<slug>\` (installed). Manage and edit them from **Settings → Sideloaded Custom Widgets**.

Two engines are supported (see bundled examples `saucer-companion` and `quick-vitals` in [widgets/custom/README.md](../../widgets/custom/README.md)):

1. **`"kind": "web"`** — Transparent HTML/CSS/JS inside WebView2. Receives live `--mship-*` theme CSS variables and `mship-telemetry` events every `refreshMs`.
2. **`"kind": "script"`** — Lightweight native WPF card powered by a PowerShell (`.ps1`) or Python (`.py`) script outputting either `Key: Value` lines or structured JSON (`title`, `subtitle`, `rows`).

---

## Custom CLI Modules

Built-in PowerShell/Python modules live in `modules/<slug>/`. On installed builds, you can also drop personal modules into:

```text
%LOCALAPPDATA%\MothershipOmega\modules\<slug>\
├── module.json
└── <slug>.psm1   (or .py)
```

They load automatically in every new Møthership Ω PowerShell tab and appear in `Alt+Space`.

---

## Portable Profiles (`.mship-profile.zip`)

Export or import your full ship configuration (themes, settings, widgets, custom widgets, watermarks, routines, audio profiles, and sidebar shortcuts) from **Settings → Profile Backup**.
