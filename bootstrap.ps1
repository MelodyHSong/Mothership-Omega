# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: bootstrap.ps1
# Description: Interactive session entry point for Møthership Ω.
#              Invoked by Windows Terminal profile, run.bat, or mship launcher.
# ==============================================================================

param(
    [switch]$Quiet
)

$ErrorActionPreference = "Continue"

# Configure UTF-8 console early
try {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    [Console]::InputEncoding  = $utf8
    [Console]::OutputEncoding = $utf8
    $OutputEncoding           = $utf8
} catch {}

$coreModule = Join-Path $PSScriptRoot "core\Mothership.psm1"
if (-not (Test-Path -LiteralPath $coreModule)) {
    Write-Error "[Mothership] Core module missing at: $coreModule"
    return
}

Import-Module -Name $coreModule -Global -Force -DisableNameChecking
Initialize-Mothership -Quiet:$Quiet
