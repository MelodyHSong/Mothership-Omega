# ==============================================================================
# Author: MelodyHSong
# Language: PowerShell (5.1 & 7+ compatible)
# File Name: modules/py-bay/py-bay.psm1
# Description: Friendly Python virtual environment workspace helpers.
# ==============================================================================

function Enter-MshipVenv {
    param([Parameter(Position = 0)][string]$StartDir = ".")

    $target = Resolve-Path -LiteralPath $StartDir -ErrorAction SilentlyContinue
    if (-not $target) {
        Write-MshipLine "Path not found: $StartDir" -Level Error
        return
    }

    $dir = New-Object System.IO.DirectoryInfo($target.ProviderPath)
    while ($null -ne $dir) {
        foreach ($cand in @(".venv", "venv", "env")) {
            $act = Join-Path $dir.FullName "$cand\Scripts\Activate.ps1"
            if (Test-Path -LiteralPath $act) {
                . $act
                Write-MshipLine "Activated virtual environment: $(Join-Path $dir.FullName $cand)" -Level Ok
                return
            }
        }
        $dir = $dir.Parent
    }

    Write-MshipLine "No .venv/venv found in current or parent folders. Run 'vnew' to create one." -Level Warn
}

function New-MshipVenv {
    param(
        [Parameter(Position = 0)][string]$FolderName = ".venv",
        [switch]$NoInstall
    )

    $py = Get-Command python -ErrorAction SilentlyContinue
    if (-not $py) {
        Write-MshipLine "Python not found in PATH." -Level Error
        return
    }

    Write-MshipLine "Creating virtual environment '$FolderName'..." -Level Info
    & $py.Source -m venv $FolderName
    if ($LASTEXITCODE -ne 0) {
        Write-MshipLine "Failed to create virtual environment." -Level Error
        return
    }

    $act = Join-Path (Get-Location).ProviderPath "$FolderName\Scripts\Activate.ps1"
    if (Test-Path -LiteralPath $act) {
        . $act
        Write-MshipLine "Activated '$FolderName'." -Level Ok
    }

    $req = Join-Path (Get-Location).ProviderPath "requirements.txt"
    if (-not $NoInstall -and (Test-Path -LiteralPath $req)) {
        Write-MshipLine "Found requirements.txt - installing dependencies..." -Level Info
        & python -m pip install -r $req
    }
}

function Get-MshipVenvInfo {
    $g = Get-MshipGlyphs
    $py = Get-Command python -ErrorAction SilentlyContinue

    Write-Host ""
    Write-Host ("  " + (Format-MshipText "$($g.Star) Python Environment" "Gold" -Bold))
    Write-Host ""

    if (-not $py) {
        Write-MshipLine "Python not found in PATH." -Level Error
        Write-Host ""
        return
    }

    $ver = (& $py.Source --version 2>&1) -join ''
    $venvState = if ($env:VIRTUAL_ENV) { $env:VIRTUAL_ENV } else { "(global - no venv active)" }
    $pkgCount = 0
    try {
        $pkgs = & $py.Source -m pip list --format=freeze 2>$null
        if ($pkgs) { $pkgCount = @($pkgs).Count }
    } catch {}

    Write-Host ("  {0} {1}" -f (Format-MshipText "Version   " "Muted"), (Format-MshipText $ver "Mint" -Bold))
    Write-Host ("  {0} {1}" -f (Format-MshipText "Executable" "Muted"), (Format-MshipText $py.Source "Peach"))
    Write-Host ("  {0} {1}" -f (Format-MshipText "Venv      " "Muted"), (Format-MshipText $venvState "Gold"))
    Write-Host ("  {0} {1}" -f (Format-MshipText "Packages  " "Muted"), (Format-MshipText "$pkgCount installed" "Sky"))
    Write-Host ""
}

Set-Alias -Name "vact"  -Value "Enter-MshipVenv"   -Scope Global -Force
Set-Alias -Name "vnew"  -Value "New-MshipVenv"     -Scope Global -Force
Set-Alias -Name "vinfo" -Value "Get-MshipVenvInfo" -Scope Global -Force

Export-ModuleMember -Function @(
    "Enter-MshipVenv",
    "New-MshipVenv",
    "Get-MshipVenvInfo"
) -Alias @("vact", "vnew", "vinfo")
