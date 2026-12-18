# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/tools/tools.psm1
# Description: Universal Tool & Snippet Registry (tools.json) supporting .ps1,
#              .py, .bat/.cmd, .exe, shell commands, folders, and URLs.
# ==============================================================================

function Get-MshipToolsPath {
    return Join-Path (Get-MshipRoot) "tools.json"
}

function Read-MshipTools {
    $path = Get-MshipToolsPath
    if (-not (Test-Path -LiteralPath $path)) { return @() }
    try {
        $raw = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
        $obj = $raw | ConvertFrom-Json
        if ($obj -and $obj.tools) { return @($obj.tools) }
    } catch {
        Write-MshipLine "Could not parse tools.json: $($_.Exception.Message)" -Level Warn
    }
    return @()
}

function Save-MshipTools {
    param([object[]]$Tools)
    $path = Get-MshipToolsPath
    $payload = [ordered]@{ tools = @($Tools) }
    $json = $payload | ConvertTo-Json -Depth 6
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($path, $json + [Environment]::NewLine, $utf8NoBom)
}

function Expand-MshipTokens {
    param([string]$Value)
    if (-not $Value) { return "" }
    $root = Get-MshipRoot
    return $Value.Replace("{ROOT}", $root).Replace("{HOME}", $HOME)
}

function Invoke-MshipTool {
    param(
        [Parameter(Position = 0)][string]$Slug,
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$ExtraArgs
    )

    $tools = @(Read-MshipTools)

    if (-not $Slug) {
        if ($tools.Count -eq 0) {
            Write-MshipLine "No tools registered in tools.json yet." -Level Info
            return
        }
        $menuItems = @()
        foreach ($t in $tools) {
            $menuItems += [PSCustomObject]@{
                Label  = "$($t.name) ($($t.slug))"
                Detail = $t.description
                Tag    = $t.type.ToUpperInvariant()
                Value  = $t
            }
        }
        $chosen = Show-MshipMenu -Title "Universal Tool Launchpad" -Items $menuItems
        if ($chosen) {
            Invoke-MshipTool -Slug $chosen.slug
        }
        return
    }

    $q = $Slug.Trim().ToLowerInvariant()
    $tool = $tools | Where-Object { $_.slug.ToLowerInvariant() -eq $q } | Select-Object -First 1
    if (-not $tool) {
        $tool = $tools | Where-Object { $_.slug.ToLowerInvariant().Contains($q) -or $_.name.ToLowerInvariant().Contains($q) } | Select-Object -First 1
    }
    if (-not $tool) {
        Write-MshipLine "No registered tool matching '$Slug'. Run 'run-tool' to browse." -Level Warn
        return
    }

    $target = Expand-MshipTokens ([string]$tool.target)
    $cwd    = Expand-MshipTokens ([string]$tool.cwd)
    $argStr = Expand-MshipTokens ([string]$tool.args)
    $type   = ([string]$tool.type).ToLowerInvariant()

    $argList = @()
    if ($argStr) { $argList += ($argStr -split '\s+') }
    if ($ExtraArgs) { $argList += $ExtraArgs }

    $pushed = $false
    if ($cwd -and (Test-Path -LiteralPath $cwd)) {
        Push-Location -LiteralPath $cwd
        $pushed = $true
    }

    try {
        switch ($type) {
            "python" {
                $py = Get-Command python -ErrorAction SilentlyContinue
                if (-not $py) { $py = Get-Command py -ErrorAction SilentlyContinue }
                if (-not $py) { Write-MshipLine "Python not found in PATH." -Level Error; return }
                $env:PYTHONUTF8 = "1"
                & $py.Source $target @argList
            }
            "powershell" {
                & $target @argList
            }
            "batch" {
                & cmd.exe /c "`"$target`" $($argList -join ' ')"
            }
            "exe" {
                if ($argList.Count -gt 0) {
                    Start-Process -FilePath $target -ArgumentList $argList
                } else {
                    Start-Process -FilePath $target
                }
                Write-MshipLine "Launched '$($tool.name)'." -Level Ok
            }
            "folder" {
                Start-Process explorer.exe -ArgumentList "`"$target`""
                Write-MshipLine "Opened folder '$($tool.name)'." -Level Ok
            }
            "url" {
                Start-Process $target
                Write-MshipLine "Opened URL '$($tool.name)'." -Level Ok
            }
            "command" {
                $fullCmd = if ($argList.Count -gt 0) { "$target $($argList -join ' ')" } else { $target }
                Invoke-Expression $fullCmd
            }
            default {
                Write-MshipLine "Unsupported tool type '$type'." -Level Warn
            }
        }
    } finally {
        if ($pushed) { Pop-Location }
    }
}

function Invoke-MshipSnip {
    param(
        [Parameter(Position = 0)][string]$Action = "list",
        [Parameter(ValueFromRemainingArguments = $true)][object[]]$Rest
    )

    $tools = @(Read-MshipTools)
    $g = Get-MshipGlyphs
    $cmd = $Action.ToLowerInvariant()

    switch ($cmd) {
        "list" {
            $snips = @($tools | Where-Object { $_.category -eq "Snippets" -or $_.type -eq "command" })
            Write-Host ""
            Write-Host ("  " + (Format-MshipText "$($g.Star) Snippets & Commands ($($snips.Count))" "Gold" -Bold))
            Write-Host ""
            foreach ($s in $snips) {
                $sl = Format-MshipText ($s.slug.PadRight(20)) "Peach" -Bold
                $tg = Format-MshipText $s.target "Mint"
                Write-Host "  $sl $tg"
                if ($s.description) {
                    Write-Host ("                        " + (Format-MshipText $s.description "Dim"))
                }
            }
            Write-Host ""
        }
        "add" {
            if (-not $Rest -or $Rest.Count -lt 2) {
                Write-MshipLine 'Usage: snip add <slug> "<command>" [description]' -Level Warn
                return
            }
            $slug = ([string]$Rest[0]).Trim().ToLowerInvariant() -replace '[^a-z0-9\-_]', '-'
            $commandStr = [string]$Rest[1]
            $desc = if ($Rest.Count -ge 3) { ($Rest[2..($Rest.Count - 1)] -join " ") } else { "Saved command snippet" }

            $filtered = @($tools | Where-Object { $_.slug -ne $slug })
            $filtered += [PSCustomObject]@{
                slug        = $slug
                name        = $slug
                type        = "command"
                category    = "Snippets"
                target      = $commandStr
                args        = ""
                cwd         = ""
                description = $desc
            }
            Save-MshipTools -Tools $filtered
            Write-MshipLine "Saved snippet '$slug' -> $commandStr" -Level Ok
        }
        "run" {
            if (-not $Rest -or $Rest.Count -lt 1) {
                Invoke-MshipTool
                return
            }
            $extra = if ($Rest.Count -gt 1) { $Rest[1..($Rest.Count - 1)] } else { @() }
            Invoke-MshipTool -Slug ([string]$Rest[0]) -ExtraArgs $extra
        }
        "rm" {
            if (-not $Rest -or $Rest.Count -lt 1) {
                Write-MshipLine "Usage: snip rm <slug>" -Level Warn
                return
            }
            $target = ([string]$Rest[0]).ToLowerInvariant()
            $filtered = @($tools | Where-Object { $_.slug.ToLowerInvariant() -ne $target })
            if ($filtered.Count -eq $tools.Count) {
                Write-MshipLine "No snippet/tool found with slug '$target'." -Level Warn
                return
            }
            Save-MshipTools -Tools $filtered
            Write-MshipLine "Removed '$target' from tools.json." -Level Ok
        }
        default {
            # Treat unknown subcommand as a direct snippet slug to run!
            Invoke-MshipTool -Slug $Action -ExtraArgs $Rest
        }
    }
}

Set-Alias -Name "run-tool" -Value "Invoke-MshipTool" -Scope Global -Force
Set-Alias -Name "snip"     -Value "Invoke-MshipSnip" -Scope Global -Force

Export-ModuleMember -Function @(
    "Invoke-MshipTool",
    "Invoke-MshipSnip",
    "Read-MshipTools",
    "Save-MshipTools"
) -Alias @("run-tool", "snip")
