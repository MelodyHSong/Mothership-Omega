@echo off
title Mothership Omega - Telemetry Overlay
chcp 65001 >nul 2>&1

where pythonw >nul 2>&1
if %ERRORLEVEL% EQU 0 (
    start "" pythonw "overlay.py"
) else (
    start "" python "overlay.py"
)
