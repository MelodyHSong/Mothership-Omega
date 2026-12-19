@echo off
setlocal
title Mothership Omega v1.0 - Windows Integration Installer
color 0E

echo ================================================================
echo    [+] MOTHERSHIP OMEGA v1.0 - WINDOWS INTEGRATION INSTALLER
echo ================================================================
echo.

set "REL_EXE=src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe"
if not exist "%REL_EXE%" (
    echo [+] Release binary not found yet - building Mothership Omega v1.0...
    call build.bat
    if %ERRORLEVEL% NEQ 0 (
        color 0C
        echo [!] Release build failed. Fix build errors and re-run install.bat.
        pause
        exit /b 1
    )
    echo.
)

set PYTHON_CMD=
where python >nul 2>&1
if %ERRORLEVEL% EQU 0 set PYTHON_CMD=python
if not defined PYTHON_CMD (
    where py >nul 2>&1
    if %ERRORLEVEL% EQU 0 set PYTHON_CMD=py
)
if not defined PYTHON_CMD (
    color 0C
    echo [!] Error: Python was not found in your system PATH.
    pause
    exit /b 1
)

if exist "setup_integration.py" (
    %PYTHON_CMD% "setup_integration.py" --install
) else (
    echo [!] Please run install.bat from the Mothership Omega folder.
    pause
    exit /b 1
)

echo.
echo ================================================================
echo Press any key to exit this installer...
pause >nul
