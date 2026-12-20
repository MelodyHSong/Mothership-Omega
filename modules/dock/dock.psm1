# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/dock/dock.psm1
# Description: Project Dock - bookmark, scan, & fuzzy-jump between workspaces.
# ==============================================================================

function Get-MshipDockPath {
    if ($env:MSHIP_CONFIG_ROOT -and (Test-Path -LiteralPath $env:MSHIP_CONFIG_ROOT)) {
        return Join-Path $env:MSHIP_CONFIG_ROOT "dock.json"
    }
    return Join-Path (Get-MshipRoot) "dock.json"
}

function Read-MshipDock {
    $path = Get-MshipDockPath
    if (-not (Test-Path -LiteralPath $path)) {
        return @()
    }
    try {
        $raw = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
        $obj = $raw | ConvertFrom-Json
        if ($obj -and $obj.projects) {
            return @($obj.projects)
        }
    } catch {
        Write-MshipLine "Could not read dock.json: $($_.Exception.Message)" -Level Warn
    }
    return @()
}

function Save-MshipDock {
    param([object[]]$Projects)
    $path = Get-MshipDockPath
    $payload = [ordered]@{ projects = @($Projects) }
    $json = $payload | ConvertTo-Json -Depth 5
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($path, $json + [Environment]::NewLine, $utf8NoBom)
}

function Find-MshipDockMatch {
    param(
        [object[]]$Projects,
        [string]$Query
    )
    $q = $Query.Trim().ToLowerInvariant()
    $exact = $Projects | Where-Object { $_.name.ToLowerInvariant() -eq $q } | Select-Object -First 1
    if ($exact) { return $exact }

    $prefix = $Projects | Where-Object { $_.name.ToLowerInvariant().StartsWith($q) } | Select-Object -First 1
    if ($prefix) { return $prefix }

    return ($Projects | Where-Object {
        ($_.name.ToLowerInvariant().Contains($q)) -or ($_.path.ToLowerInvariant().Contains($q))
    } | Select-Object -First 1)
}

function Invoke-MshipDock {
    param(
        [Parameter(Position = 0)][string]$Action,
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$Rest
    )

    $projects = @(Read-MshipDock)
    $g = Get-MshipGlyphs

    # No args: interactive arrow-key picker
    if (-not $Action) {
        if ($projects.Count -eq 0) {
            Write-MshipLine "No docked projects yet. Run 'dock add' in any folder or 'dock scan <dir>'." -Level Info
            return
        }
        $menuItems = @()
        foreach ($p in $projects) {
            $menuItems += [PSCustomObject]@{
                Label  = $p.name
                Detail = if ($p.description) { $p.description } else { $p.path }
                Tag    = "DOCK"
                Value  = $p
            }
        }
        $chosen = Show-MshipMenu -Title "Project Dock - Jump to Workspace" -Items $menuItems
        if ($chosen) {
            if (Test-Path -LiteralPath $chosen.path) {
                Set-Location -LiteralPath $chosen.path
                Write-MshipLine "Docked at $($chosen.name) ($($chosen.path))" -Level Ok
            } else {
                Write-MshipLine "Path no longer exists: $($chosen.path)" -Level Error
            }
        }
        return
    }

    $cmd = $Action.ToLowerInvariant()
    switch ($cmd) {
        "list" {
            Write-Host ""
            $projWord = if ($projects.Count -eq 1) { "Project" } else { "Projects" }
            Write-Host ("  " + (Format-MshipText "$($g.Star) Docked $projWord ($($projects.Count))" "Gold" -Bold))
            Write-Host ""
            if ($projects.Count -eq 0) {
                Write-MshipLine "No projects docked yet. Use 'dock add [name]'." -Level Muted
            } else {
                foreach ($p in $projects) {
                    $ok = Test-Path -LiteralPath $p.path
                    $mark = if ($ok) { Format-MshipText $g.Check "Mint" } else { Format-MshipText $g.Cross "Coral" }
                    $pad = " " * [Math]::Max(1, 20 - $p.name.Length)
                    $nm = (Format-MshipAction -Text $p.name -Command ("dock " + $p.name) -Color "Peach" -Bold) + $pad
                    $pt = if ($ok) {
                        Format-MshipPathLink -Text $p.path -Path $p.path -Kind "open" -Color "Muted"
                    } else {
                        Format-MshipText $p.path "Muted"
                    }
                    $forgeChip = if ($ok -and $env:MSHIP_IN_DECK -eq "1") {
                        "  " + (Format-MshipPathLink -Text "[Forge]" -Path $p.path -Kind "forge" -Color "Mint")
                    } else { "" }
                    Write-Host "  $mark $nm $pt$forgeChip"
                }
            }
            Write-Host ""
        }
        "add" {
            $targetPath = (Get-Location).ProviderPath
            $name = Split-Path -Path $targetPath -Leaf
            $desc = ""

            if ($Rest -and $Rest.Count -ge 1) { $name = [string]$Rest[0] }
            if ($Rest -and $Rest.Count -ge 2) {
                $resolved = Resolve-Path -LiteralPath ([string]$Rest[1]) -ErrorAction SilentlyContinue
                if ($resolved) { $targetPath = $resolved.ProviderPath }
            }
            if ($Rest -and $Rest.Count -ge 3) { $desc = ($Rest[2..($Rest.Count - 1)] -join " ") }

            $cleanName = ($name.Trim().ToLowerInvariant() -replace '[^a-z0-9\-_]', '-')
            $filtered = @($projects | Where-Object { $_.name -ne $cleanName })
            $filtered += [PSCustomObject]@{
                name        = $cleanName
                path        = $targetPath
                description = $desc
            }
            Save-MshipDock -Projects $filtered
            Write-MshipLine "Docked '$cleanName' -> $targetPath" -Level Ok
        }
        "rm" {
            if (-not $Rest -or $Rest.Count -eq 0) {
                Write-MshipLine "Usage: dock rm <name>" -Level Warn
                return
            }
            $target = ([string]$Rest[0]).ToLowerInvariant()
            $filtered = @($projects | Where-Object { $_.name.ToLowerInvariant() -ne $target })
            if ($filtered.Count -eq $projects.Count) {
                Write-MshipLine "No docked project named '$target'." -Level Warn
                return
            }
            Save-MshipDock -Projects $filtered
            Write-MshipLine "Removed '$target' from Project Dock." -Level Ok
        }
        "code" {
            if (-not $Rest -or $Rest.Count -eq 0) {
                Write-MshipLine "Usage: dock code <project>" -Level Warn
                return
            }
            $m = Find-MshipDockMatch -Projects $projects -Query ([string]$Rest[0])
            if (-not $m) {
                Write-MshipLine "No project matching '$($Rest[0])'." -Level Warn
                return
            }
            if (Get-Command code -ErrorAction SilentlyContinue) {
                & code $m.path
                Write-MshipLine "Opened '$($m.name)' in VS Code." -Level Ok
            } else {
                Write-MshipLine "VS Code CLI ('code') not found in PATH." -Level Warn
            }
        }
        "open" {
            if (-not $Rest -or $Rest.Count -eq 0) {
                Write-MshipLine "Usage: dock open <project>" -Level Warn
                return
            }
            $m = Find-MshipDockMatch -Projects $projects -Query ([string]$Rest[0])
            if (-not $m) {
                Write-MshipLine "No project matching '$($Rest[0])'." -Level Warn
                return
            }
            Start-Process explorer.exe -ArgumentList "`"$($m.path)`""
            Write-MshipLine "Opened Explorer for '$($m.name)'." -Level Ok
        }
        "scan" {
            $scanRoot = if ($Rest -and $Rest.Count -ge 1) { [string]$Rest[0] } else { (Get-Location).ProviderPath }
            $resolved = Resolve-Path -LiteralPath $scanRoot -ErrorAction SilentlyContinue
            if (-not $resolved) {
                Write-MshipLine "Folder not found: $scanRoot" -Level Error
                return
            }
            $existing = @{}
            foreach ($p in $projects) { $existing[$p.name.ToLowerInvariant()] = $true }
            $added = 0
            $dirs = Get-ChildItem -LiteralPath $resolved.ProviderPath -Directory -ErrorAction SilentlyContinue
            foreach ($d in $dirs) {
                if ($d.Name.StartsWith(".")) { continue }
                $slug = ($d.Name.Trim().ToLowerInvariant() -replace '[^a-z0-9\-_]+', '-').Trim('-')
                if (-not $slug -or $existing.ContainsKey($slug)) { continue }
                $projects += [PSCustomObject]@{
                    name        = $slug
                    path        = $d.FullName
                    description = "Scanned from $(Split-Path -Leaf $resolved.ProviderPath)"
                }
                $existing[$slug] = $true
                $added++
            }
            Save-MshipDock -Projects $projects
            Write-MshipLine "Scanned '$($resolved.ProviderPath)' - added $added new project(s)." -Level Ok
        }
        "help" {
            Write-Host ""
            Write-MshipLine "dock                 Interactive arrow-key jump menu" -Level Info
            Write-MshipLine "dock <query>         Fuzzy-jump directly to a project" -Level Info
            Write-MshipLine "dock list            List all docked projects" -Level Info
            Write-MshipLine "dock add [name]      Bookmark current folder" -Level Info
            Write-MshipLine "dock scan [folder]   Auto-add subfolders as projects" -Level Info
            Write-MshipLine "dock code <query>    Open project in VS Code" -Level Info
            Write-MshipLine "dock open <query>    Open project in Explorer" -Level Info
            Write-MshipLine "dock rm <name>       Remove a bookmark" -Level Info
            Write-Host ""
        }
        default {
            $m = Find-MshipDockMatch -Projects $projects -Query $Action
            if (-not $m) {
                Write-MshipLine "No docked project matching '$Action'. Run 'dock list' or 'dock add'." -Level Warn
                return
            }
            if (Test-Path -LiteralPath $m.path) {
                Set-Location -LiteralPath $m.path
                Write-MshipLine "Docked at $($m.name) ($($m.path))" -Level Ok
            } else {
                Write-MshipLine "Path no longer exists: $($m.path)" -Level Error
            }
        }
    }
}

Set-Alias -Name "dock" -Value "Invoke-MshipDock" -Scope Global -Force
Export-ModuleMember -Function @("Invoke-MshipDock", "Read-MshipDock", "Save-MshipDock") -Alias @("dock")
