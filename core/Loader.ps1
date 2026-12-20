# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Loader.ps1
# Description: Auto-discovers and loads drop-in PowerShell and Python modules
#              from ./modules/<slug>/.
# ==============================================================================

$script:MshipLoadedModules = @()

function Get-MshipPythonCommand {
    foreach ($candidate in @("python", "py")) {
        $cmd = Get-Command $candidate -ErrorAction SilentlyContinue
        if ($cmd) { return $cmd.Source }
    }
    return $null
}

function Register-MshipPythonCommand {
    param(
        [Parameter(Mandatory)][string]$CommandName,
        [Parameter(Mandatory)][string]$ScriptPath,
        [string[]]$Aliases = @()
    )

    # Create a clean global PowerShell function wrapper that forwards all args to Python
    $escapedScript = $ScriptPath.Replace("'", "''")
    $body = @"
param([Parameter(ValueFromRemainingArguments = `$true)][object[]]`$RemainingArgs)
`$py = Get-Command python -ErrorAction SilentlyContinue
if (-not `$py) { `$py = Get-Command py -ErrorAction SilentlyContinue }
if (-not `$py) {
    Write-Error "[Mothership] Python was not found in PATH for module command '$CommandName'."
    return
}
`$prevUtf8 = `$env:PYTHONUTF8
`$prevIo   = `$env:PYTHONIOENCODING
`$env:PYTHONUTF8 = "1"
`$env:PYTHONIOENCODING = "utf-8"
try {
    & `$py.Source '$escapedScript' @RemainingArgs
} finally {
    `$env:PYTHONUTF8 = `$prevUtf8
    `$env:PYTHONIOENCODING = `$prevIo
}
"@
    $sb = [ScriptBlock]::Create($body)
    Set-Item -Path "Function:\global:$CommandName" -Value $sb -Force

    foreach ($alias in $Aliases) {
        if ($alias -and ($alias -ne $CommandName)) {
            $existing = Get-Alias -Name $alias -ErrorAction SilentlyContinue
            if ($existing -and ($existing.Options -band [System.Management.Automation.ScopedItemOptions]::AllScope)) {
                Set-Alias -Name $alias -Value $CommandName -Scope Global -Option AllScope -Force
            } else {
                Set-Alias -Name $alias -Value $CommandName -Scope Global -Force
            }
        }
    }
}

function Load-MshipModules {
    param(
        [string]$RootPath = $script:MshipRoot
    )

    $script:MshipLoadedModules = @()
    $cfg = $script:MshipConfig
    if ($cfg -and $cfg.modules -and ($cfg.modules.auto_load -eq $false)) {
        return $script:MshipLoadedModules
    }

    $disabled = @()
    if ($cfg -and $cfg.modules -and $cfg.modules.disabled) {
        $disabled = @($cfg.modules.disabled)
    }

    $moduleRoots = @()
    $builtInDir = Join-Path $RootPath "modules"
    if (Test-Path -LiteralPath $builtInDir) { $moduleRoots += $builtInDir }

    if ($env:LOCALAPPDATA) {
        $userModulesDir = Join-Path (Join-Path $env:LOCALAPPDATA "MothershipOmega") "modules"
        if ((Test-Path -LiteralPath $userModulesDir) -and ($userModulesDir -ne $builtInDir)) {
            $moduleRoots += $userModulesDir
        }
    }

    if ($moduleRoots.Count -eq 0) {
        return $script:MshipLoadedModules
    }

    $folders = @()
    foreach ($mRoot in $moduleRoots) {
        $folders += @(Get-ChildItem -LiteralPath $mRoot -Directory | Sort-Object Name)
    }
    foreach ($folder in $folders) {
        $slug = $folder.Name
        if ($slug.StartsWith("_") -or $slug.StartsWith(".")) { continue }

        $manifestPath = Join-Path $folder.FullName "module.json"
        $meta = [ordered]@{
            slug        = $slug
            name        = $slug
            runtime     = "powershell"
            version     = "1.0.0"
            description = ""
            commands    = @()
            status      = "loaded"
            path        = $folder.FullName
        }

        if ($disabled -contains $slug) {
            $meta.status = "disabled"
            $script:MshipLoadedModules += [PSCustomObject]$meta
            continue
        }

        try {
            if (Test-Path -LiteralPath $manifestPath) {
                $raw = [System.IO.File]::ReadAllText($manifestPath, [System.Text.Encoding]::UTF8)
                $manifest = $raw | ConvertFrom-Json

                if ($manifest.name)        { $meta.name        = [string]$manifest.name }
                if ($manifest.version)     { $meta.version     = [string]$manifest.version }
                if ($manifest.description) { $meta.description = [string]$manifest.description }
                if ($manifest.runtime)     { $meta.runtime     = ([string]$manifest.runtime).ToLowerInvariant() }

                if ($manifest.enabled -eq $false) {
                    $meta.status = "disabled"
                    $script:MshipLoadedModules += [PSCustomObject]$meta
                    continue
                }

                $entryFile = if ($manifest.entry) { Join-Path $folder.FullName $manifest.entry } else { $null }

                if ($meta.runtime -eq "python") {
                    if (-not $entryFile -or -not (Test-Path -LiteralPath $entryFile)) {
                        throw "Python entry script not found: $entryFile"
                    }
                    $cmdName = if ($manifest.command) { [string]$manifest.command } else { $slug }
                    $aliases = if ($manifest.aliases) { @($manifest.aliases) } else { @() }
                    Register-MshipPythonCommand -CommandName $cmdName -ScriptPath $entryFile -Aliases $aliases
                    $meta.commands = @($cmdName) + $aliases
                } else {
                    # PowerShell manifest module
                    if (-not $entryFile) {
                        $cand = Get-ChildItem -LiteralPath $folder.FullName -File | Where-Object { $_.Extension -in ".psm1", ".ps1" } | Select-Object -First 1
                        if ($cand) { $entryFile = $cand.FullName }
                    }
                    if (-not $entryFile -or -not (Test-Path -LiteralPath $entryFile)) {
                        throw "PowerShell entry file not found in $slug"
                    }
                    if ($entryFile.EndsWith(".psm1", [System.StringComparison]::OrdinalIgnoreCase)) {
                        $imported = Import-Module -Name $entryFile -Global -Force -DisableNameChecking -PassThru
                        $exported = @($imported.ExportedFunctions.Keys) + @($imported.ExportedAliases.Keys)
                        if ($manifest.commands) {
                            $meta.commands = @($manifest.commands)
                        } else {
                            $meta.commands = $exported
                        }
                    } else {
                        . $entryFile
                        if ($manifest.commands) { $meta.commands = @($manifest.commands) }
                    }
                }
            } else {
                # Zero-config drop-in folder: auto-load .psm1 or .ps1 files
                $psFiles = Get-ChildItem -LiteralPath $folder.FullName -File | Where-Object { $_.Extension -in ".psm1", ".ps1" }
                $cmds = @()
                foreach ($f in $psFiles) {
                    if ($f.Extension -eq ".psm1") {
                        $imported = Import-Module -Name $f.FullName -Global -Force -DisableNameChecking -PassThru
                        $cmds += @($imported.ExportedFunctions.Keys) + @($imported.ExportedAliases.Keys)
                    } else {
                        . $f.FullName
                    }
                }
                $meta.commands = $cmds
            }
        } catch {
            $meta.status = "error: $($_.Exception.Message)"
            Write-Warning "[Mothership] Failed to load module '$slug': $($_.Exception.Message)"
        }

        $script:MshipLoadedModules += [PSCustomObject]$meta
    }

    return $script:MshipLoadedModules
}

function Get-MshipLoadedModules {
    return $script:MshipLoadedModules
}
