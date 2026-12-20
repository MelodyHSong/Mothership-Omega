# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/utils/utils.psm1
# Description: Friendly everyday Windows & developer utilities for Møthership Ω.
# ==============================================================================

function Get-MshipPorts {
    param(
        [Parameter(Position = 0)][int]$Port = 0,
        [switch]$Kill
    )

    $g = Get-MshipGlyphs
    Write-Host ""

    $listeners = @()
    try {
        $conns = Get-NetTCPConnection -State Listen -ErrorAction Stop
        foreach ($c in $conns) {
            if ($Port -gt 0 -and $c.LocalPort -ne $Port) { continue }
            $procName = ""
            try { $procName = (Get-Process -Id $c.OwningProcess -ErrorAction Stop).ProcessName } catch { $procName = "system" }
            $listeners += [PSCustomObject]@{
                Port    = $c.LocalPort
                PID     = $c.OwningProcess
                Process = $procName
                Address = $c.LocalAddress
            }
        }
    } catch {
        # Fallback to netstat if Get-NetTCPConnection is restricted
        $raw = netstat -ano -p tcp 2>$null | Select-String "LISTENING"
        foreach ($line in $raw) {
            $cols = ($line.ToString().Trim() -split '\s+')
            if ($cols.Count -ge 5 -and $cols[1] -match ':(\d+)$') {
                $p = [int]$Matches[1]
                if ($Port -gt 0 -and $p -ne $Port) { continue }
                $pidVal = [int]$cols[4]
                $procName = ""
                try { $procName = (Get-Process -Id $pidVal -ErrorAction Stop).ProcessName } catch { $procName = "system" }
                $listeners += [PSCustomObject]@{
                    Port    = $p
                    PID     = $pidVal
                    Process = $procName
                    Address = $cols[1]
                }
            }
        }
    }

    $listeners = @($listeners | Sort-Object Port, PID -Unique)
    if ($listeners.Count -eq 0) {
        $msg = if ($Port -gt 0) { "Nothing is listening on port $Port." } else { "No listening TCP ports found." }
        Write-MshipLine $msg -Level Muted
        Write-Host ""
        return
    }

    if ($Kill) {
        if ($Port -le 0) {
            Write-MshipLine "Specify a port to stop, e.g.: ports 8000 -Kill" -Level Warn
            Write-Host ""
            return
        }
        $pids = @($listeners | Select-Object -ExpandProperty PID -Unique)
        foreach ($pidVal in $pids) {
            try {
                $pObj = Get-Process -Id $pidVal -ErrorAction Stop
                Stop-Process -Id $pidVal -Force -ErrorAction Stop
                Write-MshipLine "Stopped '$($pObj.ProcessName)' (PID $pidVal) on port $Port." -Level Ok
            } catch {
                Write-MshipLine "Could not stop PID ${pidVal}: $($_.Exception.Message)" -Level Error
            }
        }
        Write-Host ""
        return
    }

    Write-Host ("  " + (Format-MshipText "$($g.Star) Listening Ports ($($listeners.Count))" "Gold" -Bold))
    Write-Host ""
    foreach ($item in $listeners) {
        $pStr = Format-MshipText (":" + $item.Port.ToString().PadRight(6)) "Peach" -Bold
        $proc = Format-MshipText ($item.Process.PadRight(22)) "Fg"
        $pidS = Format-MshipText ("PID " + $item.PID.ToString().PadRight(7)) "Sky"
        $addr = Format-MshipText $item.Address "Dim"
        Write-Host "  $pStr $proc $pidS $addr"
    }
    Write-Host ""
}

function Get-MshipPathList {
    $g = Get-MshipGlyphs
    $entries = @($env:PATH -split ';' | Where-Object { $_.Trim() -ne '' })
    $seen = @{}

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) PATH Inspector ($($entries.Count) entries)" "Gold" -Bold))
    Write-Host ""

    $idx = 1
    foreach ($entry in $entries) {
        $clean = $entry.Trim()
        $key = $clean.TrimEnd('\').ToLowerInvariant()
        $exists = Test-Path -LiteralPath $clean -ErrorAction SilentlyContinue
        $isDup = $seen.ContainsKey($key)
        $seen[$key] = $true

        $num = Format-MshipText ("{0,2}." -f $idx) "Dim"
        if (-not $exists) {
            $mark = Format-MshipText $g.Cross "Coral" -Bold
            $txt  = Format-MshipText $clean "Coral"
            $tag  = Format-MshipText " (missing)" "Coral"
            Write-Host "  $num $mark $txt$tag"
        } elseif ($isDup) {
            $mark = Format-MshipText "!" "Gold"
            $txt  = Format-MshipText $clean "Muted"
            $tag  = Format-MshipText " (duplicate)" "Gold"
            Write-Host "  $num $mark $txt$tag"
        } else {
            $mark = Format-MshipText $g.Check "Mint"
            $txt  = Format-MshipText $clean "Fg"
            Write-Host "  $num $mark $txt"
        }
        $idx++
    }
    Write-Host ""
}

function Format-MshipBytes {
    param([double]$Bytes)
    if ($Bytes -ge 1GB) { return ("{0:0.0} GB" -f ($Bytes / 1GB)) }
    if ($Bytes -ge 1MB) { return ("{0:0.0} MB" -f ($Bytes / 1MB)) }
    if ($Bytes -ge 1KB) { return ("{0:0.0} KB" -f ($Bytes / 1KB)) }
    return ("{0:0} B" -f $Bytes)
}

function Get-MshipSizes {
    param(
        [Parameter(Position = 0)][string]$Path = ".",
        [int]$Top = 12
    )

    $g = Get-MshipGlyphs
    $target = (Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue)
    if (-not $target) {
        Write-MshipLine "Path not found: $Path" -Level Error
        return
    }
    $rootPath = $target.ProviderPath

    $items = @()
    $children = Get-ChildItem -LiteralPath $rootPath -Force -ErrorAction SilentlyContinue
    foreach ($child in $children) {
        $bytes = 0
        if ($child.PSIsContainer) {
            $measure = Get-ChildItem -LiteralPath $child.FullName -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum
            if ($measure -and $measure.Sum) { $bytes = [double]$measure.Sum }
        } else {
            $bytes = [double]$child.Length
        }
        $items += [PSCustomObject]@{
            Name  = $child.Name + $(if ($child.PSIsContainer) { "\" } else { "" })
            Bytes = $bytes
            IsDir = $child.PSIsContainer
        }
    }

    $sorted = @($items | Sort-Object Bytes -Descending | Select-Object -First $Top)
    if ($sorted.Count -eq 0) {
        Write-MshipLine "Directory is empty: $rootPath" -Level Muted
        return
    }

    $maxBytes = [Math]::Max(1.0, [double]$sorted[0].Bytes)
    $totalBytes = ($items | Measure-Object -Property Bytes -Sum).Sum

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Disk Sizes" "Gold" -Bold) + "  " + (Format-MshipText "$rootPath  ($((Format-MshipBytes $totalBytes)) total)" "Muted"))
    Write-Host ""

    $barWidth = 18
    foreach ($it in $sorted) {
        $filled = [int][Math]::Round(($it.Bytes / $maxBytes) * $barWidth)
        if ($it.Bytes -gt 0 -and $filled -eq 0) { $filled = 1 }
        $bar = (Format-MshipText ($g.BarFull * $filled) "Peach") + (Format-MshipText ($g.BarLight * ($barWidth - $filled)) "Dim")
        $sz  = Format-MshipText ((Format-MshipBytes $it.Bytes).PadLeft(9)) "Gold"
        $nmColor = if ($it.IsDir) { "Sky" } else { "Fg" }
        $nm  = Format-MshipText $it.Name $nmColor
        Write-Host "  $sz  $bar  $nm"
    }
    Write-Host ""
}

function Search-MshipFiles {
    param(
        [Parameter(Mandatory, Position = 0)][string]$Pattern,
        [Parameter(Position = 1)][string]$Path = ".",
        [int]$MaxMatches = 60
    )

    $g = Get-MshipGlyphs
    $target = Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $target) {
        Write-MshipLine "Path not found: $Path" -Level Error
        return
    }
    $rootPath = $target.ProviderPath
    $skipDirs = @('\.git\', '\node_modules\', '\.venv\', '\venv\', '\__pycache__\', '\dist\', '\build\')
    $skipExts = @('.png', '.jpg', '.jpeg', '.gif', '.ico', '.exe', '.dll', '.zip', '.pdf', '.pyc', '.woff', '.ttf')

    $files = Get-ChildItem -LiteralPath $rootPath -Recurse -File -ErrorAction SilentlyContinue | Where-Object {
        $full = $_.FullName
        $ext = $_.Extension.ToLowerInvariant()
        if ($skipExts -contains $ext) { return $false }
        foreach ($sd in $skipDirs) {
            if ($full.IndexOf($sd, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) { return $false }
        }
        return $true
    }

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Search '$Pattern'" "Gold" -Bold) + "  " + (Format-MshipText $rootPath "Muted"))
    Write-Host ""

    $count = 0
    foreach ($f in $files) {
        if ($count -ge $MaxMatches) { break }
        $hits = Select-String -LiteralPath $f.FullName -Pattern $Pattern -SimpleMatch -ErrorAction SilentlyContinue
        foreach ($h in $hits) {
            if ($count -ge $MaxMatches) { break }
            $rel = $f.FullName
            if ($rel.StartsWith($rootPath, [System.StringComparison]::OrdinalIgnoreCase)) {
                $rel = $rel.Substring($rootPath.Length).TrimStart('\')
            }
            $loc = Format-MshipText ("{0}:{1}" -f $rel, $h.LineNumber) "Peach"
            $lineTxt = $h.Line.Trim()
            if ($lineTxt.Length -gt 110) { $lineTxt = $lineTxt.Substring(0, 107) + "..." }
            Write-Host "  $loc  $(Format-MshipText $lineTxt 'Fg')"
            $count++
        }
    }

    if ($count -eq 0) {
        Write-MshipLine "No matches found for '$Pattern'." -Level Muted
    } elseif ($count -ge $MaxMatches) {
        Write-Host ""
        Write-MshipLine "Showing first $MaxMatches matches (pass -MaxMatches to expand)." -Level Muted
    }
    Write-Host ""
}

function Clear-MshipCache {
    param(
        [Parameter(Position = 0)][string]$Path = ".",
        [switch]$Apply
    )

    $target = Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $target) {
        Write-MshipLine "Path not found: $Path" -Level Error
        return
    }
    $rootPath = $target.ProviderPath
    $cacheNames = @("__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache")

    $foundDirs = @(Get-ChildItem -LiteralPath $rootPath -Recurse -Directory -Force -ErrorAction SilentlyContinue | Where-Object {
        ($cacheNames -contains $_.Name) -and ($_.FullName -notmatch '\\(\.venv|venv|node_modules)\\')
    })

    Write-Host ""
    if ($foundDirs.Count -eq 0) {
        Write-MshipLine "Workspace is spotless - no cache folders found under $rootPath." -Level Ok
        Write-Host ""
        return
    }

    foreach ($d in $foundDirs) {
        if ($Apply) {
            try {
                Remove-Item -LiteralPath $d.FullName -Recurse -Force -ErrorAction Stop
                Write-MshipLine "Removed $($d.FullName)" -Level Ok
            } catch {
                Write-MshipLine "Failed to remove $($d.FullName): $($_.Exception.Message)" -Level Error
            }
        } else {
            Write-MshipLine "[dry-run] $($d.FullName)" -Level Muted
        }
    }

    if (-not $Apply) {
        Write-Host ""
        Write-MshipLine "Found $($foundDirs.Count) cache folder(s). Re-run with 'clean-cache -Apply' to delete." -Level Info
    }
    Write-Host ""
}

function Open-MshipHere {
    param([Parameter(Position = 0)][string]$Path = ".")
    $target = Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $target) {
        Write-MshipLine "Path not found: $Path" -Level Error
        return
    }
    Start-Process explorer.exe -ArgumentList "`"$($target.ProviderPath)`""
    Write-MshipLine "Opened Explorer at $($target.ProviderPath)" -Level Ok
}

function Copy-MshipPath {
    param([Parameter(Position = 0)][string]$Path = ".")
    $target = Resolve-Path -LiteralPath $Path -ErrorAction SilentlyContinue
    if (-not $target) {
        Write-MshipLine "Path not found: $Path" -Level Error
        return
    }
    $val = $target.ProviderPath
    try {
        Set-Clipboard -Value $val
        Write-MshipLine "Copied to clipboard: $val" -Level Ok
    } catch {
        Write-MshipLine "Clipboard unavailable: $($_.Exception.Message)" -Level Warn
    }
}

function Get-MshipIp {
    $g = Get-MshipGlyphs
    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Network Snapshot" "Gold" -Bold))
    Write-Host ""

    try {
        $ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction Stop | Where-Object {
            $_.IPAddress -ne "127.0.0.1" -and $_.PrefixOrigin -ne "WellKnown"
        } | Sort-Object InterfaceAlias
        foreach ($ip in $ips) {
            $iface = Format-MshipText ($ip.InterfaceAlias.PadRight(22)) "Peach"
            $addr  = Format-MshipText $ip.IPAddress "Mint" -Bold
            Write-Host "  $iface $addr"
        }
    } catch {
        $hostIps = [System.Net.Dns]::GetHostAddresses([System.Net.Dns]::GetHostName()) | Where-Object { $_.AddressFamily -eq "InterNetwork" }
        foreach ($ip in $hostIps) {
            Write-MshipLine $ip.IPAddressToString -Level Ok
        }
    }
    Write-Host ""
}

function Invoke-MshipNetClean {
    param(
        [switch]$Full
    )

    Write-Host ""
    Write-MshipLine "Starting Network Cache Cleanup..." -Level Info
    ipconfig /flushdns | ForEach-Object { if ($_.Trim()) { Write-Host ("    " + $_.Trim()) } }

    if ($Full) {
        Write-MshipLine "Running full IP / Winsock / ARP reset (may require Administrator)..." -Level Warn
        ipconfig /release | Out-Null
        ipconfig /renew | Out-Null
        netsh winsock reset
        netsh int ip reset
        arp -d *
        Write-MshipLine "Full network cleanup complete. A system restart is recommended." -Level Ok
    } else {
        Write-MshipLine "DNS cache flushed. Run 'net-clean -Full' (or 'mship net-clean' for GUI) for Winsock/IP/ARP reset." -Level Ok
    }
    Write-Host ""
}

Set-Alias -Name "ports"       -Value "Get-MshipPorts"     -Scope Global -Force
Set-Alias -Name "path-list"   -Value "Get-MshipPathList"  -Scope Global -Force
Set-Alias -Name "sizes"       -Value "Get-MshipSizes"     -Scope Global -Force
Set-Alias -Name "search"      -Value "Search-MshipFiles"  -Scope Global -Force
Set-Alias -Name "clean-cache" -Value "Clear-MshipCache"   -Scope Global -Force
Set-Alias -Name "open-here"   -Value "Open-MshipHere"     -Scope Global -Force
Set-Alias -Name "clip-path"   -Value "Copy-MshipPath"     -Scope Global -Force
Set-Alias -Name "myip"        -Value "Get-MshipIp"        -Scope Global -Force
Set-Alias -Name "net-clean"   -Value "Invoke-MshipNetClean" -Scope Global -Force

Export-ModuleMember -Function @(
    "Get-MshipPorts",
    "Get-MshipPathList",
    "Get-MshipSizes",
    "Search-MshipFiles",
    "Clear-MshipCache",
    "Open-MshipHere",
    "Copy-MshipPath",
    "Get-MshipIp",
    "Invoke-MshipNetClean"
) -Alias @(
    "ports",
    "path-list",
    "sizes",
    "search",
    "clean-cache",
    "open-here",
    "clip-path",
    "myip",
    "net-clean"
)
