@echo off
setlocal
title Mothership Omega v2.1.0 - Release Packager

set "VERSION=2.1.0"
set "PUB_DIR=dist\win-x64"
set "PORTABLE_STAGING=dist\portable-staging"
set "ZIP_OUT=dist\MothershipOmega-v%VERSION%-win-x64-Portable.zip"
set "SETUP_OUT=dist\MothershipOmega-Setup-v%VERSION%.exe"

echo ================================================================
echo    [+] MOTHERSHIP OMEGA v%VERSION% - CONCRETE RELEASE PACKAGER
echo ================================================================
echo.

taskkill /F /IM MothershipCommandDeck.exe >nul 2>&1

if exist "%PUB_DIR%" rmdir /S /Q "%PUB_DIR%"
if exist "%PORTABLE_STAGING%" rmdir /S /Q "%PORTABLE_STAGING%"
if exist "%ZIP_OUT%" del /F /Q "%ZIP_OUT%"
if exist "%SETUP_OUT%" del /F /Q "%SETUP_OUT%"

echo [1/4] Publishing self-contained .NET 10 win-x64 binary...
dotnet publish src\Mothership.App\Mothership.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o "%PUB_DIR%" --nologo
if %ERRORLEVEL% NEQ 0 (
    echo [!] dotnet publish failed!
    exit /b %ERRORLEVEL%
)

echo.
echo [2/4] Bundling PowerShell workbench, themes, clean factory defaults, assets, and CLI shims...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$pub = (Resolve-Path '%PUB_DIR%').ProviderPath; " ^
  "$utf8 = New-Object System.Text.UTF8Encoding($false); " ^
  "foreach ($f in @('bootstrap.ps1','config.json','tools.json','LICENSE')) { if (Test-Path $f) { Copy-Item -LiteralPath $f -Destination $pub -Force } }; " ^
  "foreach ($d in @('assets','core','modules','themes','tools')) { if (Test-Path $d) { $dst = Join-Path $pub $d; New-Item -ItemType Directory -Path $dst -Force | Out-Null; Copy-Item -Path (Join-Path $d '*') -Destination $dst -Recurse -Force } }; " ^
  "$dock = ([ordered]@{ projects = @() } | ConvertTo-Json -Depth 4); " ^
  "[System.IO.File]::WriteAllText((Join-Path $pub 'dock.json'), $dock + [Environment]::NewLine, $utf8); " ^
  "$wDir = Join-Path $pub 'widgets'; New-Item -ItemType Directory -Path $wDir -Force | Out-Null; " ^
  "$hud = ([ordered]@{ id='telemetry-hud'; name='Orbital Telemetry HUD'; enabled=$false; monitor=0; anchor='top-right'; marginX=24; marginY=24; customX=40; customY=40; width=295; opacity=0.90; clickThrough=$true; pinToDesktop=$false; time24h=$false; showSeconds=$false; showCpu=$true; showRam=$true; showDisk=$true; showNetwork=$true; showUptime=$true; diskDrive='C:\' } | ConvertTo-Json -Depth 4); " ^
  "$foc = ([ordered]@{ id='focus-terrarium'; name='Orbital Focus Terrarium'; enabled=$false; monitor=0; anchor='bottom-right'; marginX=24; marginY=44; customX=60; customY=240; width=270; opacity=0.92; clickThrough=$false; pinToDesktop=$false; focusMinutes=25; breakMinutes=5; chimeEnabled=$true } | ConvertTo-Json -Depth 4); " ^
  "[System.IO.File]::WriteAllText((Join-Path $wDir 'telemetry-hud.json'), $hud + [Environment]::NewLine, $utf8); " ^
  "[System.IO.File]::WriteAllText((Join-Path $wDir 'focus-terrarium.json'), $foc + [Environment]::NewLine, $utf8); " ^
  "if (Test-Path 'widgets\custom') { $cwDst = Join-Path $wDir 'custom'; New-Item -ItemType Directory -Path $cwDst -Force | Out-Null; Copy-Item -Path 'widgets\custom\*' -Destination $cwDst -Recurse -Force }; " ^
  "Copy-Item -LiteralPath 'installer\mship.cmd' -Destination (Join-Path $pub 'mship.cmd') -Force; " ^
  "Copy-Item -LiteralPath 'installer\mship.cmd' -Destination (Join-Path $pub 'mothership.cmd') -Force; " ^
  "Get-ChildItem -LiteralPath $pub -Filter '*.pdb' -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue"

if %ERRORLEVEL% NEQ 0 (
    echo [!] Asset bundling failed!
    exit /b %ERRORLEVEL%
)

echo.
echo [3/4] Creating Portable ZIP archive...
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$src = Resolve-Path '%PUB_DIR%'; " ^
  "$stg = Join-Path (Get-Location).Path '%PORTABLE_STAGING%'; " ^
  "Copy-Item -LiteralPath $src -Destination $stg -Recurse -Force; " ^
  "Set-Content -LiteralPath (Join-Path $stg '.portable') -Value 'Mothership Omega Portable Mode' -Encoding ASCII; " ^
  "Compress-Archive -Path (Join-Path $stg '*') -DestinationPath '%ZIP_OUT%' -CompressionLevel Optimal -Force; " ^
  "Remove-Item -LiteralPath $stg -Recurse -Force"

if %ERRORLEVEL% NEQ 0 (
    echo [!] Portable ZIP creation failed!
    exit /b %ERRORLEVEL%
)
echo [OK] Portable ZIP: %ZIP_OUT%

echo.
echo [4/4] Compiling Windows Setup Wizard (Inno Setup 6)...
set "ISCC="
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"
if not defined ISCC (
    for /f "delims=" %%I in ('where iscc 2^>nul') do set "ISCC=%%I"
)

if not defined ISCC (
    echo [!] Inno Setup 6 ISCC.exe not found. Install via: winget install JRSoftware.InnoSetup
    exit /b 1
)

"%ISCC%" /Q "installer\MothershipOmega.iss"
if %ERRORLEVEL% NEQ 0 (
    echo [!] Inno Setup compilation failed!
    exit /b %ERRORLEVEL%
)

echo.
echo ================================================================
echo [OK] PACKAGING COMPLETE!
echo   Setup Wizard : %SETUP_OUT%
echo   Portable ZIP : %ZIP_OUT%
echo ================================================================
exit /b 0
