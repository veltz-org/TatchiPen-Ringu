using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using TatchiPenRingu.Core;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

public sealed class ClipboardBackup
{
    public string? Text { get; init; }
    public StringCollection? FileDropList { get; init; }
    public BitmapSource? Image { get; init; }
    public bool HasAnyData => Text is not null || FileDropList is not null || Image is not null;
}

public sealed record DriveSyncVerificationResult(
    bool Verified,
    string? PdfPath,
    string? XoppPath,
    long PdfBytes,
    bool HasActiveDriveTempFiles,
    string Summary);

/// <summary>
/// Upgraded 6-step Gemini AI Helper Pipeline (strict execution order):
///   1. Silently saves the open Xournal++ .xopp directly into the Google Drive-synced Xournal folder
///      (default Documents\Xournal) with ZERO Save-As dialogs.
///   2. Automatically exports/converts that .xopp to PDF via Xournal++ CLI (--create-pdf) into the
///      configured PDF folder (with silent Lua app.export fallback for untitled documents).
///   3. Verifies Google Drive backup completion BEFORE opening Gemini: confirms PDF (and .xopp) exist,
///      have non-zero size, fresh mtime, and NO Google Drive temporary sync lock files
///      (.tmp.drivedownload, .tmp.driveupload, *.tmp.drive*) remain (safe timeout/fallback).
///   4. Sends Alt+G (configurable) to open Gemini side menu, then explicitly triggers New Chat
///      (Ctrl+Shift+O, configurable) so every session starts in a clean fresh conversation.
///   5. Selects all &amp; replaces the input box (Ctrl+A -> BackSpace -> Ctrl+V) so text NEVER stacks.
///   6. Pastes the guide-only helper prompt (optionally submits with Enter) and safely restores clipboard.
/// </summary>
public sealed class GeminiHelperService
{
    public const string DefaultPrompt = RingAction.DefaultGeminiHomeworkPrompt;
    public const string DefaultShortcut = "Alt+G";
    public const string DefaultNewChatShortcut = "Ctrl+Shift+O";

    private readonly SemaphoreSlim _runLock = new(1, 1);

    public static string BuildAutoSaveStem(DateTime? now = null)
        => $"Note_{(now ?? DateTime.Now):yyyy-MM-dd_HH-mm-ss}";

    public async Task<bool> RunHomeworkHelperAsync(
        IntPtr xournalHwnd,
        RingAction action,
        XournalBridgeService? bridge = null,
        string? configuredAutoSaveFolder = null,
        string? configuredPdfExportFolder = null,
        bool? overrideStartNewChat = null,
        string? overrideNewChatShortcut = null,
        CancellationToken ct = default)
    {
        string shortcut = string.IsNullOrWhiteSpace(action.GeminiShortcut) ? DefaultShortcut : action.GeminiShortcut.Trim();
        string prompt = string.IsNullOrWhiteSpace(action.GeminiPrompt) ? DefaultPrompt : action.GeminiPrompt.Trim();
        bool startNewChat = overrideStartNewChat ?? action.GeminiStartNewChat;
        string newChatShortcut = !string.IsNullOrWhiteSpace(overrideNewChatShortcut)
            ? overrideNewChatShortcut.Trim()
            : (string.IsNullOrWhiteSpace(action.GeminiNewChatShortcut) ? DefaultNewChatShortcut : action.GeminiNewChatShortcut.Trim());

        if (!KeyboardSender.TryParseShortcut(shortcut, out var parsed) || (parsed.Win && parsed.Key == 'R'))
        {
            AppLogger.Warn($"GeminiHelperService blocked invalid shortcut '{shortcut}'.");
            return false;
        }

        if (!await _runLock.WaitAsync(0, ct).ConfigureAwait(false))
        {
            AppLogger.Warn("GeminiHelperService skipped overlapping invocation.");
            return false;
        }

        ClipboardBackup? savedClipboard = null;
        bool clipboardModified = false;
        try
        {
            DateTime pipelineStartUtc = DateTime.UtcNow;
            string saveDir = ResolveAndEnsureAutoSaveFolder(configuredAutoSaveFolder);
            string pdfDir = string.IsNullOrWhiteSpace(configuredPdfExportFolder)
                ? saveDir
                : ResolveAndEnsureAutoSaveFolder(configuredPdfExportFolder);

            string? expectedXoppPath = null;
            string? expectedPdfPath = null;

            // ── STEP 1: Silent Zero-Dialog .xopp Save (and untitled fallback export) ──
            if (action.SaveBeforeGemini)
            {
                bool focusedXournal = FocusIfValid(xournalHwnd);
                if (focusedXournal || Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                {
                    await Task.Delay(40, ct).ConfigureAwait(false);
                    string autoStem = BuildAutoSaveStem();
                    bool silentSaved = false;

                    if (bridge is not null && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                    {
                        silentSaved = await bridge.ExecuteCommandAsync(xournalHwnd, "silent_save", pdfDir, autoStem)
                            .ConfigureAwait(false);

                        if (silentSaved)
                        {
                            string xoppSrc = bridge.LastState.XoppFilename;
                            if (!string.IsNullOrWhiteSpace(xoppSrc))
                            {
                                // Wait cleanly for Xournal++'s async GTK save to flush & stabilize the .xopp file on disk
                                await WaitForFileFlushAsync(xoppSrc, pipelineStartUtc, maxWaitMs: 1600, ct: ct).ConfigureAwait(false);
                                if (File.Exists(xoppSrc))
                                    expectedXoppPath = MirrorSavedXoppIfExternal(xoppSrc, saveDir) ?? xoppSrc;
                            }

                            if (!string.IsNullOrWhiteSpace(bridge.LastState.SavedPath) &&
                                bridge.LastState.SavedPath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
                                File.Exists(bridge.LastState.SavedPath))
                            {
                                expectedPdfPath = bridge.LastState.SavedPath;
                            }
                        }
                    }

                    // ── STEP 2: Official CLI PDF Export via xournalpp --create-pdf="<out>.pdf" "<in>.xopp" ──
                    if (!string.IsNullOrWhiteSpace(expectedXoppPath) && File.Exists(expectedXoppPath))
                    {
                        string stem = Path.GetFileNameWithoutExtension(expectedXoppPath);
                        if (string.IsNullOrWhiteSpace(stem)) stem = autoStem;
                        string cliOutPdf = Path.Combine(pdfDir, stem + ".pdf");

                        bool cliOk = await ExportPdfWithXournalCliAsync(expectedXoppPath, cliOutPdf, ct).ConfigureAwait(false);
                        if (cliOk && File.Exists(cliOutPdf) && new FileInfo(cliOutPdf).Length > 0)
                        {
                            expectedPdfPath = cliOutPdf;
                        }
                        else if (bridge is not null && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                        {
                            // Clean fallback via Lua app.export only if CLI was unavailable
                            bool expOk = await bridge.ExecuteCommandAsync(xournalHwnd, "export_pdf_silent", pdfDir, stem)
                                .ConfigureAwait(false);
                            if (expOk && File.Exists(cliOutPdf))
                                expectedPdfPath = cliOutPdf;
                        }
                    }

                    // ── STEP 3: Verify Google Drive backup completion BEFORE opening Gemini ──
                    int minWaitMs = Math.Clamp(action.GeminiSaveDelayMs > 0 ? action.GeminiSaveDelayMs : 520, 250, 3000);
                    var verify = await VerifyGoogleDriveBackupAsync(
                        saveDir, pdfDir, expectedPdfPath, expectedXoppPath, pipelineStartUtc,
                        minSettleMs: minWaitMs, maxWaitMs: 7000, ct: ct).ConfigureAwait(false);

                    AppLogger.Info($"GeminiHelper Drive check: {verify.Summary}");
                }
            }

            // ── STEP 4: Backup Clipboard + Trigger Alt+G + Explicitly Start New Chat ──
            savedClipboard = CaptureClipboardOnSta();

            IntPtr fgBeforeGemini = Win32.GetForegroundWindow();
            KeyboardSender.ReleaseAllHeldModifiers();
            bool triggered = KeyboardSender.SendShortcutString(shortcut);
            if (!triggered)
            {
                AppLogger.Warn($"GeminiHelper: failed to send shortcut '{shortcut}'.");
                return false;
            }

            // Wait cleanly until Gemini side panel/window takes focus (min focusDelay, up to +900ms if still transitioning)
            int focusDelay = Math.Clamp(action.GeminiFocusDelayMs > 0 ? action.GeminiFocusDelayMs : 680, 300, 3000);
            await WaitForGeminiFocusAsync(fgBeforeGemini, minWaitMs: focusDelay, maxWaitMs: Math.Max(focusDelay + 800, 1500), ct: ct)
                .ConfigureAwait(false);

            if (startNewChat &&
                KeyboardSender.TryParseShortcut(newChatShortcut, out var ncParsed) &&
                !(ncParsed.Win && ncParsed.Key == 'R'))
            {
                KeyboardSender.ReleaseAllHeldModifiers();
                KeyboardSender.SendShortcutString(newChatShortcut);
                await Task.Delay(420, ct).ConfigureAwait(false);
            }

            // ── STEP 5: Select All & Replace Input Box (Ctrl+A -> BackSpace -> Ctrl+V) ──
            if (!SetClipboardTextOnSta(prompt))
            {
                AppLogger.Warn("GeminiHelper: failed to write prompt to clipboard.");
                return false;
            }
            clipboardModified = true;

            await Task.Delay(50, ct).ConfigureAwait(false);
            KeyboardSender.SendKeyChord((ushort)'A', ctrl: true);
            await Task.Delay(45, ct).ConfigureAwait(false);
            KeyboardSender.SendKeyChord(Win32.VK_BACK);
            await Task.Delay(45, ct).ConfigureAwait(false);
            KeyboardSender.SendKeyChord((ushort)'V', ctrl: true);

            // ── STEP 6: Optional Auto-Send (Enter) + Restore Clipboard ──
            if (action.GeminiAutoSend)
            {
                await Task.Delay(170, ct).ConfigureAwait(false);
                KeyboardSender.SendKeyChord(Win32.VK_RETURN);
            }

            await Task.Delay(420, ct).ConfigureAwait(false);
            AppLogger.Info($"GeminiHelper completed (saveFirst={action.SaveBeforeGemini}, shortcut={shortcut}, newChat={startNewChat}, autoSend={action.GeminiAutoSend}).");
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            AppLogger.Error("GeminiHelperService failed", ex);
            return false;
        }
        finally
        {
            KeyboardSender.ReleaseAllHeldModifiers();
            if (clipboardModified && savedClipboard is not null)
            {
                RestoreClipboardOnSta(savedClipboard);
            }
            _runLock.Release();
        }
    }

    /// <summary>
    /// Locates the installed xournalpp.exe CLI binary cleanly without requiring hardcoded user paths.
    /// </summary>
    public static string? FindXournalExePath()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("xournalpp"))
            {
                try
                {
                    string? exe = p.MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(exe) && File.Exists(exe))
                        return exe;
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Xournal++", "bin", "xournalpp.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Xournal++", "bin", "xournalpp.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Xournal++", "bin", "xournalpp.exe")
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path)) return path;
        }

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir, "xournalpp.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
        }

        return null;
    }

    /// <summary>
    /// Exports a .xopp note directly to PDF via Xournal++'s official CLI:
    ///   xournalpp.exe --create-pdf="&lt;out&gt;.pdf" "&lt;in&gt;.xopp"
    /// Uses ProcessStartInfo.ArgumentList (immune to shell metacharacter injection!).
    /// </summary>
    public static async Task<bool> ExportPdfWithXournalCliAsync(string xoppPath, string outPdfPath, CancellationToken ct = default)
    {
        string? exe = FindXournalExePath();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(xoppPath))
            return false;

        try
        {
            string? outDir = Path.GetDirectoryName(outPdfPath);
            if (!string.IsNullOrWhiteSpace(outDir))
                Directory.CreateDirectory(outDir);

            var psi = new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add($"--create-pdf={outPdfPath}");
            psi.ArgumentList.Add(xoppPath);

            using var proc = Process.Start(psi);
            if (proc is null) return false;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(12));
            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

            bool ok = proc.ExitCode == 0 && File.Exists(outPdfPath) && new FileInfo(outPdfPath).Length > 0;
            AppLogger.Info($"GeminiHelper CLI PDF export: exit={proc.ExitCode}, ok={ok}, out='{Path.GetFileName(outPdfPath)}'");
            return ok;
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"GeminiHelper CLI PDF export skipped/failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Verifies that the exported PDF (and .xopp) in the Google Drive-synced folder exist, have non-zero size,
    /// fresh modification timestamps, and that NO temporary Google Drive sync lock files
    /// (.tmp.drivedownload, .tmp.driveupload, *.tmp.drive*) remain before opening Gemini.
    /// </summary>
    public static async Task<DriveSyncVerificationResult> VerifyGoogleDriveBackupAsync(
        string saveDir,
        string pdfDir,
        string? expectedPdfPath,
        string? expectedXoppPath,
        DateTime minFreshUtc,
        int minSettleMs = 450,
        int maxWaitMs = 6000,
        CancellationToken ct = default)
    {
        long startTick = Environment.TickCount64;
        long deadline = startTick + Math.Clamp(maxWaitMs, 500, 15000);
        DateTime freshThreshold = minFreshUtc.AddSeconds(-4);
        long lastStablePdfBytes = -1;
        int stablePolls = 0;

        while (true)
        {
            bool hasTemp = DirectoryHasDriveTempLockFiles(saveDir) ||
                           (!string.Equals(saveDir, pdfDir, StringComparison.OrdinalIgnoreCase) && DirectoryHasDriveTempLockFiles(pdfDir));

            string? pdf = expectedPdfPath;
            if (string.IsNullOrWhiteSpace(pdf) || !File.Exists(pdf))
                pdf = FindNewestFreshFile(pdfDir, "*.pdf", freshThreshold);

            long pdfBytes = 0;
            bool pdfReady = false;
            if (!string.IsNullOrWhiteSpace(pdf) && File.Exists(pdf))
            {
                try
                {
                    var fi = new FileInfo(pdf);
                    pdfBytes = fi.Length;
                    if (pdfBytes > 0 && fi.LastWriteTimeUtc >= freshThreshold && CanOpenForRead(pdf))
                    {
                        if (pdfBytes == lastStablePdfBytes)
                            stablePolls++;
                        else
                        {
                            lastStablePdfBytes = pdfBytes;
                            stablePolls = 1;
                        }
                        pdfReady = stablePolls >= 2;
                    }
                    else
                    {
                        lastStablePdfBytes = -1;
                        stablePolls = 0;
                    }
                }
                catch
                {
                    lastStablePdfBytes = -1;
                    stablePolls = 0;
                }
            }

            bool xoppReady = true;
            if (!string.IsNullOrWhiteSpace(expectedXoppPath) && File.Exists(expectedXoppPath))
            {
                try
                {
                    var xf = new FileInfo(expectedXoppPath);
                    xoppReady = xf.Length > 0 && xf.LastWriteTimeUtc >= freshThreshold && CanOpenForRead(expectedXoppPath);
                }
                catch { xoppReady = false; }
            }

            long elapsed = Environment.TickCount64 - startTick;
            if (pdfReady && xoppReady && !hasTemp && elapsed >= minSettleMs)
            {
                return new DriveSyncVerificationResult(
                    Verified: true,
                    PdfPath: pdf,
                    XoppPath: expectedXoppPath,
                    PdfBytes: pdfBytes,
                    HasActiveDriveTempFiles: false,
                    Summary: $"Verified stable PDF '{Path.GetFileName(pdf)}' ({pdfBytes} bytes) synced cleanly with 0 Drive temp locks in {elapsed}ms.");
            }

            if (Environment.TickCount64 >= deadline)
            {
                return new DriveSyncVerificationResult(
                    Verified: pdfBytes > 0 && !hasTemp,
                    PdfPath: pdf,
                    XoppPath: expectedXoppPath,
                    PdfBytes: pdfBytes,
                    HasActiveDriveTempFiles: hasTemp,
                    Summary: $"Drive verification timeout ({elapsed}ms): pdfReady={pdfReady}, pdfBytes={pdfBytes}, driveTempLocks={hasTemp}. Proceeding safely.");
            }

            await Task.Delay(160, ct).ConfigureAwait(false);
        }
    }

    private static async Task WaitForFileFlushAsync(string path, DateTime minUtc, int maxWaitMs, CancellationToken ct)
    {
        long deadline = Environment.TickCount64 + Math.Clamp(maxWaitMs, 200, 5000);
        DateTime threshold = minUtc.AddSeconds(-3);
        long prevLen = -1;
        while (Environment.TickCount64 < deadline)
        {
            try
            {
                if (File.Exists(path))
                {
                    var fi = new FileInfo(path);
                    if (fi.Length > 0 && fi.LastWriteTimeUtc >= threshold && CanOpenForRead(path))
                    {
                        if (fi.Length == prevLen) return;
                        prevLen = fi.Length;
                    }
                }
            }
            catch { }
            await Task.Delay(80, ct).ConfigureAwait(false);
        }
    }

    private static async Task WaitForGeminiFocusAsync(IntPtr prevFgHwnd, int minWaitMs, int maxWaitMs, CancellationToken ct)
    {
        long start = Environment.TickCount64;
        long deadline = start + maxWaitMs;
        while (Environment.TickCount64 < deadline)
        {
            long elapsed = Environment.TickCount64 - start;
            IntPtr curFg = Win32.GetForegroundWindow();
            if (elapsed >= minWaitMs && (curFg != prevFgHwnd || curFg == IntPtr.Zero))
                return;
            await Task.Delay(50, ct).ConfigureAwait(false);
        }
    }

    public static bool DirectoryHasDriveTempLockFiles(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (IsDriveSyncTempFileName(Path.GetFileName(file)))
                    return true;
            }

            // Google Drive for Desktop also stages active uploads/downloads inside hidden .tmp.driveupload / .tmp.drivedownload dirs!
            foreach (var subDir in Directory.EnumerateDirectories(dir))
            {
                string name = Path.GetFileName(subDir);
                if (IsDriveSyncTempFileName(name))
                {
                    try
                    {
                        if (Directory.EnumerateFileSystemEntries(subDir).Any())
                            return true;
                    }
                    catch { return true; }
                }
            }
        }
        catch { }
        return false;
    }

    public static bool IsDriveSyncTempFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        string lower = fileName.Trim().ToLowerInvariant();
        return lower == ".tmp.drivedownload"
               || lower == ".tmp.driveupload"
               || lower.Contains(".tmp.drive", StringComparison.Ordinal)
               || lower.EndsWith(".tmp", StringComparison.Ordinal)
               || lower.EndsWith(".crdownload", StringComparison.Ordinal)
               || lower.EndsWith(".gdoc.tmp", StringComparison.Ordinal)
               || lower.StartsWith("~$", StringComparison.Ordinal);
    }

    private static string? FindNewestFreshFile(string dir, string pattern, DateTime minUtc)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
        try
        {
            return Directory.EnumerateFiles(dir, pattern)
                .Select(p => new FileInfo(p))
                .Where(fi => fi.Length > 0 && fi.LastWriteTimeUtc >= minUtc)
                .OrderByDescending(fi => fi.LastWriteTimeUtc)
                .FirstOrDefault()?.FullName;
        }
        catch { return null; }
    }

    private static bool CanOpenForRead(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return fs.Length > 0;
        }
        catch { return false; }
    }

    public static string ResolveAndEnsureAutoSaveFolder(string? configuredFolder)
    {
        string folder = InputSanitizer.TryValidateAutoSaveFolder(configuredFolder, out var normalized, out _)
            ? normalized
            : AppPaths.DefaultXournalAutoSaveDir;

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Could not create auto-save folder '{folder}': {ex.Message}; falling back to default.");
            folder = AppPaths.DefaultXournalAutoSaveDir;
            try { Directory.CreateDirectory(folder); } catch { }
        }
        return folder;
    }

    private static string? MirrorSavedXoppIfExternal(string? xoppPath, string saveDir)
    {
        if (string.IsNullOrWhiteSpace(xoppPath) || !File.Exists(xoppPath)) return null;
        try
        {
            string fullSrc = Path.GetFullPath(xoppPath);
            string fullDir = Path.GetFullPath(saveDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (fullSrc.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                return fullSrc;

            string dest = Path.Combine(saveDir, Path.GetFileName(fullSrc));
            File.Copy(fullSrc, dest, overwrite: true);
            return dest;
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"MirrorSavedXoppIfExternal skipped: {ex.Message}");
            return xoppPath;
        }
    }

    private static bool FocusIfValid(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd) || !Win32.IsWindowVisible(hwnd))
            return false;
        if (Win32.GetForegroundWindow() == hwnd) return true;
        if (Win32.IsIconic(hwnd)) Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        Win32.SetForegroundWindow(hwnd);
        return true;
    }

    public static ClipboardBackup CaptureClipboardOnSta()
    {
        ClipboardBackup backup = new();
        RunOnSta(() =>
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    string? text = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                    StringCollection? files = Clipboard.ContainsFileDropList() ? Clipboard.GetFileDropList() : null;
                    BitmapSource? img = Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
                    backup = new ClipboardBackup { Text = text, FileDropList = files, Image = img };
                    return;
                }
                catch
                {
                    Thread.Sleep(25);
                }
            }
        });
        return backup;
    }

    public static bool SetClipboardTextOnSta(string text)
    {
        bool ok = false;
        RunOnSta(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    ok = true;
                    return;
                }
                catch
                {
                    Thread.Sleep(30);
                }
            }
        });
        return ok;
    }

    public static void RestoreClipboardOnSta(ClipboardBackup backup)
    {
        if (!backup.HasAnyData) return;
        RunOnSta(() =>
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    if (backup.Text is not null)
                        Clipboard.SetText(backup.Text);
                    else if (backup.FileDropList is not null)
                        Clipboard.SetFileDropList(backup.FileDropList);
                    else if (backup.Image is not null)
                        Clipboard.SetImage(backup.Image);
                    return;
                }
                catch
                {
                    Thread.Sleep(30);
                }
            }
        });
    }

    private static void RunOnSta(Action action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            action();
            return;
        }

        var t = new Thread(() =>
        {
            try { action(); } catch { }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(2000);
    }
}
