# Contributing to Møthership Ω

Thank you for your interest in contributing to **Møthership Ω**!

---

## Development Setup

### Prerequisites
- **Windows 10 / 11 (x64)**
- **.NET 10 SDK (LTS)**
- **PowerShell 7+** *(optional, recommended for CLI module testing; Windows PowerShell 5.1 is also supported)*
- **Inno Setup 6** *(optional, only needed to build the Windows `.exe` installer via `package.bat`)*

### Building & Testing Locally

```powershell
# Build the full 18-project solution in Release mode (must compile with 0 warnings, 0 errors)
dotnet build Mothership.sln -c Release --nologo

# Run the automated non-interactive smoke test suite (exits 0 on success)
.\src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe --smoke-test

# Launch the Command Deck
.\run.bat
```

### Code & Packaging Guidelines
- Keep Release builds strictly at **0 warnings, 0 errors**.
- Preserve the **ClearGlass** theme system by using `{DynamicResource Brush...}` tokens rather than hardcoded colors.
- Keep idle background CPU usage at **0%** — pause animations and timers when minimized or hidden.
- Save all PowerShell scripts (`.ps1`, `.psm1`) with **UTF-8 BOM** and pure ASCII syntax so **Windows PowerShell 5.1** and **PowerShell 7+** both parse cleanly.
- Do not commit local runtime state (`dock.json` personal workspaces, `*.db`, `dist/`, `user_data/`, or custom local widget configs).

---

## Pull Request Process
1. Fork the repository and create a topic branch off `main`.
2. Make focused, clean changes and add or update probes in `--smoke-test` when adding core services.
3. Verify `dotnet build Mothership.sln -c Release --nologo` and `--smoke-test` both pass.
4. Open a Pull Request describing the motivation, behavior changes, and how you tested it.

---

## License & Branding Notice

- **Source Code:** Licensed under the **MIT License** (see [LICENSE](LICENSE)). By contributing source code, you agree that your contributions will be licensed under the MIT License.
- **Website, Branding & Assets:** © 2026 **Paper Saucer Softworks, a division of Cassiopeia Studios**. All rights reserved. The name **Møthership Ω**, Paper Saucer Softworks / Gold Sakura logos, and proprietary assets are **not** covered by the MIT License and may not be redistributed or used to represent derivative forks without permission.
