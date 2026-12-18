# Python On-Demand Helper Sidecars

On branch `feat/csharp-core`, Python is no longer the desktop UI host — it serves as an on-demand helper runtime invoked by the C# Command Deck or PowerShell modules when specialized Python libraries or scripts are needed.

Place standalone Python helper scripts here and register them in `tools.json` (or `modules/<slug>/module.json` with `"runtime": "python"`).
