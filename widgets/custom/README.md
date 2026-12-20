# Møthership Ω — Sideloaded Custom Widgets Guide

Drop any folder into `widgets/custom/<your-widget-slug>/` containing a `widget.json` manifest and Møthership Ω will auto-discover it in **Settings Studio → 🧩 Sideloaded Custom Widgets** with live **Forge** hot-reload!

Two widget engines are supported out of the box — check the two bundled examples right beside this file:

---

## 1. Web Widget (`"kind": "web"`) — See `saucer-companion/`
Transparent **HTML / CSS / JS** hosted in WebView2. Ideal for clocks, pixel pets, visualizers, weather cards, countdowns, and custom animations.

**Folder structure:**
```text
widgets/custom/saucer-companion/
├── widget.json
└── index.html
```

**Live Theme CSS Variables** *(automatically injected & updated when you switch themes):*
- `--mship-accent`, `--mship-secondary`, `--mship-warm`, `--mship-success`, `--mship-danger`
- `--mship-text`, `--mship-muted`, `--mship-panel`, `--mship-border`

**Live Telemetry Event** *(pushed automatically every `refreshMs` ms):*
```js
window.addEventListener('mship-telemetry', (e) => {
  const { cpu, ramPercent, ramUsedGb, ramTotalGb, diskFreeGb, time, time24, date, uptime } = e.detail;
});
```

---

## 2. Script Widget (`"kind": "script"`) — See `quick-vitals/`
Ultra-lightweight **native WPF ClearGlass card** powered by any PowerShell (`.ps1`) or Python (`.py`) script — ~0 MB extra RAM!

**Folder structure:**
```text
widgets/custom/quick-vitals/
├── widget.json
└── widget.ps1   (or widget.py with "runtime": "python")
```

**Output format (either works!):**
- **Structured JSON** *(renders labels, values, and optional glowing progress bars)*:
  ```json
  {
    "title": "Quick Vitals",
    "subtitle": "Updated 14:30:05",
    "rows": [
      { "label": "C: Free Space", "value": "610 GB", "percent": 39 },
      { "label": "Active Procs",  "value": "214 running" }
    ]
  }
  ```
- **Plain text** *(or `Key: Value` lines)* — automatically rendered in monospace ClearGlass rows.

---

## `widget.json` Reference
```json
{
  "id": "my-widget",
  "name": "My Widget",
  "author": "Your Name",
  "description": "Short summary shown in Settings Studio",
  "kind": "web",
  "entry": "index.html",
  "runtime": "powershell",
  "enabled": false,
  "monitor": 0,
  "x": 60,
  "y": 60,
  "width": 260,
  "height": 150,
  "opacity": 0.94,
  "clickThrough": false,
  "pinToDesktop": true,
  "refreshMs": 3000,
  "showFrame": true
}
```
