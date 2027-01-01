# Desktop ID

[![CI](https://github.com/ufolab-dev/desktop-id/actions/workflows/ci.yml/badge.svg)](https://github.com/ufolab-dev/desktop-id/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/ufolab-dev/desktop-id)](https://github.com/ufolab-dev/desktop-id/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Displays the active Windows virtual desktop number in the system tray.

## Icon Styles

Preview of the 7 built-in tray icon styles shown in simulated dark and light Windows 11 taskbars (switchable from the tray icon's right-click menu):

![Desktop ID tray icon styles preview](docs/icon-styles.png)

## Features

- Tracks the active Windows virtual desktop in real time via the Windows registry (with automatic polling fallback).
- Adapts automatically to light and dark Windows taskbar themes.
- 7 selectable tray icon styles via the system tray right-click menu.
- Briefly highlights the tray icon with an inverted badge when switching virtual desktops (toggleable from the tray menu).
- Persists preferences in `%USERPROFILE%\.config\desktop-id\settings.json`.
- Single-instance guard prevents duplicate tray icons.

## Requirements

- Windows 10 (version 1607 / build 14393) or newer (Windows 10 & Windows 11, x64).
- **Standalone build:** no prerequisites.
- **Framework-dependent build:** [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64).

## Installation

### Quick install / update (PowerShell)

Installs the latest release to `%USERPROFILE%\.local\bin\DesktopId.exe`, verifies its SHA-256 checksum, creates a Windows startup shortcut (`shell:startup`), and automatically restarts Desktop ID if it is already running:

```powershell
irm https://raw.githubusercontent.com/ufolab-dev/desktop-id/main/scripts/install.ps1 | iex
```

To install the lightweight framework-dependent build or launch immediately after installing:

```powershell
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/ufolab-dev/desktop-id/main/scripts/install.ps1))) -FrameworkDependent -Launch
```

You can also skip creating the startup shortcut (`-NoStartup`), pin a specific version (`-Version v0.1.0`), or choose a custom directory (`-InstallDir C:\path\to\dir`). Re-run the command anytime to update to the latest release.

### Manual download

Download a binary from the [Releases](https://github.com/ufolab-dev/desktop-id/releases) page:

- **`DesktopId-win-x64-standalone.exe`** *(Recommended)* — Self-contained single-file executable (~49 MB); no .NET runtime required.
- **`DesktopId-win-x64.exe`** — Lightweight single-file executable (~200 KB); requires the .NET 10 Desktop Runtime.

> **Note on Windows SmartScreen:** Because release binaries are unsigned, Windows may display a *"Windows protected your PC"* prompt the first time you run it. Click **More info → Run anyway** if you trust the binary (you can verify its hash against `SHA256SUMS.txt` on the release page).

### Launch at Windows startup

The PowerShell installer automatically creates (or updates) `DesktopId.lnk` in your Windows Startup folder (`shell:startup`) unless `-NoStartup` is passed.

If you installed manually, you can set up the shortcut yourself:

1. Press `Win + R`, type `shell:startup`, and press **Enter**.
2. Right-click inside the Startup folder → **New → Shortcut**, and point it to `%USERPROFILE%\.local\bin\DesktopId.exe` (or wherever you saved the executable).

## Configuration

Settings are saved automatically as JSON (and reloaded live when edited) at:

```text
%USERPROFILE%\.config\desktop-id\settings.json
```

Stored settings:
- `iconStyle`: selected tray icon style (`DesktopTaskbar`, `StackedDesktops`, `Monitor`, `RoundedBadge`, `Carousel`, `Laptop`, `PlainNumber`).
- `highlightOnSwitch`: briefly inverts the tray icon when switching virtual desktops (`true` by default).
- `highlightDurationMs`: duration in milliseconds to hold the inverted switch highlight (`500` by default; clamped to `50`–`10000`).

## Building from Source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
# Run unit tests
dotnet test DesktopId.slnx -c Release

# Publish standalone single-file executable (outputs to publish\win-x64\DesktopId.exe)
dotnet publish src/DesktopId/DesktopId.csproj -p:PublishProfile=PortableWinX64

# Or run tests, publish, and install to %USERPROFILE%\.local\bin in one step
.\scripts\deploy.ps1
```

## License

MIT — see [LICENSE](LICENSE).
