param(
    [switch]$NoDetach,
    [switch]$Foreground
)
# SysPulse Launcher — Runs the native C# WPF metrics overlay hidden in the background.
# Uses signed powershell.exe so it works cleanly with Windows 11 Smart App Control.

$ErrorActionPreference = 'Stop'
$scriptPath = $MyInvocation.MyCommand.Path

function Write-SysPulseErrorLog {
    param([string]$Message)
    try {
        $dir = Join-Path $env:APPDATA 'SysPulse'
        if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
        $logPath = Join-Path $dir 'error.log'
        $stamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
        Add-Content -Path $logPath -Value "[$stamp] $Message`r`n" -Encoding UTF8
    } catch { }
}

function Show-SysPulseError {
    param([string]$Message)
    Write-SysPulseErrorLog $Message
    if ($Foreground) {
        Write-Host "SysPulse Error: $Message" -ForegroundColor Red
    } else {
        try {
            Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
            $logPath = Join-Path $env:APPDATA 'SysPulse\error.log'
            [void][System.Windows.Forms.MessageBox]::Show(
                "SysPulse failed to start:`n`n$Message`n`nDetails logged to:`n$logPath",
                'SysPulse Error',
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Error
            )
        } catch { }
    }
}

# By default, relaunch silently in a detached hidden process so your terminal closes/returns immediately.
if (-not $NoDetach -and -not $Foreground) {
    $argLine = "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$scriptPath`" -NoDetach"
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argLine -WindowStyle Hidden
    exit 0
}

# Ensure STA apartment for WPF
if ([System.Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    $argLine = "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$scriptPath`" -NoDetach"
    Start-Process -FilePath 'powershell.exe' -ArgumentList $argLine -WindowStyle Hidden
    exit 0
}

# Hide console window immediately when running detached (handles conhost / Windows Terminal cases)
if ($NoDetach -and -not $Foreground) {
    try {
        Add-Type -Name 'ConsoleHelper' -Namespace 'SysPulseLauncher' -MemberDefinition @'
            [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
            [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
'@ -ErrorAction SilentlyContinue
        $cw = [SysPulseLauncher.ConsoleHelper]::GetConsoleWindow()
        if ($cw -ne [IntPtr]::Zero) {
            [void][SysPulseLauncher.ConsoleHelper]::ShowWindow($cw, 0) # SW_HIDE
        }
    } catch { }
}

try {
    $root = Split-Path -Parent $scriptPath
    $csPath = Join-Path $root 'src\SysPulse.cs'
    if (-not (Test-Path $csPath)) {
        throw "Source file not found: $csPath`nMake sure you extracted the entire SysPulse folder (including the 'src' directory)."
    }

    $wpfDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
    $refs = @(
        (Join-Path $wpfDir 'PresentationFramework.dll'),
        (Join-Path $wpfDir 'PresentationCore.dll'),
        (Join-Path $wpfDir 'WindowsBase.dll'),
        'System.Xaml.dll',
        'System.Windows.Forms.dll',
        'System.Drawing.dll',
        'System.Management.dll'
    )

    $source = Get-Content -Path $csPath -Raw -Encoding UTF8
    Add-Type -TypeDefinition $source -ReferencedAssemblies $refs -IgnoreWarnings

    $startupCmd = "powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$scriptPath`" -NoDetach"
    [SysPulse.Program]::Run($startupCmd)
} catch {
    Show-SysPulseError ($_ | Out-String).Trim()
    exit 1
}
