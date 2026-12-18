# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Prompt.ps1
# Description: Native pure-PowerShell smart "Ω > " prompt with git, venv,
#              slow-command duration, and subtle exit-status coloring.
# ==============================================================================

$script:MshipLastHistoryId = -1

function Get-MshipShortPath {
    param(
        [string]$FullPath,
        [int]$MaxSegments = 3
    )

    if (-not $FullPath) { return "" }

    $normalized = $FullPath
    if ($HOME -and $normalized.StartsWith($HOME, [System.StringComparison]::OrdinalIgnoreCase)) {
        $rest = $normalized.Substring($HOME.Length)
        if ($rest -eq "" -or $rest.StartsWith("\") -or $rest.StartsWith("/")) {
            $normalized = "~" + $rest
        }
    }

    $normalized = $normalized -replace '/', '\'
    $parts = $normalized.Split('\', [System.StringSplitOptions]::RemoveEmptyEntries)

    if ($MaxSegments -gt 0 -and $parts.Length -gt $MaxSegments) {
        $head = $parts[0]
        $tailCount = [Math]::Max(1, $MaxSegments - 1)
        $tail = $parts[($parts.Length - $tailCount)..($parts.Length - 1)]
        return ($head + "\...\" + ($tail -join "\"))
    }

    return $normalized
}

function Find-MshipGitRoot {
    param([string]$StartPath)

    if (-not $StartPath) { return $null }
    try {
        $dir = New-Object System.IO.DirectoryInfo($StartPath)
        while ($null -ne $dir) {
            if ((Test-Path -LiteralPath (Join-Path $dir.FullName ".git"))) {
                return $dir.FullName
            }
            $dir = $dir.Parent
        }
    } catch {
        return $null
    }
    return $null
}

function Get-MshipGitSegment {
    param([string]$CurrentPath)

    $gitRoot = Find-MshipGitRoot -StartPath $CurrentPath
    if (-not $gitRoot) { return $null }

    $gitCmd = Get-Command git -ErrorAction SilentlyContinue
    if (-not $gitCmd) { return $null }

    try {
        $lines = & $gitCmd.Source -C $CurrentPath status --porcelain=v2 --branch 2>$null
        if ($LASTEXITCODE -ne 0 -or -not $lines) { return $null }

        $branch = ""
        $oid = ""
        $ahead = 0
        $behind = 0
        $hasModified = $false
        $hasStaged = $false
        $hasUntracked = $false

        foreach ($line in $lines) {
            if ($line.StartsWith("# branch.head ")) {
                $branch = $line.Substring(14).Trim()
            } elseif ($line.StartsWith("# branch.oid ")) {
                $oid = $line.Substring(13).Trim()
            } elseif ($line.StartsWith("# branch.ab ")) {
                if ($line -match '\+(\d+)\s+-(\d+)') {
                    $ahead = [int]$Matches[1]
                    $behind = [int]$Matches[2]
                }
            } elseif ($line.StartsWith("? ")) {
                $hasUntracked = $true
            } elseif ($line.StartsWith("1 ") -or $line.StartsWith("2 ") -or $line.StartsWith("u ")) {
                if ($line.Length -ge 4) {
                    $xy = $line.Substring(2, 2)
                    if ($xy[0] -ne '.') { $hasStaged = $true }
                    if ($xy[1] -ne '.') { $hasModified = $true }
                }
            }
        }

        if ($branch -eq "(detached)" -and $oid.Length -ge 7) {
            $branch = "@" + $oid.Substring(0, 7)
        }
        if (-not $branch) { return $null }

        $flags = ""
        if ($hasStaged)    { $flags += "+" }
        if ($hasModified)  { $flags += "*" }
        if ($hasUntracked) { $flags += "?" }

        $ab = ""
        if ($ahead -gt 0)  { $ab += "^$ahead" }
        if ($behind -gt 0) { $ab += "v$behind" }

        $isDirty = ($flags.Length -gt 0)
        $branchColor = if ($isDirty) { "Lavender" } else { "Mint" }

        $text = Format-MshipText $branch $branchColor
        if ($flags) {
            $text += Format-MshipText (" " + $flags) "Gold"
        }
        if ($ab) {
            $text += Format-MshipText (" " + $ab) "Muted"
        }
        return $text
    } catch {
        return $null
    }
}

function Get-MshipVenvSegment {
    if ($env:VIRTUAL_ENV) {
        $name = Split-Path -Path $env:VIRTUAL_ENV -Leaf
        if ($name -eq ".venv" -or $name -eq "venv") {
            $parent = Split-Path -Path (Split-Path -Path $env:VIRTUAL_ENV -Parent) -Leaf
            if ($parent) { $name = "$parent/$name" }
        }
        return Format-MshipText "($name)" "Gold"
    }

    if ($env:CONDA_DEFAULT_ENV -and $env:CONDA_DEFAULT_ENV -ne "base") {
        return Format-MshipText "(conda:$($env:CONDA_DEFAULT_ENV))" "Gold"
    }

    return $null
}

function Get-MshipDurationSegment {
    param([double]$MinSeconds = 2.0)

    try {
        $last = Get-History -Count 1 -ErrorAction SilentlyContinue
        if ($null -eq $last) { return $null }
        if ($last.Id -eq $script:MshipLastHistoryId) { return $null }
        $script:MshipLastHistoryId = $last.Id

        if ($last.EndExecutionTime -and $last.StartExecutionTime) {
            $elapsed = ($last.EndExecutionTime - $last.StartExecutionTime).TotalSeconds
            if ($elapsed -ge $MinSeconds) {
                $label = if ($elapsed -ge 60) {
                    "{0}m{1:0}s" -f [Math]::Floor($elapsed / 60), ($elapsed % 60)
                } else {
                    "{0:0.0}s" -f $elapsed
                }
                return Format-MshipText $label "Muted"
            }
        }
    } catch {
        return $null
    }
    return $null
}

function Get-MshipPromptString {
    param(
        [bool]$LastCommandOk = $true
    )

    $cfg = $script:MshipConfig
    $pCfg = if ($cfg -and $cfg.prompt) { $cfg.prompt } else { @{} }
    $g = $script:MshipGlyphs

    $loc = $executionContext.SessionState.Path.CurrentLocation
    $providerPath = $loc.ProviderPath

    # Update compact Windows Terminal tab badge/title: "Ω <folder>"
    if ($cfg -and $cfg.shell -and $cfg.shell.set_tab_title) {
        try {
            $leaf = Split-Path -Path $providerPath -Leaf
            if (-not $leaf) { $leaf = $providerPath }
            $Host.UI.RawUI.WindowTitle = "$($g.Omega) $leaf"
        } catch {
            # Ignore in non-interactive hosts
        }
    }

    $segments = New-Object System.Collections.Generic.List[string]

    if ($pCfg.show_venv -ne $false) {
        $venvSeg = Get-MshipVenvSegment
        if ($venvSeg) { $segments.Add($venvSeg) }
    }

    if ($pCfg.show_path -ne $false) {
        $maxSeg = if ($pCfg.max_path_segments) { [int]$pCfg.max_path_segments } else { 3 }
        $shortPath = Get-MshipShortPath -FullPath $providerPath -MaxSegments $maxSeg
        $segments.Add((Format-MshipText $shortPath "Peach"))
    }

    if ($pCfg.show_git -ne $false) {
        $gitSeg = Get-MshipGitSegment -CurrentPath $providerPath
        if ($gitSeg) { $segments.Add($gitSeg) }
    }

    if ($pCfg.show_duration -ne $false) {
        $minDur = if ($null -ne $pCfg.min_duration_seconds) { [double]$pCfg.min_duration_seconds } else { 2.0 }
        $durSeg = Get-MshipDurationSegment -MinSeconds $minDur
        if ($durSeg) { $segments.Add($durSeg) }
    }

    $omegaColor = if ($LastCommandOk) { "Gold" } else { "Coral" }
    $omegaMark  = Format-MshipText $g.Omega $omegaColor -Bold
    $chevron    = Format-MshipText ">" "Muted"

    # Trailing space after ">" per style notes ("Ω > "), no "_" next to blinking cursor
    $promptCore = "$omegaMark $chevron "

    if ($segments.Count -eq 0) {
        return $promptCore
    }

    $sep = Format-MshipText (" " + $g.Dot + " ") "Dim"
    $contextLine = [string]::Join($sep, $segments)

    if ($pCfg.layout -eq "two-line") {
        return "`n$contextLine`n$promptCore"
    }

    return "$contextLine  $promptCore"
}

function Register-MshipPrompt {
    $function:global:prompt = {
        $lastOk = $?
        $savedExit = $global:LASTEXITCODE
        try {
            $out = Get-MshipPromptString -LastCommandOk $lastOk
        } finally {
            $global:LASTEXITCODE = $savedExit
        }
        return $out
    }
}
