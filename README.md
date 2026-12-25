# SysPulse

A lightweight, minimalist Windows 11 system metrics overlay written in native C# (WPF + Win32) with **zero third-party installs** and **no `explorer.exe` injection**.

Displays real-time:
- **CPU** usage (`GetSystemTimes`) + optional **temperature** (°C / °F)
- **GPU** usage + VRAM & **temperature** (°C / °F) via direct **NVML** `nvml.dll` (no `nvidia-smi` subprocess overhead)
- **RAM** usage + used/total GB in hover tooltip (`GlobalMemoryStatusEx`)
- **Game FPS** (optional, zero game injection — via **RTSS Shared Memory** or native **DXGI / D3D9 ETW**)
- **Internet Download & Upload** speed (active physical adapters, IPv4 + IPv6)

## Why `SysPulse.ps1`?
On PCs with **Windows 11 Smart App Control** enabled, unsigned locally compiled `.exe` files are blocked. `SysPulse.ps1` runs the exact same native C# WPF source (`src\SysPulse.cs`) directly inside Microsoft-signed `powershell.exe` with no security policy changes needed.

*(If you later want a standalone `.exe` on a machine with Smart App Control off or code-signing configured, `.\build.ps1` compiles `src\SysPulse.cs` to `dist\SysPulse.exe`.)*

## Features
- **Custom metric visibility (`Show Metrics`):** toggle CPU Usage, CPU Temperature, GPU Usage, GPU Temperature, RAM Usage, Game FPS, Download Speed, and Upload Speed independently (for example, show only GPU usage + download/upload speeds)
- **Independent temperature units (`Temperature Units`):** choose °C or °F separately for CPU and GPU temperatures (with subtle warm/hot color thresholds at 75°C / 90°C)
- **Docked to Taskbar** by default (sits cleanly left of the Windows 11 system tray) or switchable to **Floating** mode (drag anywhere across monitors)
- **Multi-Monitor support (`Screen`):** move the taskbar/floating overlay to any connected display (`Main Screen` by default), with automatic fallback if a display is disconnected and per-monitor fullscreen detection
- **Two layouts:** `Single-Line` pill or `Two-Row Compact` stack
- **Auto Dark/Light theme** matching Windows 11 (`SystemUsesLightTheme`), with manual Light/Dark override
- **Tabular monospace digits** so numbers never jitter horizontally
- **Micro usage bars** with subtle amber (70%+) and red (90%+) thresholds (toggleable)
- **Auto-hides** during fullscreen games/videos and when the taskbar auto-hides
- **Click-Through (Lock)** mode, **Bytes/s vs Bits/s** toggle, **0.5s / 1s / 2s** refresh rate
- **Double-click** widget or tray icon to open Task Manager
- **Shift + Drag** horizontally in Taskbar mode to fine-tune placement
- Settings stored in `%APPDATA%\SysPulse\settings.ini`

> **CPU Temperature Note:** Windows does not provide a built-in unprivileged CPU die temperature API on all desktop motherboards (e.g., many AMD Ryzen / Intel desktop systems). SysPulse reads CPU temperature automatically in priority order from **LibreHardwareMonitor WMI** (`root\LibreHardwareMonitor`), **OpenHardwareMonitor WMI** (`root\OpenHardwareMonitor`), Windows **`ThermalZoneInformation`**, and **`MSAcpi_ThermalZoneTemperature`**. If none of those expose a sensor on your PC, CPU temperature shows `--°C` / `--°F`. Running LibreHardwareMonitor (with its WMI provider active) enables live CPU die/package readings automatically without restarting SysPulse.

> **Game FPS Note:** SysPulse reads FPS **without injecting DLLs into games** (safe with anti-cheat). When `Game FPS` is enabled in `Show Metrics`, it automatically uses:
> 1. **RTSS Shared Memory (`RTSSSharedMemoryV2`)** — works without Administrator rights whenever MSI Afterburner / RivaTuner Statistics Server is running.
> 2. **Native Windows DXGI / D3D9 ETW (`Present_Start`)** — zero third-party tools needed, requires either running SysPulse as **Administrator** or adding your Windows user once to the `Performance Log Users` group (`net localgroup "Performance Log Users" "%USERNAME%" /add`, then sign out and back in).

## Run
Run `.\create-shortcut.ps1` once to generate a double-clickable **`SysPulse.lnk`** (launches silently with no PowerShell window), or run directly:
```powershell
.\SysPulse.ps1
```
`SysPulse.ps1` automatically detaches into a hidden background process and returns your prompt immediately. Pass `-Foreground` only if you want to keep output/errors attached to a terminal.

## Run at Windows Startup (Optional, User-Level)
```powershell
.\install-startup.ps1 -LaunchNow
```
Or toggle **Start with Windows** directly from the right-click menu.

## Revert / Uninstall
```powershell
.\uninstall.ps1                  # stops app and removes startup entry
.\uninstall.ps1 -RemoveSettings  # also removes %APPDATA%\SysPulse
```
