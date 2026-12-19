@echo off
setlocal
title Mothership Omega - Build Release v1.0
echo ================================================================
echo    [+] MOTHERSHIP OMEGA v1.0 - RELEASE BUILD (.NET 10 LTS)
echo ================================================================
echo.

taskkill /F /IM MothershipCommandDeck.exe >nul 2>&1

dotnet build Mothership.sln -c Release --nologo
if %ERRORLEVEL% NEQ 0 (
    echo.
    echo [!] Build failed with exit code %ERRORLEVEL%.
    exit /b %ERRORLEVEL%
)

echo.
echo [OK] Built: src\Mothership.App\bin\Release\net10.0-windows10.0.19041.0\MothershipCommandDeck.exe
exit /b 0
