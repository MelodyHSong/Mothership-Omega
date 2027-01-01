# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: core/Mothership.psm1
# Description: Main Møthership Ω core module orchestrator.
# ==============================================================================

$script:MshipRoot = Split-Path -Path $PSScriptRoot -Parent
$script:MshipConfig = $null
$script:MshipLoadedModules = @()

. (Join-Path $PSScriptRoot "Config.ps1")
. (Join-Path $PSScriptRoot "Theme.ps1")
. (Join-Path $PSScriptRoot "Prompt.ps1")
. (Join-Path $PSScriptRoot "Menu.ps1")
. (Join-Path $PSScriptRoot "Loader.ps1")
. (Join-Path $PSScriptRoot "Completions.ps1")

function Get-MshipRoot {
    return $script:MshipRoot
}

function Get-MshipGlyphs {
    return $script:MshipGlyphs
}

function Get-MshipActiveConfig {
    return $script:MshipConfig
}

function Initialize-Mothership {
    param(
        [switch]$Quiet
    )

    # Ensure UTF-8 I/O so Ω, ø, and ☆ render cleanly on both PS 5.1 and PS 7
    try {
        $utf8 = New-Object System.Text.UTF8Encoding($false)
        [Console]::InputEncoding  = $utf8
        [Console]::OutputEncoding = $utf8
        $global:OutputEncoding    = $utf8
    } catch {
        # Non-console hosts may not expose console encoding handles
    }

    $script:MshipConfig = Get-MshipConfig -RootPath $script:MshipRoot
    $global:MOTHERSHIP_ROOT = $script:MshipRoot

    Apply-MshipThemeFromConfig
    Set-MshipPSReadLineTheme
    Register-MshipPrompt
    $null = Load-MshipModules -RootPath $script:MshipRoot
    Register-MshipCompletions

    if (-not $Quiet) {
        Show-MshipGreeting
    }
}

function Reload-Mothership {
    Initialize-Mothership -Quiet
    $count = ($script:MshipLoadedModules | Where-Object { $_.status -eq "loaded" }).Count
    Write-MshipLine "Reloaded M$(([char]0x00F8))thership $(([char]0x03A9)) ($count active modules)." -Level Ok
}

Export-ModuleMember -Function @(
    "Initialize-Mothership",
    "Reload-Mothership",
    "Get-MshipRoot",
    "Get-MshipGlyphs",
    "Get-MshipConfig",
    "Get-MshipActiveConfig",
    "Save-MshipConfig",
    "Get-MshipLoadedModules",
    "Get-MshipPromptString",
    "Get-MshipThemes",
    "Set-MshipTheme",
    "Get-MshipAnsi",
    "Get-MshipReset",
    "Format-MshipText",
    "Format-MshipLink",
    "Format-MshipAction",
    "Format-MshipBayAction",
    "Format-MshipPathLink",
    "Write-MshipLine",
    "Show-MshipHud",
    "Show-MshipGreeting",
    "Show-MshipMenu",
    "Register-MshipCompletions"
)
