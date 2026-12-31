@echo off
setlocal
set "APP_DIR=%~dp0"
set "DECK_EXE=%APP_DIR%MothershipCommandDeck.exe"

if "%~1"=="" (
    start "" "%DECK_EXE%"
    exit /b 0
)

if /I "%~1"=="deck"      start "" "%DECK_EXE%" & exit /b 0
if /I "%~1"=="gui"       start "" "%DECK_EXE%" & exit /b 0
if /I "%~1"=="notes"     start "" "%DECK_EXE%" --notes & exit /b 0
if /I "%~1"=="snooper"   start "" "%DECK_EXE%" --snooper & exit /b 0
if /I "%~1"=="visor"     start "" "%DECK_EXE%" --visor & exit /b 0
if /I "%~1"=="audio"     start "" "%DECK_EXE%" --audio & exit /b 0
if /I "%~1"=="alchemy"   start "" "%DECK_EXE%" --alchemy & exit /b 0
if /I "%~1"=="prism"     start "" "%DECK_EXE%" --prism & exit /b 0
if /I "%~1"=="cipher"    start "" "%DECK_EXE%" --prism & exit /b 0
if /I "%~1"=="glyphs"    start "" "%DECK_EXE%" --glyphs & exit /b 0
if /I "%~1"=="charmap"   start "" "%DECK_EXE%" --glyphs & exit /b 0
if /I "%~1"=="kaomoji"   start "" "%DECK_EXE%" --glyphs & exit /b 0
if /I "%~1"=="inspector" start "" "%DECK_EXE%" --inspector & exit /b 0
if /I "%~1"=="forge"     start "" "%DECK_EXE%" --forge & exit /b 0
if /I "%~1"=="start"     start "" "%DECK_EXE%" --start & exit /b 0
if /I "%~1"=="apps"      start "" "%DECK_EXE%" --start & exit /b 0
if /I "%~1"=="clip"      start "" "%DECK_EXE%" --clipboard & exit /b 0
if /I "%~1"=="clipboard" start "" "%DECK_EXE%" --clipboard & exit /b 0
if /I "%~1"=="launcher"  start "" "%DECK_EXE%" --launcher & exit /b 0

start "" "%DECK_EXE%" %*
exit /b 0
