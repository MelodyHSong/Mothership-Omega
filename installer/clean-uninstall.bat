@echo off
setlocal
title Mothership Omega - Clean Uninstall (Dev Folder Safe)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0CleanUninstall.ps1" %*
echo.
pause
