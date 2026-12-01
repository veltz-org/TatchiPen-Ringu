param(
    [string]$Version = '1.4.0'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$projPath = Join-Path $repoRoot 'src\TatchiPenRingu\TatchiPenRingu.csproj'
$issPath  = Join-Path $repoRoot 'installer\TatchiPenRingu.iss'
$iconPath = Join-Path $repoRoot 'assets\TatchiPenRingu.ico'
$publishDir = Join-Path $repoRoot 'publish'
$distDir = Join-Path $repoRoot 'dist'

if (-not (Test-Path $iconPath)) {
    throw "Required app icon missing at $iconPath"
}

# Clean publish directory so no stale or cloud-sync temp files ever get bundled
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

Write-Host "Publishing self-contained TatchiPen Ringu v$Version (win-x64)..." -ForegroundColor Cyan
dotnet publish $projPath -c Release -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -p:Version=$Version `
    -p:AssemblyVersion="$Version.0" `
    -p:FileVersion="$Version.0" `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

# Strip any cloud-sync metadata files if a sync client touched publish/ during build
Get-ChildItem -Path $publishDir -Force -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^(\.tmp\.drive|desktop\.ini$|thumbs\.db$)' } |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

# Verify --healthcheck on published self-contained exe
$pubExe = Join-Path $publishDir 'TatchiPenRingu.exe'
$hc = Start-Process -FilePath $pubExe -ArgumentList '--healthcheck' -Wait -PassThru -WindowStyle Hidden
if ($hc.ExitCode -ne 0) { throw "Published executable healthcheck failed (exit code $($hc.ExitCode))." }

# Brief settle so Windows Defender / AV scan finishes reading the newly compiled self-contained exe
Start-Sleep -Milliseconds 700

# 1. Portable / Auto-Updater ZIP (self-contained single executable, FileShare.Read safe)
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipName = "TatchiPenRingu-v$Version-win-x64.zip"
$zipPath = Join-Path $distDir $zipName
for ($attempt = 1; $attempt -le 5; $attempt++) {
    try {
        if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
        $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            $entry = $zip.CreateEntry('TatchiPenRingu.exe', [System.IO.Compression.CompressionLevel]::Optimal)
            $inStream = [System.IO.File]::Open($pubExe, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
            try {
                $outStream = $entry.Open()
                try { $inStream.CopyTo($outStream) } finally { $outStream.Dispose() }
            } finally { $inStream.Dispose() }
        } finally { $zip.Dispose() }
        break
    } catch {
        if ($attempt -eq 5) { throw }
        Start-Sleep -Milliseconds (500 * $attempt)
    }
}

# 2. Standard Windows Setup Wizard (.exe) via Inno Setup 6
$isccCandidates = @(
    (Get-Command iscc -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source),
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) }

$iscc = $isccCandidates | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 compiler (ISCC.exe) not found." }

Write-Host "Compiling Windows Setup Wizard with $iscc..." -ForegroundColor Cyan
& $iscc "/DMyAppVersion=$Version" $issPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }

$setupName = "TatchiPenRingu-Setup-v$Version.exe"
$setupPath = Join-Path $distDir $setupName
if (-not (Test-Path $setupPath)) { throw "Expected installer not found at $setupPath" }

# 3. SHA-256 Checksum Manifest for BOTH artifacts
$zipHash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$setupHash = (Get-FileHash -Path $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaFile = Join-Path $distDir 'checksums.sha256'
Set-Content -Path $shaFile -Value @(
    "$zipHash  $zipName"
    "$setupHash  $setupName"
) -Encoding Ascii

Write-Host "Release artifacts ready:" -ForegroundColor Green
Write-Host "  Installer: $setupPath ($setupHash)" -ForegroundColor Cyan
Write-Host "  UpdateZip: $zipPath ($zipHash)" -ForegroundColor Cyan
