# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/core-commands/core-commands.psm1
# Description: Built-in mship / mothership CLI for managing Møthership Ω.
# ==============================================================================

function Show-MshipHelp {
    $g = Get-MshipGlyphs
    $brand = Format-MshipText "$($g.Omega) >_" "Gold" -Bold
    $title = Format-MshipText $g.BrandTitle "Fg" -Bold
    $star  = Format-MshipText $g.Star "Gold"

    Write-Host ""
    Write-Host "  $brand  $title  $star"
    Write-Host ("  " + (Format-MshipText "Cozy alien PowerShell development workbench" "Muted"))
    Write-Host ""

    $coreRows = @(
        @("mship deck  (or gui)",           "Open the Friendly ISE Command Deck GUI"),
        @("mship overlay [start|stop|drag]","Control the floating clickthrough Telemetry Overlay"),
        @("mship startup [status|on|off]",  "Manage Run-at-Windows-Startup entries"),
        @("mship launch",                   "Interactive Universal Tool Launchpad (.ps1/.py/.bat/.exe)"),
        @("mship status",                   "Show the compact Workspace HUD"),
        @("mship theme [preset]",           "Switch warm-cosmic theme preset & sync Windows Terminal"),
        @("mship modules",                  "List discovered PowerShell & Python modules"),
        @("mship reload",                   "Hot-reload config, prompt, theme, and modules"),
        @("mship prompt [single|two-line]", "Switch prompt layout and save to config.json"),
        @("mship hud [minimal|hud|off]",    "Choose startup greeting style"),
        @("mship new-module <slug> [--py]", "Scaffold a drop-in PowerShell or Python module"),
        @("mship config [edit]",            "Show or open config.json"),
        @("mship doctor",                   "Run environment & toolchain telemetry check"),
        @("mship root",                     "Jump to the $($g.BrandTitle) home folder"),
        @("mship version",                  "Display version and runtime info")
    )

    foreach ($row in $coreRows) {
        $cmd  = Format-MshipText ($row[0].PadRight(33)) "Peach"
        $desc = Format-MshipText $row[1] "Fg"
        Write-Host "  $cmd $desc"
    }

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Everyday Utility Bays" "Gold" -Bold))
    $bayRows = @(
        @("Utilities", "ports, path-list, sizes, search, clean-cache, open-here, clip-path, myip"),
        @("Projects",  "dock (menu / jump / add / scan / code / open), forge (template scaffolder)"),
        @("Git & Py",  "gs, gl, gnew, gquick, gundo  |  vact, vnew, vinfo  |  run-tool, snip")
    )
    foreach ($b in $bayRows) {
        Write-Host ("  {0} {1}" -f (Format-MshipText ($b[0].PadRight(11)) "Sky"), (Format-MshipText $b[1] "Muted"))
    }
    Write-Host ""
}

function Show-MshipModules {
    $g = Get-MshipGlyphs
    $mods = @(Get-MshipLoadedModules)

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Loaded Modules ($($mods.Count))" "Gold" -Bold))
    Write-Host ""

    if ($mods.Count -eq 0) {
        Write-MshipLine "No modules found in ./modules." -Level Muted
        Write-Host ""
        return
    }

    foreach ($m in $mods) {
        $rtTag = if ($m.runtime -eq "python") {
            Format-MshipText "[PY]" "Sky"
        } else {
            Format-MshipText "[PS]" "Lavender"
        }

        $statusMark = if ($m.status -eq "loaded") {
            Format-MshipText $g.Check "Mint"
        } elseif ($m.status -eq "disabled") {
            Format-MshipText $g.Dot "Muted"
        } else {
            Format-MshipText $g.Cross "Coral"
        }

        $slugLabel = Format-MshipText ($m.slug.PadRight(18)) "Peach"
        $cmds = if ($m.commands -and $m.commands.Count -gt 0) {
            Format-MshipText ("(" + ($m.commands -join ", ") + ")") "Muted"
        } else { "" }

        Write-Host "  $statusMark $rtTag $slugLabel $cmds"
        if ($m.description) {
            Write-Host ("        " + (Format-MshipText $m.description "Dim"))
        }
        if ($m.status -like "error:*") {
            Write-Host ("        " + (Format-MshipText $m.status "Coral"))
        }
    }
    Write-Host ""
}

function Start-MshipDeckGui {
    param([switch]$Console)

    $root = Get-MshipRoot
    $deckPy = Join-Path $root "deck.py"
    if (-not (Test-Path -LiteralPath $deckPy)) {
        Write-MshipLine "Command Deck GUI not found at: $deckPy" -Level Error
        return
    }

    $pyExe = $null
    if (-not $Console) {
        $pyw = Get-Command pythonw -ErrorAction SilentlyContinue
        if ($pyw) { $pyExe = $pyw.Source }
    }
    if (-not $pyExe) {
        $py = Get-Command python -ErrorAction SilentlyContinue
        if ($py) { $pyExe = $py.Source }
    }
    if (-not $pyExe) {
        Write-MshipLine "Python not found in PATH." -Level Error
        return
    }

    Start-Process -FilePath $pyExe -ArgumentList @("`"$deckPy`"") -WorkingDirectory $root
    Write-MshipLine "Launched M$(([char]0x00F8))thership $(([char]0x03A9)) Command Deck." -Level Ok
}

function New-MshipModuleScaffold {
    param(
        [Parameter(Mandatory)][string]$Slug,
        [switch]$Python
    )

    $cleanSlug = ($Slug.Trim().ToLowerInvariant() -replace '[^a-z0-9\-_]', '-')
    if (-not $cleanSlug) {
        Write-MshipLine "Please provide a valid ASCII module name (e.g. 'git-tools')." -Level Error
        return
    }

    $root = Get-MshipRoot
    $targetDir = Join-Path (Join-Path $root "modules") $cleanSlug

    if (Test-Path -LiteralPath $targetDir) {
        Write-MshipLine "Module '$cleanSlug' already exists at: $targetDir" -Level Warn
        return
    }

    New-Item -ItemType Directory -Path $targetDir -Force | Out-Null
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)

    if ($Python) {
        $entryFile = ($cleanSlug -replace '-', '_') + ".py"
        $manifest = [ordered]@{
            name        = $cleanSlug
            version     = "0.1.0"
            runtime     = "python"
            entry       = $entryFile
            command     = $cleanSlug
            aliases     = @()
            enabled     = $true
            description = "Custom Python module for Mothership."
        } | ConvertTo-Json -Depth 4

        $pyTemplate = @"
#!/usr/bin/env python3
"""Drop-in Python module '$cleanSlug' for Møthership Ω."""

import sys


def main(argv=None):
    args = argv if argv is not None else sys.argv[1:]
    print(f"☆ [{cleanSlug_placeholder}] Ready! Args: {args}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
"@ -replace '\{cleanSlug_placeholder\}', $cleanSlug

        [System.IO.File]::WriteAllText((Join-Path $targetDir "module.json"), $manifest + [Environment]::NewLine, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $targetDir $entryFile), $pyTemplate + [Environment]::NewLine, $utf8NoBom)
        Write-MshipLine "Created Python module '$cleanSlug' in modules\$cleanSlug\" -Level Ok
    } else {
        $entryFile = "$cleanSlug.psm1"
        $fnName = "Invoke-" + (($cleanSlug -split '[-_]' | ForEach-Object {
            if ($_.Length -gt 0) { $_.Substring(0, 1).ToUpperInvariant() + $_.Substring(1) }
        }) -join '')

        $manifest = [ordered]@{
            name        = $cleanSlug
            version     = "0.1.0"
            runtime     = "powershell"
            entry       = $entryFile
            enabled     = $true
            description = "Custom PowerShell module for Mothership."
            commands    = @($cleanSlug)
        } | ConvertTo-Json -Depth 4

        $psTemplate = @"
# Drop-in PowerShell module '$cleanSlug' for Mothership

function $fnName {
    param([Parameter(ValueFromRemainingArguments = `$true)][object[]]`$Args)
    Write-MshipLine "[$cleanSlug] Ready! Args: `$(`$Args -join ' ')" -Level Info
}

Set-Alias -Name '$cleanSlug' -Value '$fnName' -Scope Global -Force
Export-ModuleMember -Function '$fnName' -Alias '$cleanSlug'
"@

        [System.IO.File]::WriteAllText((Join-Path $targetDir "module.json"), $manifest + [Environment]::NewLine, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $targetDir $entryFile), $psTemplate + [Environment]::NewLine, $utf8NoBom)
        Write-MshipLine "Created PowerShell module '$cleanSlug' in modules\$cleanSlug\" -Level Ok
    }

    Reload-Mothership
}

function Invoke-MshipCli {
    param(
        [Parameter(Position = 0)][string]$Subcommand = "help",
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$Rest
    )

    $cmd = if ($Subcommand) { $Subcommand.ToLowerInvariant() } else { "help" }

    switch ($cmd) {
        "help"    { Show-MshipHelp }
        "-h"      { Show-MshipHelp }
        "--help"  { Show-MshipHelp }
        "modules" { Show-MshipModules }
        "mods"    { Show-MshipModules }
        "status"  { Show-MshipHud }
        "reload"  { Reload-Mothership }
        "deck"    { Start-MshipDeckGui -Console:($Rest -contains "--console") }
        "gui"     { Start-MshipDeckGui -Console:($Rest -contains "--console") }
        "overlay" {
            $root = Get-MshipRoot
            $ovPy = Join-Path $root "overlay.py"
            $pidFile = Join-Path $env:LOCALAPPDATA "MothershipOmega\overlay.pid"
            $sub = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "start" }

            $runningPid = $null
            if (Test-Path -LiteralPath $pidFile) {
                try {
                    $pVal = [int](Get-Content -LiteralPath $pidFile -Raw).Trim()
                    if (Get-Process -Id $pVal -ErrorAction SilentlyContinue) { $runningPid = $pVal }
                } catch {}
            }

            switch ($sub) {
                "stop" {
                    if ($runningPid) {
                        Stop-Process -Id $runningPid -Force -ErrorAction SilentlyContinue
                        Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue
                        Write-MshipLine "Stopped Telemetry Overlay (PID $runningPid)." -Level Ok
                    } else {
                        Write-MshipLine "Telemetry Overlay is not currently running." -Level Muted
                    }
                }
                "drag" {
                    $cfg = Get-MshipActiveConfig
                    $cfg.overlay.clickthrough = $false
                    Save-MshipConfig -Config $cfg
                    Write-MshipLine "Overlay clickthrough unlocked — drag it anywhere, then run 'mship overlay lock'." -Level Ok
                }
                "unlock" {
                    $cfg = Get-MshipActiveConfig
                    $cfg.overlay.clickthrough = $false
                    Save-MshipConfig -Config $cfg
                    Write-MshipLine "Overlay clickthrough unlocked — drag it anywhere, then run 'mship overlay lock'." -Level Ok
                }
                "lock" {
                    $cfg = Get-MshipActiveConfig
                    $cfg.overlay.clickthrough = $true
                    Save-MshipConfig -Config $cfg
                    Write-MshipLine "Overlay clickthrough locked." -Level Ok
                }
                "monitor" {
                    if ($Rest.Count -ge 2) {
                        $mNum = [int]$Rest[1]
                        $cfg = Get-MshipActiveConfig
                        $cfg.overlay.monitor = [Math]::Max(0, $mNum - 1)
                        Save-MshipConfig -Config $cfg
                        Write-MshipLine "Overlay assigned to Monitor $mNum (live-updating)." -Level Ok
                    } else {
                        Write-MshipLine "Usage: mship overlay monitor <1|2|3>" -Level Warn
                    }
                }
                "status" {
                    $cfg = Get-MshipActiveConfig
                    $st = if ($runningPid) { "RUNNING (PID $runningPid)" } else { "STOPPED" }
                    Write-MshipLine "Overlay: $st | Monitor $([int]$cfg.overlay.monitor + 1) | $($cfg.overlay.anchor) | $($cfg.overlay.size) | clickthrough=$($cfg.overlay.clickthrough)" -Level Info
                }
                default {
                    if ($runningPid) {
                        Write-MshipLine "Telemetry Overlay is already running (PID $runningPid). Use 'mship overlay stop' or 'mship deck'." -Level Info
                    } else {
                        $pyw = Get-Command pythonw -ErrorAction SilentlyContinue
                        $pyExe = if ($pyw) { $pyw.Source } else { (Get-Command python).Source }
                        Start-Process -FilePath $pyExe -ArgumentList @("`"$ovPy`"") -WorkingDirectory $root
                        Write-MshipLine "Launched M$(([char]0x00F8))thership $(([char]0x03A9)) Telemetry Overlay." -Level Ok
                    }
                }
            }
        }
        "startup" {
            $root = Get-MshipRoot
            $setupPy = Join-Path $root "setup_integration.py"
            $py = Get-Command python -ErrorAction SilentlyContinue
            $sub = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "status" }
            $cfg = Get-MshipActiveConfig

            if ($sub -eq "on") {
                $cfg.startup.enabled = $true
                Save-MshipConfig -Config $cfg
                if ($py) { & $py.Source $setupPy --sync-startup }
            } elseif ($sub -eq "off") {
                $cfg.startup.enabled = $false
                Save-MshipConfig -Config $cfg
                if ($py) { & $py.Source $setupPy --sync-startup }
            } else {
                Write-MshipLine "Startup enabled: $($cfg.startup.enabled) (overlay=$($cfg.startup.launch_overlay), deck=$($cfg.startup.launch_deck), terminal=$($cfg.startup.launch_terminal))" -Level Info
                Write-MshipLine "Use 'mship startup on', 'mship startup off', or configure in 'mship deck'." -Level Muted
            }
        }
        "launch"  {
            if (Get-Command run-tool -ErrorAction SilentlyContinue) {
                if ($Rest -and $Rest.Count -gt 0) {
                    $extra = if ($Rest.Count -gt 1) { $Rest[1..($Rest.Count - 1)] } else { @() }
                    run-tool ([string]$Rest[0]) @extra
                } else {
                    run-tool
                }
            } else {
                Write-MshipLine "Universal Tools module is not loaded." -Level Warn
            }
        }
        "theme" {
            $themes = @(Get-MshipThemes)
            if (-not $Rest -or $Rest.Count -eq 0) {
                $menuItems = @()
                foreach ($t in $themes) {
                    $tag = if ($t.Active) { "ACTIVE" } else { "THEME" }
                    $menuItems += [PSCustomObject]@{
                        Label  = "$($t.Label) ($($t.Name))"
                        Detail = $t.Description
                        Tag    = $tag
                        Value  = $t.Name
                    }
                }
                $chosen = Show-MshipMenu -Title "Select Warm Cosmic Theme" -Items $menuItems
                if ($chosen) {
                    $null = Set-MshipTheme -Name $chosen -SyncTerminal
                }
            } else {
                $arg = ([string]$Rest[0]).ToLowerInvariant()
                if ($arg -eq "list") {
                    Write-Host ""
                    foreach ($t in $themes) {
                        $mark = if ($t.Active) { Format-MshipText ([string][char]0x2606) "Gold" } else { " " }
                        Write-Host ("  {0} {1}  {2}" -f $mark, (Format-MshipText ($t.Name.PadRight(20)) "Peach" -Bold), (Format-MshipText $t.Description "Muted"))
                    }
                    Write-Host ""
                } else {
                    $null = Set-MshipTheme -Name $arg -SyncTerminal
                }
            }
        }
        "hud" {
            $mode = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "" }
            $cfg = Get-MshipActiveConfig
            if ($mode -in @("minimal", "hud")) {
                $cfg.shell.show_greeting = $true
                $cfg.shell.greeting_style = $mode
                Save-MshipConfig -Config $cfg
                Write-MshipLine "Startup greeting set to '$mode'." -Level Ok
            } elseif ($mode -eq "off") {
                $cfg.shell.show_greeting = $false
                Save-MshipConfig -Config $cfg
                Write-MshipLine "Startup greeting disabled." -Level Ok
            } else {
                Show-MshipHud
            }
        }
        "prompt" {
            $mode = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "" }
            $cfg = Get-MshipActiveConfig
            if ($mode -in @("single", "two-line")) {
                $cfg.prompt.layout = $mode
                Save-MshipConfig -Config $cfg
                Reload-Mothership
                Write-MshipLine "Prompt layout set to '$mode'." -Level Ok
            } else {
                Write-MshipLine "Current prompt layout: '$($cfg.prompt.layout)'. Use 'mship prompt single' or 'mship prompt two-line'." -Level Info
            }
        }
        "new-module" {
            $slug = $null
            $isPy = $false
            foreach ($arg in $Rest) {
                $s = [string]$arg
                if ($s -in @("--python", "--py", "-python", "-py")) {
                    $isPy = $true
                } elseif (-not $slug) {
                    $slug = $s
                }
            }
            if (-not $slug) {
                Write-MshipLine "Usage: mship new-module <slug> [--python]" -Level Warn
                return
            }
            New-MshipModuleScaffold -Slug $slug -Python:$isPy
        }
        "config" {
            $root = Get-MshipRoot
            $cfgPath = Join-Path $root "config.json"
            $action = if ($Rest -and $Rest.Count -gt 0) { ([string]$Rest[0]).ToLowerInvariant() } else { "show" }
            if ($action -eq "edit") {
                if (Get-Command code -ErrorAction SilentlyContinue) {
                    & code $cfgPath
                } else {
                    Start-Process notepad.exe -ArgumentList "`"$cfgPath`""
                }
                Write-MshipLine "Opened $cfgPath" -Level Ok
            } else {
                Write-Host ""
                Write-MshipLine "Config: $cfgPath" -Level Info
                Write-Host (Get-Content -LiteralPath $cfgPath -Raw)
            }
        }
        "doctor" {
            if (Get-Command mship-doctor -ErrorAction SilentlyContinue) {
                & mship-doctor @Rest
            } else {
                Write-MshipLine "Doctor module is not loaded. Run 'mship modules' to check status." -Level Warn
            }
        }
        "root" {
            $root = Get-MshipRoot
            Set-Location -LiteralPath $root
            Write-MshipLine "Docked at $root" -Level Ok
        }
        "version" {
            $g = Get-MshipGlyphs
            $cfg = Get-MshipActiveConfig
            $ver = if ($cfg -and $cfg.version) { $cfg.version } else { "1.0.0" }
            Write-MshipLine "$($g.BrandTitle) v$ver  $($g.Dot)  PowerShell $($PSVersionTable.PSVersion)" -Level Info
        }
        default {
            Write-MshipLine "Unknown command '$Subcommand'. Run 'mship help' to see available commands." -Level Warn
        }
    }
}

Set-Alias -Name "mship" -Value "Invoke-MshipCli" -Scope Global -Force
Set-Alias -Name "mothership" -Value "Invoke-MshipCli" -Scope Global -Force

Export-ModuleMember -Function @(
    "Invoke-MshipCli",
    "Show-MshipHelp",
    "Show-MshipModules",
    "Start-MshipDeckGui",
    "New-MshipModuleScaffold"
) -Alias @("mship", "mothership")
