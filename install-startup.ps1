param(
    [switch]$LaunchNow
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$launcher = Join-Path $root 'SysPulse.ps1'

if (-not (Test-Path $launcher)) {
    throw "SysPulse.ps1 not found at $launcher"
}

$cmd = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$launcher`" -NoDetach"
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
Set-ItemProperty -Path $runKey -Name 'SysPulse' -Value $cmd
Write-Host "Enabled startup for SysPulse." -ForegroundColor Green

if ($LaunchNow) {
    Start-Process -FilePath 'powershell.exe' -ArgumentList "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$launcher`" -NoDetach" -WindowStyle Hidden
    Write-Host 'Launched SysPulse.' -ForegroundColor Cyan
}
