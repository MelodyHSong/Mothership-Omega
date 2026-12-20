# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Config.ps1
# Description: Loads, merges, and persists config.json with safe defaults.
# ==============================================================================

function Get-MshipDefaultConfig {
    return [ordered]@{
        app_name = "M" + [char]0x00F8 + "thership " + [char]0x03A9
        slug     = "mothership"
        version  = "1.0.0"
        shell    = [ordered]@{
            preferred      = "auto"
            set_tab_title  = $true
            show_greeting  = $true
            greeting_style = "saucer"
            pilot_name     = ""
        }
        theme    = [ordered]@{
            palette          = "warm_cosmic"
            use_color        = $true
            psreadline_theme = $true
        }
        prompt   = [ordered]@{
            layout               = "single"
            show_path            = $true
            max_path_segments    = 3
            show_git             = $true
            show_venv            = $true
            show_duration        = $true
            min_duration_seconds = 2.0
        }
        modules  = [ordered]@{
            auto_load = $true
            disabled  = @()
        }
        startup  = [ordered]@{
            enabled         = $false
            launch_overlay  = $true
            launch_deck     = $false
            launch_terminal = $false
        }
        overlay  = [ordered]@{
            enabled       = $true
            monitor       = 0
            anchor        = "top-right"
            size          = "medium"
            scale         = 1.0
            margin_x      = 24
            margin_y      = 24
            custom_x      = 40
            custom_y      = 40
            opacity       = 0.88
            clickthrough  = $true
            always_on_top = $true
            refresh_ms    = 1000
            time_24h      = $false
            show_seconds  = $false
            show_date     = $true
            show_cpu      = $true
            show_ram      = $true
            show_disk     = $true
            show_net      = $true
            show_uptime   = $true
            disk_drive    = "C:\"
        }
    }
}

function ConvertTo-MshipOrderedTable {
    param([Parameter(ValueFromPipeline)]$InputObject)

    if ($null -eq $InputObject) { return $null }

    if ($InputObject -is [System.Collections.IDictionary]) {
        $result = [ordered]@{}
        foreach ($key in $InputObject.Keys) {
            $result[$key] = ConvertTo-MshipOrderedTable $InputObject[$key]
        }
        return $result
    }

    if ($InputObject -is [PSCustomObject]) {
        $result = [ordered]@{}
        foreach ($prop in $InputObject.PSObject.Properties) {
            $result[$prop.Name] = ConvertTo-MshipOrderedTable $prop.Value
        }
        return $result
    }

    if ($InputObject -is [System.Collections.IEnumerable] -and -not ($InputObject -is [string])) {
        $list = @()
        foreach ($item in $InputObject) {
            $list += ,(ConvertTo-MshipOrderedTable $item)
        }
        return ,$list
    }

    return $InputObject
}

function Merge-MshipConfig {
    param(
        [Parameter(Mandatory)]$Base,
        [Parameter(Mandatory)]$Override
    )

    $merged = [ordered]@{}
    foreach ($key in $Base.Keys) {
        $merged[$key] = $Base[$key]
    }

    foreach ($key in $Override.Keys) {
        $val = $Override[$key]
        if ($merged.Contains($key) -and
            ($merged[$key] -is [System.Collections.IDictionary]) -and
            ($val -is [System.Collections.IDictionary])) {
            $merged[$key] = Merge-MshipConfig -Base $merged[$key] -Override $val
        } else {
            $merged[$key] = $val
        }
    }
    return $merged
}

function Get-MshipConfigRoot {
    param([string]$RootPath = $script:MshipRoot)
    if ($env:MSHIP_CONFIG_ROOT -and (Test-Path -LiteralPath $env:MSHIP_CONFIG_ROOT)) {
        return $env:MSHIP_CONFIG_ROOT
    }
    return $RootPath
}

function Get-MshipConfig {
    param(
        [string]$RootPath = $script:MshipRoot
    )

    $defaults = Get-MshipDefaultConfig
    $cfgRoot = Get-MshipConfigRoot -RootPath $RootPath
    $configPath = Join-Path $cfgRoot "config.json"

    if (Test-Path -LiteralPath $configPath) {
        try {
            $raw = [System.IO.File]::ReadAllText($configPath, [System.Text.Encoding]::UTF8)
            $parsed = $raw | ConvertFrom-Json
            $table = ConvertTo-MshipOrderedTable $parsed
            return Merge-MshipConfig -Base $defaults -Override $table
        } catch {
            Write-Warning "[Mothership] Could not parse config.json, using defaults: $($_.Exception.Message)"
        }
    }

    return $defaults
}

function Save-MshipConfig {
    param(
        [Parameter(Mandatory)]$Config,
        [string]$RootPath = $script:MshipRoot
    )

    $cfgRoot = Get-MshipConfigRoot -RootPath $RootPath
    $configPath = Join-Path $cfgRoot "config.json"
    $json = $Config | ConvertTo-Json -Depth 8
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($configPath, $json + [Environment]::NewLine, $utf8NoBom)
}
