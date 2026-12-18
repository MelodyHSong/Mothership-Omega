# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Menu.ps1
# Description: Zero-dependency interactive arrow-key terminal menu picker with
#              live type-to-filter support for Møthership Ω.
# ==============================================================================

function Show-MshipMenu {
    param(
        [Parameter(Mandatory)][string]$Title,
        [Parameter(Mandatory)][object[]]$Items,
        [string]$Subtitle = "Up/Down: move  |  Type: filter  |  Enter: select  |  Esc: cancel",
        [int]$MaxVisible = 10
    )

    if (-not $Items -or $Items.Count -eq 0) {
        Write-MshipLine "No items available." -Level Muted
        return $null
    }

    # Normalize items to @{ Label; Detail; Tag; Value }
    $normalized = @()
    foreach ($it in $Items) {
        if ($it -is [string]) {
            $normalized += [PSCustomObject]@{ Label = $it; Detail = ""; Tag = ""; Value = $it }
        } else {
            $lbl = if ($it.PSObject.Properties["Label"]) { [string]$it.Label } elseif ($it.PSObject.Properties["Name"]) { [string]$it.Name } else { [string]$it }
            $det = if ($it.PSObject.Properties["Detail"]) { [string]$it.Detail } elseif ($it.PSObject.Properties["Description"]) { [string]$it.Description } else { "" }
            $tag = if ($it.PSObject.Properties["Tag"]) { [string]$it.Tag } else { "" }
            $val = if ($it.PSObject.Properties["Value"]) { $it.Value } else { $it }
            $normalized += [PSCustomObject]@{ Label = $lbl; Detail = $det; Tag = $tag; Value = $val }
        }
    }

    # Guard for non-interactive hosts (pipes, redirected stdin)
    $isInteractive = $true
    try {
        if ([Console]::IsInputRedirected -or [Console]::IsOutputRedirected) { $isInteractive = $false }
        $null = [Console]::CursorTop
    } catch {
        $isInteractive = $false
    }

    if (-not $isInteractive) {
        $i = 1
        foreach ($n in $normalized) {
            Write-Host ("  [{0}] {1} {2}" -f $i, $n.Label, $n.Detail)
            $i++
        }
        return $null
    }

    $g = $script:MshipGlyphs
    $filter = ""
    $selectedIdx = 0
    $scrollOffset = 0
    $prevLines = 0

    $origCursorVisible = $true
    try {
        $origCursorVisible = [Console]::CursorVisible
        [Console]::CursorVisible = $false
    } catch {}

    # Reserve clean vertical space
    Write-Host ""
    $startTop = [Console]::CursorTop

    try {
        while ($true) {
            $filtered = if ($filter) {
                @($normalized | Where-Object {
                    ($_.Label -like "*$filter*") -or ($_.Detail -like "*$filter*") -or ($_.Tag -like "*$filter*")
                })
            } else {
                $normalized
            }

            if ($filtered.Count -eq 0) {
                $selectedIdx = 0
                $scrollOffset = 0
            } else {
                if ($selectedIdx -ge $filtered.Count) { $selectedIdx = $filtered.Count - 1 }
                if ($selectedIdx -lt 0) { $selectedIdx = 0 }
                if ($selectedIdx -lt $scrollOffset) { $scrollOffset = $selectedIdx }
                if ($selectedIdx -ge ($scrollOffset + $MaxVisible)) { $scrollOffset = $selectedIdx - $MaxVisible + 1 }
            }

            $lines = New-Object System.Collections.Generic.List[string]
            $lines.Add("  " + (Format-MshipText "$($g.Star) $Title" "Gold" -Bold))
            $lines.Add("  " + (Format-MshipText $Subtitle "Muted"))
            if ($filter) {
                $lines.Add("  " + (Format-MshipText "Filter: " "Muted") + (Format-MshipText $filter "Sky" -Bold))
            } else {
                $lines.Add("  " + (Format-MshipText "Filter: (type to search)" "Dim"))
            }
            $lines.Add("")

            if ($filtered.Count -eq 0) {
                $lines.Add("    " + (Format-MshipText "No matching items." "Coral"))
            } else {
                $endIdx = [Math]::Min($filtered.Count - 1, $scrollOffset + $MaxVisible - 1)
                for ($i = $scrollOffset; $i -le $endIdx; $i++) {
                    $item = $filtered[$i]
                    $isSel = ($i -eq $selectedIdx)
                    $tagStr = if ($item.Tag) { "[$($item.Tag)] " } else { "" }
                    $detStr = if ($item.Detail) { "  $($g.Dot) $($item.Detail)" } else { "" }

                    if ($isSel) {
                        $ptr = Format-MshipText "$($g.Omega) >" "Gold" -Bold
                        $lbl = Format-MshipText ($tagStr + $item.Label) "Peach" -Bold
                        $det = Format-MshipText $detStr "Fg"
                        $lines.Add("  $ptr $lbl$det")
                    } else {
                        $lbl = Format-MshipText ($tagStr + $item.Label) "Fg"
                        $det = Format-MshipText $detStr "Dim"
                        $lines.Add("      $lbl$det")
                    }
                }
                if ($filtered.Count -gt $MaxVisible) {
                    $lines.Add("  " + (Format-MshipText ("    ({0}-{1} of {2})" -f ($scrollOffset + 1), ($endIdx + 1), $filtered.Count) "Dim"))
                }
            }

            # Ensure startTop stays within buffer bounds
            $bufH = [Console]::BufferHeight
            $needed = [Math]::Max($lines.Count, $prevLines)
            if (($startTop + $needed) -ge $bufH) {
                $scrollBy = ($startTop + $needed) - $bufH + 1
                for ($s = 0; $s -lt $scrollBy; $s++) { Write-Host "" }
                $startTop = [Math]::Max(0, $startTop - $scrollBy)
            }

            $winW = [Math]::Max(40, [Console]::WindowWidth - 1)
            for ($r = 0; $r -lt $needed; $r++) {
                [Console]::SetCursorPosition(0, $startTop + $r)
                if ($r -lt $lines.Count) {
                    $line = $lines[$r]
                    # Clear trailing chars cleanly with ESC[K
                    [Console]::Write($line + "$([char]27)[K")
                } else {
                    [Console]::Write("$([char]27)[K")
                }
            }
            $prevLines = $lines.Count

            $key = [Console]::ReadKey($true)
            switch ($key.Key) {
                "UpArrow" {
                    if ($filtered.Count -gt 0) {
                        $selectedIdx = if ($selectedIdx -le 0) { $filtered.Count - 1 } else { $selectedIdx - 1 }
                    }
                }
                "DownArrow" {
                    if ($filtered.Count -gt 0) {
                        $selectedIdx = if ($selectedIdx -ge ($filtered.Count - 1)) { 0 } else { $selectedIdx + 1 }
                    }
                }
                "Home" { $selectedIdx = 0 }
                "End"  { if ($filtered.Count -gt 0) { $selectedIdx = $filtered.Count - 1 } }
                "Escape" {
                    [Console]::SetCursorPosition(0, $startTop + $prevLines)
                    Write-Host ""
                    return $null
                }
                "Enter" {
                    [Console]::SetCursorPosition(0, $startTop + $prevLines)
                    Write-Host ""
                    if ($filtered.Count -gt 0) {
                        return $filtered[$selectedIdx].Value
                    }
                    return $null
                }
                "Backspace" {
                    if ($filter.Length -gt 0) {
                        $filter = $filter.Substring(0, $filter.Length - 1)
                        $selectedIdx = 0
                        $scrollOffset = 0
                    }
                }
                default {
                    $ch = $key.KeyChar
                    if (-not [char]::IsControl($ch)) {
                        $filter += $ch
                        $selectedIdx = 0
                        $scrollOffset = 0
                    }
                }
            }
        }
    } finally {
        try { [Console]::CursorVisible = $origCursorVisible } catch {}
    }
}
