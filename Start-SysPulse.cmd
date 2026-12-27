@echo off
setlocal
set "ROOT=%~dp0"

if not exist "%ROOT%src\SysPulse.cs" (
    echo [SysPulse] ERROR: Could not find "%ROOT%src\SysPulse.cs"
    echo Make sure you extracted the ENTIRE zip archive before running this file.
    echo.
    pause
    exit /b 1
)

if not exist "%ROOT%SysPulse.ps1" (
    echo [SysPulse] ERROR: Could not find "%ROOT%SysPulse.ps1"
    echo.
    pause
    exit /b 1
)

:: Unblock files extracted from a GitHub zip (removes Mark of the Web)
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%ROOT%' -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue" >nul 2>&1

:: Launch SysPulse silently with ExecutionPolicy Bypass (errors log to %APPDATA%\SysPulse\error.log and show a popup)
start "" powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "%ROOT%SysPulse.ps1" -NoDetach
exit /b 0
