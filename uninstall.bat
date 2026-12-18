@echo off
title Mothership Omega - Windows Integration Uninstaller
color 0C
chcp 65001 >nul 2>&1

echo ================================================================
echo    [-] MOTHERSHIP OMEGA - TIER 2 INTEGRATION UNINSTALLER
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
    echo [!] Error: Python was not found in your system PATH.
    pause
    exit /b 1
)

if exist "setup_integration.py" (
    %PYTHON_CMD% "setup_integration.py" --uninstall
) else (
    echo [!] Please run uninstall.bat from the Mothership Omega folder.
    pause
    exit /b 1
)

echo.
echo ================================================================
echo Press any key to exit this uninstaller...
pause >nul
