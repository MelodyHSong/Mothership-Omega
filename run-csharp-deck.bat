@echo off
title Mothership Omega - C# Command Deck
set "EXE=src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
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
