@echo off
title Mothership Omega - C# (.NET 10) Command Deck
chcp 65001 >nul 2>&1

set "EXE=%~dp0src\Mothership.App\bin\Debug\net10.0-windows\MothershipCommandDeck.exe"
if exist "%EXE%" (
    start "" "%EXE%"
) else (
    echo [+] Building Mothership.sln (.NET 10)...
    dotnet build "%~dp0Mothership.sln" -c Debug
    if %ERRORLEVEL% EQU 0 (
        start "" "%EXE%"
    ) else (
        pause
    )
)
