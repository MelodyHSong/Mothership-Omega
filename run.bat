@echo off
title Mothership Omega - Launcher
chcp 65001 >nul 2>&1

:: Launch Møthership Ω cleanly (prefers Windows Terminal profile & PowerShell 7)
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$root = (Get-Location).Path; " ^
  "$boot = Join-Path $root 'bootstrap.ps1'; " ^
  "$wt = Get-Command wt -ErrorAction SilentlyContinue; " ^
  "$pwshWinApps = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\pwsh.exe'; " ^
  "$pwsh = Get-Command pwsh -ErrorAction SilentlyContinue; " ^
  "$shell = if ($pwsh) { $pwsh.Source } elseif (Test-Path $pwshWinApps) { $pwshWinApps } else { 'powershell.exe' }; " ^
  "$wtSettings = Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json'; " ^
  "$hasProfile = (Test-Path $wtSettings) -and ((Get-Content -Raw -Encoding UTF8 $wtSettings) -match 'e94f4d8e-7b21-4c9a-9f12-03a900f80001'); " ^
  "if ($wt -and $hasProfile) { Start-Process $wt.Source -ArgumentList @('-p', ('M' + [char]0x00F8 + 'thership ' + [char]0x03A9), '-d', $root) } " ^
  "elseif ($wt) { Start-Process $wt.Source -ArgumentList @('-d', $root, $shell, '-NoLogo', '-NoExit', '-ExecutionPolicy', 'Bypass', '-File', $boot) } " ^
  "else { & $shell -NoLogo -NoExit -ExecutionPolicy Bypass -File $boot }"
