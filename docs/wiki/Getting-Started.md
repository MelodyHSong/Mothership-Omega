# Getting Started

[← Ship's Manual](Home.md) · [Explorer & Terminal →](Explorer-and-Terminal.md)

---

## Requirements

- **Windows 10 (19041+) or Windows 11 (x64)**
- **WebView2 Runtime** (preinstalled on Windows 11 and modern Windows 10)
- **No Administrator rights required** — installs cleanly per-user.

---

## Installation Options

Download from [GitHub Releases](https://github.com/MelodyHSong/Mothership-Omega/releases):

1. **Windows Setup (`MothershipOmega-Setup-vX.Y.Z.exe`)**
   - Installs to `%LOCALAPPDATA%\Programs\MothershipOmega\`.
   - Adds Start Menu shortcuts, optional Desktop shortcut, optional Run on Login, and the `mship` CLI command on your user `PATH`.
   - Upgrades cleanly in place without touching your personal files.
2. **Portable Archive (`MothershipOmega-vX.Y.Z-win-x64-Portable.zip`)**
   - Unzip anywhere and run `MothershipCommandDeck.exe`.

---

## Where Your Data Lives

Everything personal is stored outside the install directory so upgrades and reinstalls never wipe it:

| Path | Contents |
| :--- | :--- |
| `%LOCALAPPDATA%\MothershipOmega\mothership.db` | Settings, color tags, folder notes, clipboard history, pins, routines |
| `%LOCALAPPDATA%\MothershipOmega\notes\` | **Journal** Markdown and plain-text notes |
| `%LOCALAPPDATA%\MothershipOmega\themes\` | Custom & generated JSON themes |
| `%LOCALAPPDATA%\MothershipOmega\widgets\custom\` | Sideloaded desktop widgets |
| `%LOCALAPPDATA%\MothershipOmega\modules\` | User-added PowerShell/Python CLI modules |
| `%LOCALAPPDATA%\MothershipOmega\WebView2Data\` | Shared browser cache for Terminal, Holodeck & Inspector |
| `%LOCALAPPDATA%\MothershipOmega\crash.log` | Diagnostic log if an unexpected error occurs |

You can jump straight to this folder anytime via **⚙ Settings → Open User Data Folder**.

---

## First Launch & Profiles

- **First-Run Guide:** Fresh installs open a 3-step guide to choose your glass backdrop, theme, watermark, and startup landing folder (default: `Desktop`). You can replay it anytime from **Settings** or `run.bat --onboarding`.
- **Portable Backups (`.mship-profile.zip`):** Export and import your themes, settings, widgets, watermarks, routines, and audio profiles from **Settings → Profile Backup**.

---

## Updates

On launch (after a 4-second delay), Møthership Ω checks GitHub Releases once. When a newer build is available, a bottom-right toast offers:

- **Download & Update** — downloads the installer, upgrades in place, and relaunches.
- **Notes** — opens the release page.
- **Skip / Don't notify** — skips that version or disables launch checks (re-enable anytime under **Settings → About**).

---

## Clean Uninstall / Fresh Reset

To remove an installed copy cleanly (and optionally reset user data) without touching a local dev repo, run:

```bat
installer\clean-uninstall.bat
```
