$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$src = Join-Path $root 'src\SysPulse.cs'
$manifest = Join-Path $root 'src\app.manifest'
$distDir = Join-Path $root 'dist'
$outExe = Join-Path $distDir 'SysPulse.exe'

if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir | Out-Null
}

# Stop running instance if rebuilding
$running = Get-Process -Name 'SysPulse' -ErrorAction SilentlyContinue
if ($running) {
    Write-Host 'Stopping running SysPulse instance...' -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 300
}

$argsList = @(
    '/target:winexe',
    '/optimize+',
    '/platform:x64',
    "/out:$outExe",
    "/win32manifest:$manifest",
    "/r:$wpfDir\PresentationFramework.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\WindowsBase.dll",
    '/r:System.Xaml.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Drawing.dll',
    '/r:System.Management.dll',
    $src
)

Write-Host 'Compiling SysPulse.exe...' -ForegroundColor Cyan
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$info = Get-Item $outExe
Write-Host ("Built {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB)) -ForegroundColor Green
