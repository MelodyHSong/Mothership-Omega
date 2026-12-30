# ==============================================================================
# Author: Melody H. Song
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/forge/forge.psm1
# Description: Project Forge - scaffolds new desktop tools from a configurable
#              template directory ($env:MOTHERSHIP_FORGE_TEMPLATE_DIR).
# ==============================================================================

function Invoke-MshipForge {
    param(
        [Parameter(Position = 0)][string]$ProjectName,
        [Alias("Profile")]
        [ValidateSet("minimal", "shell", "dist", "full")]
        [string]$Tier = "shell",
        [string]$Dest,
        [string]$TemplateDir,
        [switch]$Inspect,
        [switch]$Dock
    )

    $resolvedTemplateDir = if ($TemplateDir) {
        $TemplateDir
    } elseif (-not [string]::IsNullOrWhiteSpace($env:MOTHERSHIP_FORGE_TEMPLATE_DIR)) {
        $env:MOTHERSHIP_FORGE_TEMPLATE_DIR
    } else {
        Join-Path $env:LOCALAPPDATA "MothershipOmega\templates\desktop-tool"
    }

    $scaffoldPy = Join-Path $resolvedTemplateDir "scaffold.py"
    if (-not (Test-Path -LiteralPath $scaffoldPy)) {
        Write-MshipLine "Template scaffold.py not found at: $scaffoldPy" -Level Warn
        Write-MshipLine "Set `$env:MOTHERSHIP_FORGE_TEMPLATE_DIR or pass -TemplateDir <path>." -Level Muted
        return
    }

    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        Write-MshipLine "Python is required to run Project Forge." -Level Error
        return
    }

    $env:PYTHONUTF8 = "1"
    if ($Inspect -or -not $ProjectName) {
        if (-not $Inspect) {
            Write-Host ""
            Write-MshipLine "Usage: forge <ProjectName> [-Tier minimal|shell|dist|full] [-Dest <path>] [-TemplateDir <path>] [-Dock]" -Level Info
            Write-MshipLine "       forge -Inspect   (view template tiers)" -Level Muted
            Write-Host ""
        }
        & $py.Source $scaffoldPy --inspect
        return
    }

    $targetDest = if ($Dest) { $Dest } else { Join-Path (Get-Location).ProviderPath $ProjectName }
    Write-MshipLine "Forging '$ProjectName' (tier: $Tier) -> $targetDest" -Level Info
    & $py.Source $scaffoldPy --create $ProjectName --dest $targetDest --profile $Tier

    if ($LASTEXITCODE -eq 0 -and $Dock -and (Get-Command dock -ErrorAction SilentlyContinue)) {
        dock add $ProjectName $targetDest "Forged via Mothership ($Tier)"
    }
}

Set-Alias -Name "forge" -Value "Invoke-MshipForge" -Scope Global -Force
Export-ModuleMember -Function @("Invoke-MshipForge") -Alias @("forge")
