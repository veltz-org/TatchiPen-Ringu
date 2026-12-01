using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using TatchiPenRingu.Core;

namespace TatchiPenRingu.Services;

public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? InstallerUrl,
    string? ChecksumUrl,
    string? ReleaseNotes,
    string? ReleasePageUrl,
    string Message,
    string? DownloadFileName = null,
    string? InstallerFileName = null,
    bool RequiresPrivateAuth = false);

public sealed record UpdateApplyResult(bool Success, string Message, bool RequiresRestart);

/// <summary>
/// Hardened GitHub Releases auto-updater for TatchiPen Ringu (veltz-org/TatchiPen-Ringu):
/// - Strictly enforces HTTPS + pinned GitHub host allowlist across ALL redirects.
/// - Supports private GitHub repositories cleanly via an optional read-only TATCHIPEN_GITHUB_TOKEN
///   environment variable (Bearer token is sent ONLY to api.github.com and NEVER forwarded on CDN redirects).
/// - Requires mandatory SHA-256 checksum verification before extracting or launching anything.
/// - Protects ZIP extraction against Zip-Slip path traversal and unexpected file types.
/// - Validates PE header + pre/post-swap --healthcheck with isolated staging directories and automatic rollback.
/// </summary>
public sealed class AutoUpdateService
{
    private static readonly HttpClient Http = CreateHttpClient();
    private static readonly HashSet<string> AllowedZipExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".json", ".pdb"
    };

    private static string? _cachedGhCliToken;
    private static long _cachedGhCliTokenCheckedMs;

    public static string? ResolveOptionalGitHubToken()
    {
        string? tok = Environment.GetEnvironmentVariable("TATCHIPEN_GITHUB_TOKEN");
        if (string.IsNullOrWhiteSpace(tok))
            tok = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrWhiteSpace(tok))
            return tok.Trim();

        // Optional convenience fallback: read official GitHub CLI ('gh auth token') in memory only (never stored on disk
        // and sent strictly to api.github.com) so signed-in private-repo owners get seamless 1-click updates!
        long now = Environment.TickCount64;
        if (_cachedGhCliTokenCheckedMs != 0 && (now - _cachedGhCliTokenCheckedMs) < 300_000)
            return _cachedGhCliToken;

        _cachedGhCliTokenCheckedMs = now;
        _cachedGhCliToken = TryReadGhCliTokenInMemory();
        return _cachedGhCliToken;
    }

    private static string? TryReadGhCliTokenInMemory()
    {
        try
        {
            var psi = new ProcessStartInfo("gh", "auth token")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            string output = proc.StandardOutput.ReadToEnd().Trim();
            if (!proc.WaitForExit(2500) || proc.ExitCode != 0) return null;
            if (string.IsNullOrWhiteSpace(output) || output.Contains(' ') || output.Length < 12) return null;
            return output;
        }
        catch
        {
            return null;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppPaths.AppInternalName, AppPaths.CurrentVersion));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        string apiUrl = $"https://api.github.com/repos/{AppPaths.GitHubOwner}/{AppPaths.GitHubRepo}/releases/latest";
        bool hasToken = !string.IsNullOrWhiteSpace(ResolveOptionalGitHubToken());
        try
        {
            using var resp = await SendVerifiedHttpsGetAsync(apiUrl, HttpCompletionOption.ResponseContentRead, isBinaryAsset: false, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    string privMsg = hasToken
                        ? $"Could not access private repo {AppPaths.GitHubOwner}/{AppPaths.GitHubRepo} (HTTP {(int)resp.StatusCode}). Verify your TATCHIPEN_GITHUB_TOKEN has read-only Contents/Releases permission."
                        : $"{AppPaths.GitHubOwner}/{AppPaths.GitHubRepo} is a private repository. Click 'Open Releases Page' to download while signed into GitHub, or set a read-only TATCHIPEN_GITHUB_TOKEN environment variable for automatic in-app checks.";
                    return new UpdateCheckResult(
                        false, false, AppPaths.CurrentVersion, AppPaths.CurrentVersion,
                        null, null, null, null, $"{AppPaths.GitHubRepoUrl}/releases",
                        privMsg, RequiresPrivateAuth: true);
                }

                return new UpdateCheckResult(
                    false, false, AppPaths.CurrentVersion, AppPaths.CurrentVersion,
                    null, null, null, null, $"{AppPaths.GitHubRepoUrl}/releases",
                    $"Could not check GitHub Releases (HTTP {(int)resp.StatusCode}).");
            }

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseGitHubReleaseJson(json, AppPaths.CurrentVersion, preferApiAssetUrls: hasToken);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Update check failed: {ex.Message}");
            return new UpdateCheckResult(
                false, false, AppPaths.CurrentVersion, AppPaths.CurrentVersion,
                null, null, null, null, $"{AppPaths.GitHubRepoUrl}/releases",
                $"Update check unavailable: {ex.Message}");
        }
    }

    public static UpdateCheckResult ParseGitHubReleaseJson(string json, string currentVersion, bool preferApiAssetUrls = false)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? currentVersion) : currentVersion;
        string latest = NormalizeVersion(tagName);
        string notes = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";
        string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? "") : "";
        if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(htmlUrl, out _))
            htmlUrl = $"{AppPaths.GitHubRepoUrl}/releases";

        string? zipUrl = null;
        string? zipName = null;
        string? setupUrl = null;
        string? setupName = null;
        string? shaUrl = null;
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                var apiAssetUrl = asset.TryGetProperty("url", out var aEl) ? aEl.GetString() : null;
                var browserUrl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() : null;
                var chosenUrl = preferApiAssetUrls && InputSanitizer.TryValidateTrustedGitHubHttpsUrl(apiAssetUrl, out _)
                    ? apiAssetUrl
                    : browserUrl;

                // Strictly reject non-HTTPS or non-GitHub asset URLs!
                if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(chosenUrl, out _))
                    continue;

                if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && name.Contains("TatchiPenRingu", StringComparison.OrdinalIgnoreCase))
                {
                    zipUrl = chosenUrl;
                    zipName = name;
                }
                else if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    setupUrl = chosenUrl;
                    setupName = name;
                }
                else if (name.Contains("sha256", StringComparison.OrdinalIgnoreCase))
                {
                    shaUrl = chosenUrl;
                }
            }
        }

        bool isNewer = IsNewerVersion(latest, currentVersion);
        string msg = isNewer
            ? $"Update v{latest} is available (installed: v{currentVersion})."
            : $"{AppPaths.AppDisplayName} v{currentVersion} is up to date.";

        return new UpdateCheckResult(true, isNewer, currentVersion, latest, zipUrl, setupUrl, shaUrl, notes, htmlUrl, msg, zipName, setupName);
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        if (Version.TryParse(NormalizeVersion(candidate), out var vCand) &&
            Version.TryParse(NormalizeVersion(current), out var vCur))
        {
            return vCand > vCur;
        }
        return false;
    }

    public static string NormalizeVersion(string v)
    {
        v = v.Trim().TrimStart('v', 'V');
        int dash = v.IndexOf('-');
        if (dash > 0) v = v[..dash];
        var parts = v.Split('.');
        if (parts.Length == 2) v += ".0";
        return v;
    }

    public async Task<UpdateApplyResult> DownloadStageAndLaunchUpdaterAsync(
        UpdateCheckResult check,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        if (!check.UpdateAvailable || (string.IsNullOrWhiteSpace(check.DownloadUrl) && string.IsNullOrWhiteSpace(check.InstallerUrl)))
        {
            return new UpdateApplyResult(false, "No downloadable update package found.", false);
        }

        // Security requirement: checksum manifest MUST be present over verified GitHub HTTPS
        if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(check.ChecksumUrl, out _))
        {
            return new UpdateApplyResult(false, "Security check failed: release is missing a verified HTTPS SHA-256 checksum manifest.", false);
        }

        string runDir = Path.Combine(AppPaths.UpdateDir, "run-" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            AppPaths.EnsureDirectories();
            CleanupOldStagingRuns();
            Directory.CreateDirectory(runDir);

            progress?.Report("Downloading SHA-256 checksum manifest...");
            string manifestContent;
            using (var shaResp = await SendVerifiedHttpsGetAsync(check.ChecksumUrl!, HttpCompletionOption.ResponseContentRead, isBinaryAsset: true, ct).ConfigureAwait(false))
            {
                shaResp.EnsureSuccessStatusCode();
                manifestContent = await shaResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }

            // Prefer ZIP + mandatory SHA-256 + Zip-Slip protection + pre-swap healthcheck + atomic rollback
            if (InputSanitizer.TryValidateTrustedGitHubHttpsUrl(check.DownloadUrl, out var zipUri))
            {
                string stagingDir = Path.Combine(runDir, "staging");
                string rawZipName = !string.IsNullOrWhiteSpace(check.DownloadFileName)
                    ? check.DownloadFileName
                    : Path.GetFileName(zipUri!.LocalPath);
                string zipName = InputSanitizer.SanitizeFileName(rawZipName, "update.zip");
                string zipPath = Path.Combine(runDir, zipName);
                Directory.CreateDirectory(stagingDir);

                progress?.Report($"Downloading {AppPaths.AppDisplayName} v{check.LatestVersion} over HTTPS...");
                using (var resp = await SendVerifiedHttpsGetAsync(check.DownloadUrl!, HttpCompletionOption.ResponseHeadersRead, isBinaryAsset: true, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    await using var dst = File.Create(zipPath);
                    await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                }

                progress?.Report("Verifying mandatory SHA-256 checksum...");
                var actualSha = ComputeSha256Hex(zipPath);
                if (!VerifyChecksumManifest(manifestContent, zipName, actualSha))
                {
                    SafeDeleteDirectory(runDir);
                    return new UpdateApplyResult(false, "SHA-256 checksum verification failed! Update aborted safely.", false);
                }

                progress?.Report("Extracting package with path-traversal protection...");
                ExtractZipSafely(zipPath, stagingDir);

                string stagedExe = FindStagedExecutable(stagingDir)
                    ?? throw new InvalidDataException("Update package does not contain TatchiPenRingu.exe.");

                if (!HasValidPeHeader(stagedExe))
                {
                    SafeDeleteDirectory(runDir);
                    return new UpdateApplyResult(false, "Downloaded binary failed PE header validation; aborted safely.", false);
                }

                progress?.Report("Running pre-swap healthcheck...");
                if (!await RunHealthcheckAsync(stagedExe, ct).ConfigureAwait(false))
                {
                    SafeDeleteDirectory(runDir);
                    return new UpdateApplyResult(false, "Staged update failed healthcheck; current installation was not modified.", false);
                }

                string installDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppPaths.InstallDir;
                string backupDir = Path.Combine(AppPaths.UpdateDir, "backup", $"{AppPaths.CurrentVersion}-{DateTime.Now:yyyyMMdd-HHmmss}");
                string scriptPath = Path.Combine(runDir, "apply_update.ps1");

                WriteAtomicSwapWithRollbackScript(
                    scriptPath,
                    currentPid: Environment.ProcessId,
                    stagedDir: Path.GetDirectoryName(stagedExe)!,
                    installDir: installDir,
                    backupDir: backupDir,
                    targetVersion: check.LatestVersion);

                progress?.Report("Applying update with automatic rollback protection...");
                Process.Start(new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                });

                AppLogger.Info($"Launched verified update helper script for v{check.LatestVersion}");
                return new UpdateApplyResult(true, $"Updating to v{check.LatestVersion}. {AppPaths.AppDisplayName} will restart momentarily...", true);
            }

            // Fallback: verified HTTPS Inno Setup installer + mandatory SHA-256
            if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(check.InstallerUrl, out var setupUri))
            {
                SafeDeleteDirectory(runDir);
                return new UpdateApplyResult(false, "Installer URL failed trusted GitHub HTTPS validation.", false);
            }

            string rawInstallerName = !string.IsNullOrWhiteSpace(check.InstallerFileName)
                ? check.InstallerFileName
                : Path.GetFileName(setupUri!.LocalPath);
            string installerName = InputSanitizer.SanitizeFileName(rawInstallerName, "TatchiPenRingu-Setup.exe");
            string installerPath = Path.Combine(runDir, installerName);
            progress?.Report($"Downloading installer {installerName} over HTTPS...");
            using (var resp = await SendVerifiedHttpsGetAsync(check.InstallerUrl!, HttpCompletionOption.ResponseHeadersRead, isBinaryAsset: true, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var dst = File.Create(installerPath);
                await src.CopyToAsync(dst, ct).ConfigureAwait(false);
            }

            progress?.Report("Verifying mandatory installer SHA-256 checksum...");
            if (!VerifyChecksumManifest(manifestContent, installerName, ComputeSha256Hex(installerPath)) || !HasValidPeHeader(installerPath))
            {
                SafeDeleteDirectory(runDir);
                return new UpdateApplyResult(false, "Installer SHA-256 verification failed! Aborted safely.", false);
            }

            Process.Start(new ProcessStartInfo(installerPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
            {
                UseShellExecute = true
            });
            return new UpdateApplyResult(true, $"Running verified silent installer for v{check.LatestVersion}...", true);
        }
        catch (Exception ex)
        {
            SafeDeleteDirectory(runDir);
            AppLogger.Error("Update staging failed", ex);
            return new UpdateApplyResult(false, $"Update failed safely (no changes applied): {ex.Message}", false);
        }
    }

    private static async Task<HttpResponseMessage> SendVerifiedHttpsGetAsync(string url, HttpCompletionOption completion, bool isBinaryAsset, CancellationToken ct)
    {
        string? token = ResolveOptionalGitHubToken();
        string currentUrl = url;
        for (int hop = 0; hop < 6; hop++)
        {
            if (!InputSanitizer.TryValidateTrustedGitHubHttpsUrl(currentUrl, out var validatedUri))
                throw new InvalidOperationException($"Blocked untrusted or non-HTTPS update URL: {currentUrl}");

            using var req = new HttpRequestMessage(HttpMethod.Get, validatedUri);
            bool isGitHubApi = validatedUri!.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(
                isGitHubApi && isBinaryAsset ? "application/octet-stream" : "application/vnd.github+json"));

            // Security: send optional Bearer token ONLY to api.github.com, NEVER to redirected S3/CDN download URLs
            if (isGitHubApi && !string.IsNullOrWhiteSpace(token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var resp = await Http.SendAsync(req, completion, ct).ConfigureAwait(false);
            if (resp.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var nextLoc = resp.Headers.Location;
                resp.Dispose();
                if (nextLoc is null)
                    throw new InvalidOperationException("Redirect response missing Location header.");
                var resolved = nextLoc.IsAbsoluteUri ? nextLoc : new Uri(validatedUri, nextLoc);
                currentUrl = resolved.AbsoluteUri;
                continue;
            }

            return resp;
        }

        throw new InvalidOperationException("Too many HTTP redirects while fetching update.");
    }

    /// <summary>
    /// Zip-Slip protected extraction: ensures every entry resolves strictly inside stagingDir and uses an allowed file extension.
    /// </summary>
    public static void ExtractZipSafely(string zipPath, string stagingDir)
    {
        string fullRoot = Path.GetFullPath(stagingDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar)) fullRoot += Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // directory entry

            string destPath = Path.GetFullPath(Path.Combine(stagingDir, entry.FullName));
            if (!destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Blocked unsafe ZIP path traversal entry: {entry.FullName}");

            string ext = Path.GetExtension(destPath);
            if (!AllowedZipExtensions.Contains(ext))
                throw new InvalidDataException($"Blocked unexpected file type in update ZIP: {entry.Name}");

            var parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            entry.ExtractToFile(destPath, overwrite: true);
        }
    }

    public static bool HasValidPeHeader(string exePath)
    {
        try
        {
            using var fs = File.OpenRead(exePath);
            if (fs.Length < 64) return false;
            return fs.ReadByte() == 'M' && fs.ReadByte() == 'Z';
        }
        catch
        {
            return false;
        }
    }

    public static string ComputeSha256Hex(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        var hash = SHA256.HashData(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifyChecksumManifest(string manifestText, string fileName, string actualHexLower)
    {
        if (string.IsNullOrWhiteSpace(manifestText) || actualHexLower.Length != 64) return false;
        var lines = manifestText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var parts = rawLine.Trim().Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                var hash = parts[0].Trim().ToLowerInvariant();
                var name = parts[^1].Trim().TrimStart('*');
                if (hash.Length == 64 && (name.Equals(fileName, StringComparison.OrdinalIgnoreCase) || lines.Length == 1))
                {
                    return string.Equals(hash, actualHexLower, StringComparison.OrdinalIgnoreCase);
                }
            }
            else if (parts.Length == 1 && parts[0].Length == 64 && lines.Length == 1)
            {
                return string.Equals(parts[0], actualHexLower, StringComparison.OrdinalIgnoreCase);
            }
        }
        return false;
    }

    public static async Task<bool> RunHealthcheckAsync(string exePath, CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo(exePath, "--healthcheck")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            return proc.ExitCode == 0;
        }
        catch { return false; }
    }

    public static void WriteAtomicSwapWithRollbackScript(
        string scriptPath,
        int currentPid,
        string stagedDir,
        string installDir,
        string backupDir,
        bool relaunchAfterSwap = true,
        string? targetVersion = null)
    {
        ValidateSafeScriptPath(stagedDir);
        ValidateSafeScriptPath(installDir);
        ValidateSafeScriptPath(backupDir);

        string safeVersion = string.IsNullOrWhiteSpace(targetVersion)
            ? ""
            : new string(targetVersion.Where(c => char.IsDigit(c) || c == '.').ToArray());

        string relaunchFlag = relaunchAfterSwap ? "$true" : "$false";
        string ps = $$"""
            $ErrorActionPreference = 'Stop'
            $targetPid = {{currentPid}}
            $stagedDir = '{{stagedDir.Replace("'", "''")}}'
            $installDir = '{{installDir.Replace("'", "''")}}'
            $backupDir = '{{backupDir.Replace("'", "''")}}'
            $targetVer = '{{safeVersion}}'
            $relaunch = {{relaunchFlag}}
            $logDir = Join-Path $env:LOCALAPPDATA 'TatchiPenRingu\logs'
            New-Item -ItemType Directory -Path $logDir -Force | Out-Null
            $logPath = Join-Path $logDir 'updater.log'

            function Log($msg) {
                Add-Content -Path $logPath -Value "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $msg"
            }

            function Copy-WithRetry($srcPattern, $dstDir) {
                for ($attempt = 1; $attempt -le 6; $attempt++) {
                    try {
                        Copy-Item -Path $srcPattern -Destination $dstDir -Recurse -Force
                        return
                    } catch {
                        if ($attempt -eq 6) { throw }
                        Start-Sleep -Milliseconds (300 * $attempt)
                    }
                }
            }

            try {
                if ($targetPid -gt 0) {
                    Log "Waiting for PID $targetPid to exit..."
                    $deadline = (Get-Date).AddSeconds(12)
                    while ((Get-Process -Id $targetPid -ErrorAction SilentlyContinue) -and ((Get-Date) -lt $deadline)) {
                        Start-Sleep -Milliseconds 200
                    }
                    if (Get-Process -Id $targetPid -ErrorAction SilentlyContinue) {
                        Stop-Process -Id $targetPid -Force -ErrorAction SilentlyContinue
                        Start-Sleep -Milliseconds 350
                    }
                }

                New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
                New-Item -ItemType Directory -Path $installDir -Force | Out-Null

                Log "Backing up current installation to $backupDir..."
                Copy-Item -Path (Join-Path $installDir '*') -Destination $backupDir -Recurse -Force -ErrorAction SilentlyContinue

                Log "Applying staged files to $installDir..."
                Copy-WithRetry (Join-Path $stagedDir '*') $installDir

                $exe = Join-Path $installDir 'TatchiPenRingu.exe'
                Log "Running post-swap healthcheck..."
                $hc = Start-Process -FilePath $exe -ArgumentList '--healthcheck' -Wait -PassThru -WindowStyle Hidden
                if ($hc.ExitCode -ne 0) {
                    throw "Post-swap healthcheck failed with exit code $($hc.ExitCode)"
                }

                # Keep Windows Apps & Features DisplayVersion synced cleanly after atomic in-app update
                if (-not [string]::IsNullOrWhiteSpace($targetVer)) {
                    $uninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D6B4A2E-5F1A-4D78-9C30-1E9A4B2F7D10}_is1'
                    if (Test-Path $uninstKey) {
                        Set-ItemProperty -Path $uninstKey -Name 'DisplayVersion' -Value $targetVer -ErrorAction SilentlyContinue
                    }
                }

                Log "Healthcheck passed!"
                if ($relaunch) {
                    Start-Process -FilePath $exe -ArgumentList '--minimized'
                }
            }
            catch {
                Log "ERROR during update: $($_.Exception.Message). Rolling back from $backupDir..."
                try {
                    Copy-WithRetry (Join-Path $backupDir '*') $installDir
                    $exe = Join-Path $installDir 'TatchiPenRingu.exe'
                    if ($relaunch -and (Test-Path $exe)) {
                        Start-Process -FilePath $exe -ArgumentList '--minimized'
                    }
                    Log "Rollback succeeded."
                } catch {
                    Log "CRITICAL rollback error: $($_.Exception.Message)"
                }
            }
            """;

        File.WriteAllText(scriptPath, ps);
    }

    private static void ValidateSafeScriptPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(['\r', '\n', '\0', '`', '$', ';', '|']) >= 0)
            throw new InvalidOperationException($"Rejected unsafe path for updater script: {path}");
    }

    private static void CleanupOldStagingRuns()
    {
        try
        {
            if (!Directory.Exists(AppPaths.UpdateDir)) return;
            foreach (var dir in Directory.GetDirectories(AppPaths.UpdateDir, "run-*"))
            {
                if ((DateTime.UtcNow - Directory.GetCreationTimeUtc(dir)).TotalHours > 6)
                {
                    SafeDeleteDirectory(dir);
                }
            }
        }
        catch { }
    }

    private static void SafeDeleteDirectory(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch { }
    }

    private static string? FindStagedExecutable(string stagingDir)
    {
        var direct = Path.Combine(stagingDir, "TatchiPenRingu.exe");
        if (File.Exists(direct)) return direct;
        return Directory.GetFiles(stagingDir, "TatchiPenRingu.exe", SearchOption.AllDirectories).FirstOrDefault();
    }
}
