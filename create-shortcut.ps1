$ErrorActionPreference = 'Stop'

$ws = Split-Path -Parent $MyInvocation.MyCommand.Path
$launcher = Join-Path $ws 'SysPulse.ps1'
$lnkPath = Join-Path $ws 'SysPulse.lnk'

if (-not (Test-Path $launcher)) {
    throw "SysPulse.ps1 not found at $launcher"
}

$wsh = New-Object -ComObject WScript.Shell
$sc = $wsh.CreateShortcut($lnkPath)
$sc.TargetPath = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$sc.Arguments = "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$launcher`" -NoDetach"
$sc.WorkingDirectory = $ws
$sc.WindowStyle = 7
$sc.Description = 'Launch SysPulse system metrics overlay (hidden)'
$sc.IconLocation = "$env:WINDIR\System32\taskmgr.exe,0"
$sc.Save()

Write-Host "Created shortcut: $lnkPath" -ForegroundColor Green
