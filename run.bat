@echo off
setlocal
title Mothership Omega - Command Deck

set "REL_EXE=src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
set "DBG_EXE=src\Mothership.App\bin\Debug\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"

if exist "%REL_EXE%" (
    start "" "%REL_EXE%" %*
    exit /b 0
)

if exist "%DBG_EXE%" (
    start "" "%DBG_EXE%" %*
    exit /b 0
)

echo [+] Building Mothership Omega v1.0 (Release)...
call build.bat
if %ERRORLEVEL% NEQ 0 (
    pause
    exit /b %ERRORLEVEL%
)

start "" "%REL_EXE%" %*
exit /b 0
