@echo off
title Mothership Omega - C# (.NET 10) Command Deck
chcp 65001 >nul 2>&1

:: Use relative path (safe with Unicode folder names like MØTHERSHIP Ω)
set "EXE=src\Mothership.App\bin\Debug\net10.0-windows\MothershipCommandDeck.exe"
if exist "%EXE%" (
    start "" "%EXE%"
    exit /b 0
)

echo [+] Building Mothership.sln (.NET 10)...
dotnet build "Mothership.sln" -c Debug
if %ERRORLEVEL% EQU 0 (
    start "" "%EXE%"
) else (
    echo [!] Build failed.
    pause
)
