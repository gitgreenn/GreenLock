# ==============================================================================
# Green Lock - Automated Windows Terminal Installer
# Usage:
#   irm https://raw.githubusercontent.com/<USERNAME>/GreenLock/main/install.ps1 | iex
# ==============================================================================

$ErrorActionPreference = 'Stop'

Write-Host ""
Write-Host "  ____                      _                 _    " -ForegroundColor Green
Write-Host " / ___|_ __ ___  ___ _ __  | |    ___   ___  | | __" -ForegroundColor Green
Write-Host "| |  _| '__/ _ \/ _ \ '_ \ | |   / _ \ / __| | |/ /" -ForegroundColor Green
Write-Host "| |_| | | |  __/  __/ | | || |__| (_) | (__  |   < " -ForegroundColor Green
Write-Host " \____|_|  \___|\___|_| |_||_____\___/ \___| |_|\_\" -ForegroundColor Green
Write-Host " High-Performance Military-Grade Encryption Suite (.NET 8 LTS)" -ForegroundColor DarkGray
Write-Host ""

# Determine target repository or direct download URL
$RepoUser = "YOUR_USERNAME"  # Replace with your GitHub username
$RepoName = "GreenLock"

$ReleaseApiUrl = "https://api.github.com/repos/$RepoUser/$RepoName/releases/latest"
$FallbackUrl   = "https://github.com/$RepoUser/$RepoName/releases/latest/download/GreenLockSetup.exe"

$TempInstaller = Join-Path $env:TEMP "GreenLockSetup.exe"

Write-Host "[*] Fetching Green Lock installer..." -ForegroundColor Cyan

try {
    # Attempt to resolve latest release URL from GitHub API
    $Headers = @{ "User-Agent" = "GreenLock-Installer" }
    $Release = Invoke-RestMethod -Uri $ReleaseApiUrl -Headers $Headers -ErrorAction SilentlyContinue
    $DownloadUrl = $null

    if ($Release -and $Release.assets) {
        $Asset = $Release.assets | Where-Object { $_.name -like "*Setup.exe" -or $_.name -like "GreenLock*.exe" } | Select-Object -First 1
        if ($Asset) {
            $DownloadUrl = $Asset.browser_download_url
        }
    }

    if (-not $DownloadUrl) {
        $DownloadUrl = $FallbackUrl
    }

    Write-Host "[*] Downloading installer from $DownloadUrl..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $DownloadUrl -OutFile $TempInstaller -UseBasicParsing

} catch {
    Write-Warning "Could not download directly from GitHub API. Trying fallback mirror..."
    Invoke-WebRequest -Uri $FallbackUrl -OutFile $TempInstaller -UseBasicParsing
}

if (-not (Test-Path $TempInstaller)) {
    Write-Error "Failed to download GreenLockSetup.exe. Please download manually from: $FallbackUrl"
    return
}

Write-Host "[+] Running automated setup..." -ForegroundColor Yellow
$Process = Start-Process -FilePath $TempInstaller -ArgumentList "/S" -Wait -PassThru

if ($Process.ExitCode -eq 0) {
    Remove-Item -Path $TempInstaller -Force -ErrorAction SilentlyContinue
    Write-Host ""
    Write-Host "==================================================================" -ForegroundColor Green
    Write-Host "  Green Lock Installed Successfully!" -ForegroundColor Green
    Write-Host "==================================================================" -ForegroundColor Green
    Write-Host ""
    Write-Host "  [GUI App]" -ForegroundColor White
    Write-Host "  - Open 'Green Lock' from your Desktop or Start Menu" -ForegroundColor DarkGray
    Write-Host "  - Right-click any file/folder in Explorer -> Green Lock -> Encrypt" -ForegroundColor DarkGray
    Write-Host ""
    Write-Host "  [Terminal CLI]" -ForegroundColor White
    Write-Host "  - Open a NEW terminal window and run:" -ForegroundColor DarkGray
    Write-Host "      gl -h" -ForegroundColor Yellow
    Write-Host "      gl encrypt <file or folder>" -ForegroundColor Yellow
    Write-Host "      gl decrypt <file or folder>" -ForegroundColor Yellow
    Write-Host ""
} else {
    Write-Error "Installer exited with code $($Process.ExitCode)."
}
