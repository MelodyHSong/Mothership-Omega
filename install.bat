@echo off
title Mothership Omega - Windows Integration Installer
color 0E
chcp 65001 >nul 2>&1

echo ================================================================
echo    [+] MOTHERSHIP OMEGA - TIER 2 INTEGRATION INSTALLER
echo ================================================================
echo.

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
    powershell -NoProfile -Command "$d = Split-Path -Parent $MyInvocation.MyCommand.Path; & '%PYTHON_CMD%' (Join-Path (Get-Location).Path 'setup_integration.py') --install"
)

echo.
echo ================================================================
echo Press any key to exit this installer...
pause >nul
