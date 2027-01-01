<#
.SYNOPSIS
    Downloads and installs DesktopId from GitHub Releases.

.DESCRIPTION
    Fetches the requested (or latest) release of Desktop ID from GitHub
    (ufolab-dev/desktop-id), verifies its SHA-256 checksum against
    SHA256SUMS.txt, installs DesktopId.exe to %USERPROFILE%\.local\bin, and
    creates (or updates) a DesktopId.lnk shortcut in the Windows Startup
    folder (shell:startup) unless -NoStartup is specified. If DesktopId is
    already running, it is stopped before replacing the binary and restarted
    afterward.

.PARAMETER Version
    Release tag to install (for example, 'v0.1.0') or 'latest'. Defaults to 'latest'.

.PARAMETER FrameworkDependent
    Download the smaller framework-dependent build (DesktopId-win-x64.exe),
    which requires the .NET 10 Desktop Runtime. By default, the self-contained
    standalone build (DesktopId-win-x64-standalone.exe) is installed.

.PARAMETER InstallDir
    Destination directory for DesktopId.exe. Defaults to %USERPROFILE%\.local\bin.

.PARAMETER Launch
    Start DesktopId after installation even if it was not already running.

.PARAMETER NoStartup
    Skip creating (or updating) the DesktopId.lnk shortcut in the Windows
    Startup folder (shell:startup).

.EXAMPLE
    irm https://raw.githubusercontent.com/ufolab-dev/desktop-id/main/scripts/install.ps1 | iex

.EXAMPLE
    & ([scriptblock]::Create((irm https://raw.githubusercontent.com/ufolab-dev/desktop-id/main/scripts/install.ps1))) -FrameworkDependent -Launch

.EXAMPLE
    .\scripts\install.ps1 -Version v0.1.0 -NoStartup -Launch
#>
[CmdletBinding()]
param(
    [string]$Version = 'latest',
    [switch]$FrameworkDependent,
    [string]$InstallDir = (Join-Path (Join-Path $env:USERPROFILE '.local') 'bin'),
    [switch]$Launch,
    [switch]$NoStartup
)

& {
    param(
        [string]$Version,
        [switch]$FrameworkDependent,
        [string]$InstallDir,
        [switch]$Launch,
        [switch]$NoStartup
    )

    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'

    if ($PSVersionTable.PSVersion.Major -lt 6) {
        [Net.ServicePointManager]::SecurityProtocol =
            [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    }

    $repo = 'ufolab-dev/desktop-id'
    $assetName = if ($FrameworkDependent) {
        'DesktopId-win-x64.exe'
    }
    else {
        'DesktopId-win-x64-standalone.exe'
    }
    $checksumsAssetName = 'SHA256SUMS.txt'

    $headers = @{
        'User-Agent' = 'DesktopId-Installer'
        'Accept'     = 'application/vnd.github+json'
    }

    if ([string]::IsNullOrWhiteSpace($Version) -or $Version -eq 'latest') {
        $releaseApiUrl = "https://api.github.com/repos/$repo/releases/latest"
    }
    else {
        $normalizedTag = if ($Version.StartsWith('v', [StringComparison]::OrdinalIgnoreCase)) {
            $Version
        }
        else {
            "v$Version"
        }
        $releaseApiUrl = "https://api.github.com/repos/$repo/releases/tags/$normalizedTag"
    }

    Write-Host "Fetching release metadata from $repo ($Version)..." -ForegroundColor Cyan
    try {
        $release = Invoke-RestMethod -Uri $releaseApiUrl -Headers $headers -Method Get
    }
    catch {
        $statusCode = $null
        if ($_.Exception.Response -and $_.Exception.Response.StatusCode) {
            $statusCode = [int]$_.Exception.Response.StatusCode
        }
        if ($statusCode -eq 404) {
            throw "Release '$Version' was not found at https://github.com/$repo/releases."
        }
        throw "Failed to fetch release metadata from ${releaseApiUrl}: $_"
    }

    $releaseTag = $release.tag_name
    $binaryAsset = $release.assets | Where-Object { $_.name -eq $assetName } | Select-Object -First 1
    if ($null -eq $binaryAsset) {
        throw "Release $releaseTag does not contain expected asset '$assetName'."
    }

    $checksumsAsset = $release.assets | Where-Object { $_.name -eq $checksumsAssetName } | Select-Object -First 1
    if ($null -eq $checksumsAsset) {
        throw "Release $releaseTag does not contain '$checksumsAssetName' for checksum verification."
    }

    $resolvedInstallDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallDir)
    $tempDir = Join-Path ([IO.Path]::GetTempPath()) ("desktop-id-install-" + [Guid]::NewGuid().ToString('N'))
    $tempExe = Join-Path $tempDir $assetName
    $tempChecksums = Join-Path $tempDir $checksumsAssetName
    $installPath = Join-Path $resolvedInstallDir 'DesktopId.exe'

    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

    try {
        Write-Host "Downloading $assetName ($releaseTag)..." -ForegroundColor Cyan
        $previousProgressPreference = $ProgressPreference
        try {
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -Uri $binaryAsset.browser_download_url -OutFile $tempExe -Headers $headers -UseBasicParsing
            Invoke-WebRequest -Uri $checksumsAsset.browser_download_url -OutFile $tempChecksums -Headers $headers -UseBasicParsing
        }
        finally {
            $ProgressPreference = $previousProgressPreference
        }

        Write-Host 'Verifying SHA-256 checksum...' -ForegroundColor Cyan
        $expectedHash = $null
        foreach ($line in (Get-Content -LiteralPath $tempChecksums)) {
            if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(.+?)\s*$') {
                if ($Matches[2] -eq $assetName) {
                    $expectedHash = $Matches[1].ToLowerInvariant()
                    break
                }
            }
        }

        if ($null -eq $expectedHash) {
            throw "Checksum entry for '$assetName' was not found in $checksumsAssetName."
        }

        $actualHash = (Get-FileHash -LiteralPath $tempExe -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualHash -ne $expectedHash) {
            throw "SHA-256 checksum mismatch for $assetName. Expected $expectedHash, got $actualHash."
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

        if (-not (Test-Path -LiteralPath $resolvedInstallDir)) {
            New-Item -ItemType Directory -Path $resolvedInstallDir -Force | Out-Null
        }

        Write-Host "Installing DesktopId $releaseTag to $installPath..." -ForegroundColor Cyan
        Copy-Item -LiteralPath $tempExe -Destination $installPath -Force

        $startupShortcutPath = $null
        if (-not $NoStartup) {
            $startupDir = [Environment]::GetFolderPath('Startup')
            if ([string]::IsNullOrWhiteSpace($startupDir)) {
                throw 'Could not resolve the Windows Startup folder path.'
            }
            if (-not (Test-Path -LiteralPath $startupDir)) {
                New-Item -ItemType Directory -Path $startupDir -Force | Out-Null
            }

            $startupShortcutPath = Join-Path $startupDir 'DesktopId.lnk'
            Write-Host "Creating Windows startup shortcut at $startupShortcutPath..." -ForegroundColor Cyan

            $shell = New-Object -ComObject WScript.Shell
            try {
                $shortcut = $shell.CreateShortcut($startupShortcutPath)
                try {
                    $shortcut.TargetPath = $installPath
                    $shortcut.WorkingDirectory = $resolvedInstallDir
                    $shortcut.Description = 'Desktop ID - Virtual desktop indicator'
                    $shortcut.Save()
                }
                finally {
                    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut)
                }
            }
            finally {
                [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
            }
        }

        if ($wasRunning -or $Launch) {
            Write-Host 'Starting DesktopId...' -ForegroundColor Cyan
            Start-Process -FilePath $installPath
        }

        Write-Host ''
        Write-Host "Installed DesktopId $releaseTag to: $installPath" -ForegroundColor Green
        if (-not $NoStartup) {
            Write-Host "Startup shortcut created at: $startupShortcutPath"
        }
        if ($wasRunning) {
            Write-Host 'DesktopId was running before installation and has been restarted.'
        }
        elseif ($Launch) {
            Write-Host 'DesktopId has been started.'
        }
        else {
            Write-Host 'To launch manually, run:'
            Write-Host "  Start-Process `"$installPath`""
        }
    }
    finally {
        if (Test-Path -LiteralPath $tempDir) {
            Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
} -Version $Version -FrameworkDependent:$FrameworkDependent -InstallDir $InstallDir -Launch:$Launch -NoStartup:$NoStartup
