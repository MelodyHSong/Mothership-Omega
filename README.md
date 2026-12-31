# `Ω >_` Møthership Ω

> A quiet orbital bridge for Windows — file explorer, CRT terminal, script workbench, video deck, and 14 utility bays inside one translucent desktop hull. Built on `.NET 10`.

---

## On the Bridge

- **File Explorer (`List` | `Grid` | `Columns`)** — Tabbed and dual-pane navigation with `Ctrl+Wheel` thumbnail zoom, native Windows clipboard (`Ctrl+C/X/V`), `Ctrl+Z` undo, ZIP compress/extract, Batch Rename (`Ctrl+Shift+R`), SHA-256/MD5 checksum verification, color tags, and `Space` Quick-Peek.
- **Terminal & Holodeck** — Multi-tab ConPTY console (`PS 7`, `PS 5.1`, `Python`, `CMD`) with optional CRT bloom, clickable links, and **Holodeck** — a toggleable link & local video player with curved CRT screen mode and floating picture-in-picture.
- **Forge** — Workspace tree, multi-file tabs, syntax highlighting, live Git panel (branches, diffs, stash, pull/push), Markdown preview, and 1-click script execution.
- **14 Command Bays (`✦ Bays ▾`)** — **Journal**, **Snooper**, **Sweeper**, **Audio Deck**, **Jiggler**, **Purge**, **Lexicon**, **Inspector** (3D, images, fonts, audio, Markdown, HTML/SVG, PDF, DOCX/ODT/EPUB/RTF, CSV/ZIP/Hex), **Snapshot & Color Lab**, **Alchemy** (batch image & texture lab), **Prism** (chained crypto, encoding & code formatter), **Glyphs** (character map, kaomoji & special ASCII), **Routines**, and **Impact Map**.
- **Helm & Desktop Tools** — `Alt+Space` command launcher (apps, files, calculator, color & unit conversions), `Ctrl+Shift+V` clipboard vault, `Shift+Drag` window snap zones, desktop widgets (built-in and sideloaded), and quiet launch update checks.

---

## Ship's Manual (Wiki)

Full documentation lives in the **[Møthership Ω Wiki](docs/wiki/Home.md)**:

| Guide | Covers |
| :--- | :--- |
| **[Getting Started](docs/wiki/Getting-Started.md)** | Installation, user data paths, updates, profiles & clean uninstall |
| **[Explorer, Terminal & Holodeck](docs/wiki/Explorer-and-Terminal.md)** | File operations, Batch Rename, checksums, ConPTY terminal & Holodeck PiP |
| **[Command Bays & Forge](docs/wiki/Command-Bays.md)** | Every bay on deck plus the Forge script & Git workbench |
| **[Shortcuts & CLI](docs/wiki/Shortcuts-and-CLI.md)** | Keyboard shortcuts, `Alt+Space` inline tools, and `mship` / CLI flags |
| **[Customization & Widgets](docs/wiki/Customization-and-Widgets.md)** | Themes, watermarks, snap zones, sideloaded widgets & CLI modules |
| **[Architecture & Build](docs/wiki/Architecture.md)** | Solution layout, runtimes, building from source & smoke tests |

---

## Quick Launch

### Install (Windows 10 / 11 x64)
Download the latest **Setup `.exe`** or **Portable `.zip`** from [GitHub Releases](https://github.com/MelodyHSong/Mothership-Omega/releases).

- Program files install to `%LOCALAPPDATA%\Programs\MothershipOmega\` (no admin required).
- Personal notes, themes, settings, widgets, and modules stay in `%LOCALAPPDATA%\MothershipOmega\` across upgrades.

### Build from Source
Requires the **.NET 10 SDK** on Windows x64:

```bat
build.bat                       :: Build Release solution (18 projects)
run.bat                         :: Launch the Command Deck
run.bat --smoke-test            :: Run headless self-diagnostics
package.bat                     :: Build Setup .exe + Portable .zip
installer\clean-uninstall.bat   :: Clean reset of installed app (leaves dev repo untouched)
```

---

## Studio & Creator

<table>
  <tr>
    <td align="center" width="220">
      <a href="https://papersaucer.com">
        <img src="assets/paper-saucer-logo.png" alt="Paper Saucer Softworks" width="110" /><br />
        <strong>Paper Saucer Softworks</strong>
      </a><br />
      <sub>A division of Cassiopeia Studios</sub>
    </td>
    <td align="center" width="220">
      <a href="https://melodyhsong.com">
        <img src="assets/gold-sakura.png" alt="Gold Sakura — Melody H. Song" width="84" /><br />
        <strong>Melody H. Song</strong>
      </a><br />
      <a href="https://melodyhsong.com">melodyhsong.com</a> · <a href="https://github.com/melodyhsong">GitHub</a>
    </td>
  </tr>
</table>

---

## License & Copyright

© 2026 Paper Saucer Softworks, a division of Cassiopeia Studios. All rights reserved.

- **Source Code:** Licensed under the [MIT License](LICENSE).
- **Website, Branding & Assets:** © 2026 Paper Saucer Softworks, a division of Cassiopeia Studios. All rights reserved. The name, logos, and proprietary assets are not covered by the MIT License and may not be redistributed or used to represent derivative forks without permission.
