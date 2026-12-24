<#
.SYNOPSIS
    Tests, publishes, and installs DesktopId locally.

.DESCRIPTION
    Runs the unit test suite (unless -SkipTests is specified), publishes the
    self-contained win-x64 single-file executable using the PortableWinX64
    publish profile, and copies DesktopId.exe to %USERPROFILE%\.local\bin.
    If DesktopId is already running, it is stopped before copying and restarted
    afterward. If it is not running, it is not automatically launched.

.PARAMETER SkipTests
    Skip running unit tests before publishing.

.PARAMETER InstallDir
    Destination directory for DesktopId.exe. Defaults to %USERPROFILE%\.local\bin.

.EXAMPLE
    .\scripts\deploy.ps1

.EXAMPLE
    .\scripts\deploy.ps1 -SkipTests
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [string]$InstallDir = (Join-Path (Join-Path $env:USERPROFILE '.local') 'bin')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repoRoot 'DesktopId.slnx'
$projectPath = Join-Path (Join-Path (Join-Path $repoRoot 'src') 'DesktopId') 'DesktopId.csproj'
$publishedExe = Join-Path (Join-Path (Join-Path $repoRoot 'publish') 'win-x64') 'DesktopId.exe'
$installPath = Join-Path $InstallDir 'DesktopId.exe'

if (-not $SkipTests) {
    Write-Host 'Running unit tests...' -ForegroundColor Cyan
    & dotnet test $solutionPath -c Release
    if ($LASTEXITCODE -ne 0) {
        throw "Unit tests failed with exit code $LASTEXITCODE."
    }
}

Write-Host 'Publishing DesktopId (PortableWinX64)...' -ForegroundColor Cyan
& dotnet publish $projectPath -p:PublishProfile=PortableWinX64
if ($LASTEXITCODE -ne 0) {
    throw "Publish failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path -LiteralPath $publishedExe)) {
    throw "Published binary not found at: $publishedExe"
}

$runningProcesses = @(Get-Process -Name 'DesktopId' -ErrorAction SilentlyContinue)
$wasRunning = $runningProcesses.Count -gt 0

if ($wasRunning) {
    Write-Host 'Stopping running DesktopId instance...' -ForegroundColor Yellow
    foreach ($proc in $runningProcesses) {
        try {
            Stop-Process -Id $proc.Id -Force -ErrorAction Stop
            if (-not $proc.WaitForExit(10000)) {
                throw "Timed out waiting for DesktopId (PID $($proc.Id)) to exit."
            }
        }
        catch {
            if (-not $proc.HasExited) {
                throw "Failed to stop running DesktopId process (PID $($proc.Id)): $_"
            }
        }
    }
}

if (-not (Test-Path -LiteralPath $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
}

Write-Host "Installing DesktopId.exe to $installPath..." -ForegroundColor Cyan
Copy-Item -LiteralPath $publishedExe -Destination $installPath -Force

if ($wasRunning) {
    Write-Host 'Restarting DesktopId...' -ForegroundColor Cyan
    Start-Process -FilePath $installPath
}

Write-Host ''
Write-Host "Installed to: $installPath" -ForegroundColor Green
if ($wasRunning) {
    Write-Host 'DesktopId was running before deployment and has been restarted.'
}
Write-Host 'To launch manually, run:'
Write-Host "  Start-Process `"$installPath`""
