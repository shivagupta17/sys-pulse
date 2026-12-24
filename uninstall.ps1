param(
    [switch]$RemoveSettings
)
$ErrorActionPreference = 'Stop'

# Stop running SysPulse hosted in PowerShell via its PID file
$pidFile = Join-Path $env:APPDATA 'SysPulse\syspulse.pid'
if (Test-Path $pidFile) {
    $savedPid = (Get-Content -Path $pidFile -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($savedPid -match '^\d+$') {
        $proc = Get-Process -Id ([int]$savedPid) -ErrorAction SilentlyContinue
        if ($proc -and $proc.ProcessName -in @('powershell', 'SysPulse')) {
            Stop-Process -Id $proc.Id -Force
            Write-Host "Stopped SysPulse (PID $($proc.Id))." -ForegroundColor Yellow
        }
    }
    Remove-Item -Path $pidFile -Force -ErrorAction SilentlyContinue
}

# Also stop standalone SysPulse.exe if running
$standalone = Get-Process -Name 'SysPulse' -ErrorAction SilentlyContinue
if ($standalone) {
    $standalone | Stop-Process -Force
    Write-Host 'Stopped standalone SysPulse.exe.' -ForegroundColor Yellow
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty -Path $runKey -Name 'SysPulse' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name 'SysPulse'
    Write-Host 'Removed SysPulse from Windows startup.' -ForegroundColor Green
} else {
    Write-Host 'No startup entry found for SysPulse.' -ForegroundColor DarkGray
}

if ($RemoveSettings) {
    $cfgDir = Join-Path $env:APPDATA 'SysPulse'
    if (Test-Path $cfgDir) {
        Remove-Item -Path $cfgDir -Recurse -Force
        Write-Host "Removed settings directory: $cfgDir" -ForegroundColor Green
    }
}
