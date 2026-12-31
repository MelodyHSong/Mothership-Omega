# Contributing to Møthership Ω

Crew guidelines for building, testing, and submitting changes to **Møthership Ω**.

---

## Local Setup

- **OS:** Windows 10 / 11 (x64)
- **SDK:** .NET 10 SDK
- **Optional:** PowerShell 7+ (for CLI module testing) and Inno Setup 6 (for `package.bat`)

```powershell
# Build all 18 projects in Release mode (must finish with 0 warnings, 0 errors)
dotnet build Mothership.sln -c Release --nologo

# Run automated headless diagnostics (exits 0 on pass)
.\src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe --smoke-test

# Launch the Command Deck
.\run.bat
```

---

## Engineering Rules

- Keep Release builds at **0 warnings, 0 errors**.
- Use theme tokens (`{DynamicResource Brush...}`) instead of hardcoded colors so all 5 themes stay consistent.
- Keep idle background CPU at **0%** — pause animations and timers when minimized or hidden.
- Save PowerShell files (`.ps1`, `.psm1`) as **UTF-8 with BOM** and pure ASCII syntax so both Windows PowerShell 5.1 and PowerShell 7 parse them cleanly.
- Never commit personal runtime state (`dock.json`, `*.db`, `dist/`, `user_data/`, or local widget configs).

---

## Pull Requests

1. Branch off `main` with a focused topic branch.
2. Add or update probes in `--smoke-test` ([App.xaml.cs](src/Mothership.App/App.xaml.cs)) when introducing new core logic.
3. Confirm `dotnet build Mothership.sln -c Release --nologo` and `--smoke-test` both pass cleanly.
4. Open a Pull Request describing what changed and how you verified it.

---

## License & Branding

- **Source Code:** Licensed under the [MIT License](LICENSE). Contributions are licensed under the MIT License.
- **Website, Branding & Assets:** © 2026 **Paper Saucer Softworks, a division of Cassiopeia Studios**. All rights reserved. The name **Møthership Ω**, Paper Saucer Softworks / Gold Sakura logos, and proprietary assets are not covered by the MIT License and may not be redistributed or used to represent derivative forks without permission.
