# ==============================================================================
# Mothership Omega - Clean Uninstall & Fresh-Install Reset Script
# Author: Paper Saucer Softworks / MelodyHSong
# Safety: Strictly targets ONLY %LOCALAPPDATA% installed binaries/data,
#         Start Menu/Desktop shortcuts, and HKCU registry/PATH entries.
#         NEVER touches any dev repository folder containing Mothership.sln!
# ==============================================================================
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [switch]$KeepUserData,
    [switch]$LaunchInstaller
)

$ErrorActionPreference = "Continue"

$localAppData = $env:LOCALAPPDATA
if ([string]::IsNullOrWhiteSpace($localAppData) -or -not (Test-Path -LiteralPath $localAppData)) {
    Write-Error "Could not resolve LOCALAPPDATA safely. Aborting."
    exit 1
}

$installDir  = Join-Path $localAppData "Programs\MothershipOmega"
$userDataDir = Join-Path $localAppData "MothershipOmega"
$desktopLnk  = Join-Path ([Environment]::GetFolderPath("Desktop")) "M$([char]0x00F8)thership $([char]0x03A9).lnk"
$startDir    = Join-Path ([Environment]::GetFolderPath("Programs")) "M$([char]0x00F8)thership $([char]0x03A9)"

function Remove-SafeLocalDir {
    param([Parameter(Mandatory)][string]$TargetPath, [string]$Label)

    if (-not (Test-Path -LiteralPath $TargetPath)) {
        Write-Host "  [skip] $Label not present: $TargetPath" -ForegroundColor DarkGray
        return
    }

    $full = [System.IO.Path]::GetFullPath($TargetPath)
    $rootGuard = [System.IO.Path]::GetFullPath($localAppData)
    if (-not $full.StartsWith($rootGuard, [System.StringComparison]::OrdinalIgnoreCase)) {
        Write-Warning "  [SAFE-GUARD] Refusing to delete path outside LOCALAPPDATA: $full"
        return
    }
    if (Test-Path -LiteralPath (Join-Path $full "Mothership.sln")) {
        Write-Warning "  [SAFE-GUARD] Detected Mothership.sln (dev repo)! Refusing to delete: $full"
        return
    }

    if ($PSCmdlet.ShouldProcess($full, "Remove $Label")) {
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $full) {
            Start-Sleep -Milliseconds 600
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        }
        if (-not (Test-Path -LiteralPath $full)) {
            Write-Host "  [ok]   Removed $Label : $full" -ForegroundColor Green
        } else {
            Write-Warning "  [warn] Some files in $full are still locked. Close any open terminals/explorers in it and re-run."
        }
    }
}

Write-Host ""
Write-Host "================================================================" -ForegroundColor Cyan
Write-Host "  Mothership Omega - Clean Uninstall (Dev Folder Protected)" -ForegroundColor Cyan
Write-Host "================================================================" -ForegroundColor Cyan
Write-Host ""

# 1. Stop any running Command Deck instances
$running = @(Get-Process -Name "MothershipCommandDeck" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Write-Host "[1/6] Stopping running MothershipCommandDeck process(es)..." -ForegroundColor Yellow
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 700
} else {
    Write-Host "[1/6] No running MothershipCommandDeck process found." -ForegroundColor DarkGray
}

# 2. Run Inno Setup silent uninstaller if installed via Setup Wizard
$uninsExe = Join-Path $installDir "unins000.exe"
if (Test-Path -LiteralPath $uninsExe) {
    Write-Host "[2/6] Running Inno Setup silent uninstaller..." -ForegroundColor Yellow
    if ($PSCmdlet.ShouldProcess($uninsExe, "Run silent uninstaller")) {
        Start-Process -FilePath $uninsExe -ArgumentList "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART" -Wait
        Start-Sleep -Milliseconds 600
        Write-Host "  [ok]   Inno Setup uninstaller finished." -ForegroundColor Green
    }
} else {
    Write-Host "[2/6] No Inno Setup uninstaller found (skipping)." -ForegroundColor DarkGray
}

# 3. Remove leftover installed binaries folder
Write-Host "[3/6] Cleaning installed program folder..." -ForegroundColor Yellow
Remove-SafeLocalDir -TargetPath $installDir -Label "Install Dir"

# 4. Remove %LOCALAPPDATA%\MothershipOmega user data (unless -KeepUserData)
if ($KeepUserData) {
    Write-Host "[4/6] Keeping user data folder (-KeepUserData): $userDataDir" -ForegroundColor Cyan
} else {
    Write-Host "[4/6] Cleaning user data & settings folder (for fresh-install simulation)..." -ForegroundColor Yellow
    Remove-SafeLocalDir -TargetPath $userDataDir -Label "User Data Dir"
}

# 5. Clean Desktop & Start Menu shortcuts
Write-Host "[5/6] Cleaning Desktop & Start Menu shortcuts..." -ForegroundColor Yellow
if (Test-Path -LiteralPath $desktopLnk) {
    if ($PSCmdlet.ShouldProcess($desktopLnk, "Remove Desktop shortcut")) {
        Remove-Item -LiteralPath $desktopLnk -Force -ErrorAction SilentlyContinue
        Write-Host "  [ok]   Removed Desktop shortcut." -ForegroundColor Green
    }
}
if (Test-Path -LiteralPath $startDir) {
    if ($PSCmdlet.ShouldProcess($startDir, "Remove Start Menu folder")) {
        Remove-Item -LiteralPath $startDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "  [ok]   Removed Start Menu folder." -ForegroundColor Green
    }
}

# 6. Clean HKCU registry keys (Autostart, Explorer Context Menu, Uninstall entry) & User PATH
Write-Host "[6/6] Cleaning HKCU Registry keys & User PATH..." -ForegroundColor Yellow

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
foreach ($valName in @("MothershipOmega", "MothershipOmegaDeck")) {
    if (Get-ItemProperty -Path $runKey -Name $valName -ErrorAction SilentlyContinue) {
        if ($PSCmdlet.ShouldProcess("$runKey\$valName", "Remove startup registry value")) {
            Remove-ItemProperty -Path $runKey -Name $valName -ErrorAction SilentlyContinue
            Write-Host "  [ok]   Removed HKCU Run\$valName" -ForegroundColor Green
        }
    }
}

$regKeysToRemove = @(
    "HKCU:\Software\Classes\Directory\shell\mothership_omega",
    "HKCU:\Software\Classes\Directory\Background\shell\mothership_omega",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{E94F4D8E-7B21-4C9A-9F12-03A900F80001}_is1"
)
foreach ($rk in $regKeysToRemove) {
    if (Test-Path -LiteralPath $rk) {
        if ($PSCmdlet.ShouldProcess($rk, "Remove HKCU registry key")) {
            Remove-Item -LiteralPath $rk -Recurse -Force -ErrorAction SilentlyContinue
            Write-Host "  [ok]   Removed $rk" -ForegroundColor Green
        }
    }
}

# Strip %LOCALAPPDATA%\Programs\MothershipOmega from HKCU User PATH cleanly
$curUserPath = [Environment]::GetEnvironmentVariable("Path", "User")
if (-not [string]::IsNullOrWhiteSpace($curUserPath)) {
    $parts = @($curUserPath -split ";" | Where-Object {
        -not [string]::IsNullOrWhiteSpace($_) -and
        ($_.TrimEnd("\") -ne $installDir.TrimEnd("\"))
    })
    $newUserPath = ($parts -join ";")
    if ($newUserPath -ne $curUserPath) {
        if ($PSCmdlet.ShouldProcess("HKCU User PATH", "Remove $installDir")) {
            [Environment]::SetEnvironmentVariable("Path", $newUserPath, "User")
            Write-Host "  [ok]   Removed install folder from User PATH." -ForegroundColor Green
        }
    }
}

Write-Host ""
Write-Host "================================================================" -ForegroundColor Green
Write-Host "  [OK] Clean uninstall complete! Your dev folder is untouched." -ForegroundColor Green
Write-Host "================================================================" -ForegroundColor Green
Write-Host ""

if ($LaunchInstaller) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $distDir  = Join-Path $repoRoot "dist"
    $setupExe = Get-ChildItem -LiteralPath $distDir -Filter "MothershipOmega-Setup-v*.exe" -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTime -Descending |
                Select-Object -First 1
    if ($setupExe) {
        Write-Host "Launching fresh installer: $($setupExe.Name)..." -ForegroundColor Cyan
        Start-Process -FilePath $setupExe.FullName
    } else {
        Write-Warning "No installer found in $distDir. Run package.bat first."
    }
}
