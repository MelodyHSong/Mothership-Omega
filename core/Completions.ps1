# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Completions.ps1
# Description: True Tab / MenuComplete argument completers & PSReadLine
#              predictive IntelliSense setup for Møthership Ω.
# ==============================================================================

function Register-MshipCompletions {
    # 1. Enable rich PSReadLine inline predictions + MenuComplete Tab dropdown
    if (Get-Module -Name PSReadLine) {
        try {
            Set-PSReadLineKeyHandler -Key Tab -Function MenuComplete -ErrorAction SilentlyContinue
            Set-PSReadLineKeyHandler -Chord "Ctrl+Spacebar" -Function MenuComplete -ErrorAction SilentlyContinue
            Set-PSReadLineKeyHandler -Key UpArrow -Function HistorySearchBackward -ErrorAction SilentlyContinue
            Set-PSReadLineKeyHandler -Key DownArrow -Function HistorySearchForward -ErrorAction SilentlyContinue
            Set-PSReadLineOption -HistorySearchCursorMovesToEnd -ErrorAction SilentlyContinue
            Set-PSReadLineOption -ShowToolTips -ErrorAction SilentlyContinue
        } catch {}

        # Inline predictive IntelliSense (PSReadLine 2.2+ / PowerShell 7+)
        try {
            $optCmd = Get-Command Set-PSReadLineOption -ErrorAction SilentlyContinue
            if ($optCmd -and $optCmd.Parameters.ContainsKey("PredictionSource")) {
                Set-PSReadLineOption -PredictionSource HistoryAndPlugin -ErrorAction SilentlyContinue
            }
            if ($optCmd -and $optCmd.Parameters.ContainsKey("PredictionViewStyle")) {
                Set-PSReadLineOption -PredictionViewStyle InlineView -ErrorAction SilentlyContinue
            }
        } catch {}
    }

    # 2. Subcommand & argument completer for `mship` / `mothership` / `Invoke-MshipCli`
    $mshipCompleter = {
        param($wordToComplete, $commandAst, $cursorPosition)

        $elements = @($commandAst.CommandElements)
        $argIndex = $elements.Count
        if ($wordToComplete) { $argIndex = $elements.Count - 1 }

        $subcommands = @(
            @("bye",        "Animated saucer departure & close Møthership Ω completely"),
            @("goodbye",    "Alias for bye - departure animation & full shutdown"),
            @("shutdown",   "Power down this PC (requires y/N confirmation; supports cancel)"),
            @("poweroff",   "Alias for shutdown - power down this PC (y/N required)"),
            @("restart",    "Restart this PC (requires y/N confirmation; supports cancel)"),
            @("reboot",     "Alias for restart - restart this PC (y/N required)"),
            @("warp",       "Animated hyperspace jump to a cosmic sector"),
            @("rain",       "Bioluminescent cosmic starfall terminal screensaver"),
            @("starfall",   "Alias for rain - cosmic starfall screensaver"),
            @("banner",     "Render big 5-row ASCII block-letter banner (-Copy)"),
            @("roll",       "Roll tabletop dice (e.g. d20, 2d6+3, 4d8)"),
            @("flip",       "Animated coin flip (Heads / Tails)"),
            @("pet",        "Interact with animated Paper Saucer companion (boop|feed|dance|sleep)"),
            @("signal",     "Receive a cozy cosmic transmission card"),
            @("speedtest",  "Orbital link speed test (Ping, Jitter, Down/Up Mbps)"),
            @("fetch",      "Space system summary card (OS, CPU, GPU, RAM, Disk)"),
            @("serve",      "Start instant local HTTP static server (default port 8080)"),
            @("killport",   "Terminate the process listening on a TCP port"),
            @("json",       "Color-highlighted JSON prettifier & validator"),
            @("clip",       "Inspect clipboard or save clipboard screenshot as PNG (clip save)"),
            @("calc",       "Fast terminal calculator + Hex/Binary readout"),
            @("diff",       "Color-coded terminal diff between any two files"),
            @("ping",       "Live latency radar with Unicode sparkline"),
            @("timer",      "In-place countdown timer with chime (e.g. 5m, 90s)"),
            @("weather",    "Atmospheric forecast card (optional city name)"),
            @("watch",      "Auto-rerun any command every N seconds in place"),
            @("qr",         "Show crisp QR code image in terminal & save PNG"),
            @("barcode",    "Show Code 128 / 39 barcode in terminal & save PNG"),
            @("img",        "Preview any PNG/JPG/WebP/GIF right in terminal"),
            @("hash",       "Compute SHA-256 & MD5 checksum with optional compare"),
            @("uuid",       "Generate UUID v4 (auto-copied to clipboard)"),
            @("pass",       "Generate strong random password (auto-copied)"),
            @("cheat",      "Instant terminal dev cheatsheet (git, ffmpeg, tar...)"),
            @("status",     "Show the Paper Saucer HUD greeting"),
            @("help",       "Display clickable command reference"),
            @("theme",      "Switch theme preset (or list themes)"),
            @("hud",        "Switch greeting mascot (saucer, copilot, sakura, minimal, off)"),
            @("prompt",     "Switch prompt layout (single, two-line)"),
            @("modules",    "List loaded PowerShell & Python modules"),
            @("doctor",     "Run environment & toolchain telemetry check"),
            @("reload",     "Hot-reload config, prompt, theme & modules"),
            @("launch",     "Interactive tool launchpad"),
            @("new-module", "Scaffold a new PowerShell or Python module"),
            @("config",     "Show or edit config.json"),
            @("root",       "Jump to Møthership Ω root folder"),
            @("version",    "Display version & PowerShell runtime"),
            @("deck",       "Open Command Deck GUI"),
            @("forge",      "Open Forge script & Git workbench"),
            @("journal",    "Open Journal bay"),
            @("snooper",    "Open Snooper storage & tree bay"),
            @("sweeper",    "Open Sweeper network & port radar bay"),
            @("audio",      "Open Audio Deck bay"),
            @("jiggler",    "Open Jiggler keep-awake bay"),
            @("purge",      "Open Purge force-delete bay"),
            @("lexicon",    "Open Lexicon filename translator bay"),
            @("inspector",  "Open Inspector universal file viewer"),
            @("capture",    "Open Snapshot & Color Lab bay"),
            @("alchemy",    "Open Alchemy image & texture batch lab"),
            @("prism",      "Open Prism crypto, encoding, QR & code formatter"),
            @("glyphs",     "Open Glyphs character map, kaomoji & ASCII bay"),
            @("routines",   "Open Routines workspace scenes bay"),
            @("clipboard",  "Summon Clipboard & Snippet Vault"),
            @("settings",   "Open Settings Studio")
        )

        # First argument -> subcommand completion
        if ($argIndex -le 1) {
            foreach ($s in $subcommands) {
                if ($s[0] -like "$wordToComplete*") {
                    [System.Management.Automation.CompletionResult]::new($s[0], $s[0], "ParameterValue", $s[1])
                }
            }
            return
        }

        # Second+ argument -> context-aware completions per subcommand
        $sub = if ($elements.Count -ge 2) { $elements[1].Extent.Text.ToLowerInvariant() } else { "" }
        switch ($sub) {
            "theme" {
                $opts = @("list")
                try { $opts += @(Get-MshipThemes | ForEach-Object { $_.Name }) } catch {}
                foreach ($o in $opts) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Theme: $o")
                    }
                }
            }
            "hud" {
                foreach ($o in @("saucer", "copilot", "sakura", "minimal", "off")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Greeting style: $o")
                    }
                }
            }
            "prompt" {
                foreach ($o in @("single", "two-line")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Prompt layout: $o")
                    }
                }
            }
            "config" {
                foreach ($o in @("show", "edit")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Config action: $o")
                    }
                }
            }
            "timer" {
                foreach ($o in @("1m", "5m", "15m", "25m", "45m", "1h", "90s")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Countdown duration: $o")
                    }
                }
            }
            "ping" {
                foreach ($o in @("1.1.1.1", "8.8.8.8", "github.com", "cloudflare.com", "google.com")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Ping target: $o")
                    }
                }
            }
            "cheat" {
                foreach ($o in @("git", "ffmpeg", "tar", "curl", "docker", "python", "regex", "powershell", "ssh", "jq")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Cheatsheet: $o")
                    }
                }
            }
            "barcode" {
                foreach ($o in @("-Format", "128", "39", "-Save", "-NoSave", "-Ascii")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Barcode option: $o")
                    }
                }
            }
            "qr" {
                foreach ($o in @("-Save", "-NoSave", "-Ascii")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "QR option: $o")
                    }
                }
            }
            "pet" {
                foreach ($o in @("boop", "feed", "dance", "sleep")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Saucer pet action: $o")
                    }
                }
            }
            "roll" {
                foreach ($o in @("1d20", "2d20", "1d6", "2d6", "4d6", "1d100")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Dice roll: $o")
                    }
                }
            }
            "clip" {
                foreach ($o in @("show", "save", "clear")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Clipboard action: $o")
                    }
                }
            }
            "serve" {
                foreach ($o in @("8080", "3000", "5173", "8000")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Port: $o")
                    }
                }
            }
            "killport" {
                foreach ($o in @("3000", "5173", "8080", "8000", "5000")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "TCP port: $o")
                    }
                }
            }
            { $_ -in @("shutdown", "poweroff", "restart", "reboot") } {
                foreach ($o in @("cancel", "0", "5", "10", "30", "60")) {
                    if ($o -like "$wordToComplete*") {
                        [System.Management.Automation.CompletionResult]::new($o, $o, "ParameterValue", "Delay (seconds) or cancel: $o")
                    }
                }
            }
        }
    }

    foreach ($cmdName in @("mship", "mothership", "Invoke-MshipCli")) {
        Register-ArgumentCompleter -CommandName $cmdName -ScriptBlock $mshipCompleter
    }

    # 3. Context-aware completer for `dock` (subcommands + docked workspace names)
    $dockCompleter = {
        param($wordToComplete, $commandAst, $cursorPosition)
        $dockSubs = @(
            @("list", "List docked workspaces"),
            @("add",  "Bookmark current or given folder"),
            @("rm",   "Remove a docked workspace"),
            @("code", "Open docked project in VS Code"),
            @("open", "Open docked project in Explorer"),
            @("scan", "Scan a folder for git projects"),
            @("help", "Show dock usage")
        )
        foreach ($s in $dockSubs) {
            if ($s[0] -like "$wordToComplete*") {
                [System.Management.Automation.CompletionResult]::new($s[0], $s[0], "ParameterValue", $s[1])
            }
        }
        try {
            if (Get-Command Read-MshipDock -ErrorAction SilentlyContinue) {
                $d = Read-MshipDock
                foreach ($p in @($d.projects)) {
                    if ($p.name -and ($p.name -like "$wordToComplete*")) {
                        [System.Management.Automation.CompletionResult]::new($p.name, $p.name, "ParameterValue", "Dock: $($p.path)")
                    }
                }
            }
        } catch {}
    }
    foreach ($cmdName in @("dock", "Invoke-MshipDock")) {
        Register-ArgumentCompleter -CommandName $cmdName -ScriptBlock $dockCompleter
    }

    # 4. Context-aware completer for `run-tool` (registered tools.json slugs)
    $toolCompleter = {
        param($wordToComplete, $commandAst, $cursorPosition)
        try {
            if (Get-Command Read-MshipTools -ErrorAction SilentlyContinue) {
                $t = Read-MshipTools
                foreach ($item in @($t.tools)) {
                    if ($item.slug -and ($item.slug -like "$wordToComplete*")) {
                        [System.Management.Automation.CompletionResult]::new($item.slug, $item.slug, "ParameterValue", "$($item.name) - $($item.description)")
                    }
                }
            }
        } catch {}
    }
    foreach ($cmdName in @("run-tool", "Invoke-MshipTool")) {
        Register-ArgumentCompleter -CommandName $cmdName -ScriptBlock $toolCompleter
    }
}
