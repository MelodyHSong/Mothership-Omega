# Sideloaded Desktop Widgets

Drop a folder containing `widget.json` into `widgets/custom/<slug>/` (or `%LOCALAPPDATA%\MothershipOmega\widgets\custom\<slug>\` on installed builds). Møthership Ω picks it up in **Settings → Sideloaded Custom Widgets** and hot-reloads edits saved in Forge.

Two bundled starters sit beside this file: `saucer-companion/` (web) and `quick-vitals/` (script). For full details, see the **[Customization & Widgets Wiki](../../docs/wiki/Customization-and-Widgets.md)**.

---

## 1. Web Widget (`"kind": "web"`)
Transparent HTML / CSS / JS hosted in WebView2.

- **Theme CSS variables:** `--mship-accent`, `--mship-secondary`, `--mship-warm`, `--mship-success`, `--mship-danger`, `--mship-text`, `--mship-muted`, `--mship-panel`, `--mship-border`
- **Telemetry event:**
  ```js
  window.addEventListener('mship-telemetry', (e) => {
    const { cpu, ramPercent, ramUsedGb, ramTotalGb, diskFreeGb, time, time24, date, uptime } = e.detail;
  });
  ```

## 2. Script Widget (`"kind": "script"`)
Lightweight native WPF card driven by PowerShell (`.ps1`) or Python (`.py`). Output either plain text (`Key: Value` lines) or JSON:

```json
{
  "title": "Quick Vitals",
  "subtitle": "14:30:05",
  "rows": [
    { "label": "C: Free", "value": "610 GB", "percent": 39 },
    { "label": "Procs",   "value": "214 running" }
  ]
}
```

## `widget.json` Manifest
```json
{
  "id": "my-widget",
  "name": "My Widget",
  "author": "Your Name",
  "description": "Short summary shown in Settings",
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
