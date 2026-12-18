@echo off
title Mothership Omega - Rebuild & Relaunch
echo [+] Closing any running MothershipCommandDeck instance...
taskkill /IM MothershipCommandDeck.exe /F >nul 2>&1
timeout /t 1 /nobreak >nul
echo [+] Building Mothership.sln (Debug)...
dotnet build "Mothership.sln" -c Debug
if %ERRORLEVEL% NEQ 0 (
    echo [!] Build failed.
    pause
    exit /b 1
)
echo [+] Relaunching MothershipCommandDeck...
start "" "src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
