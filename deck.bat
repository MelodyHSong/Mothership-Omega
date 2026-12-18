@echo off
title Mothership Omega - Command Deck
chcp 65001 >nul 2>&1

where pythonw >nul 2>&1
if %ERRORLEVEL% EQU 0 (
    start "" pythonw "deck.py"
) else (
    start "" python "deck.py"
)
