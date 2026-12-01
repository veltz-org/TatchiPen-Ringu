param(
    [string]$Version = '2.1.0',
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'package-release.ps1') -Version $Version
if ($LASTEXITCODE -ne 0) { throw "Packaging failed." }

$setupPath = Join-Path $repoRoot "dist\TatchiPenRingu-Setup-v$Version.exe"
Write-Host "Installing TatchiPen Ringu via Inno Setup installer ($setupPath)..." -ForegroundColor Cyan
$proc = Start-Process -FilePath $setupPath -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS="startmenuicon,autostart"' -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "Installer exited with code $($proc.ExitCode)." }

$installedExe = Join-Path $env:LOCALAPPDATA 'Programs\TatchiPen Ringu\TatchiPenRingu.exe'
if (-not (Test-Path $installedExe)) { throw "Installed executable missing at $installedExe" }
Write-Host "Installed cleanly to $installedExe" -ForegroundColor Green

if (-not $NoLaunch) {
    Start-Process -FilePath $installedExe -ArgumentList '--minimized'
    Write-Host "TatchiPen Ringu launched in system tray." -ForegroundColor Green
}
