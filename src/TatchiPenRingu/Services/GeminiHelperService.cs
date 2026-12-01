using System.Collections.Specialized;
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

/// <summary>
/// One-tap Smart Gemini AI Homework Helper workflow:
///   1. Silently saves the open Xournal++ document into the configured folder (default Documents\Xournal)
///      with ZERO confirmation prompts and ZERO blocking Save-As dialogs (auto-naming untitled notes cleanly
///      via Xournal++'s silent Lua export API, and saving in place + mirroring when already named).
///   2. Sends Alt+G (or custom shortcut) to open the Gemini side menu and waits for input focus.
///   3. Safely backs up the user's previous clipboard on STA, pastes the editable homework helper prompt (Ctrl+V),
///      optionally submits with Enter (Auto-send toggle), and restores the user's previous clipboard.
/// </summary>
public sealed class GeminiHelperService
{
    public const string DefaultPrompt =
        "Sync my latest Xournal++ files from Google Drive to the right place, look at what I wrote, tell me if I did it right or wrong, and explain step-by-step how to solve or finish it.";

    public const string DefaultShortcut = "Alt+G";

    private readonly SemaphoreSlim _runLock = new(1, 1);

    public static string BuildAutoSaveStem(DateTime? now = null)
        => $"Note_{(now ?? DateTime.Now):yyyy-MM-dd_HH-mm-ss}";

    public async Task<bool> RunHomeworkHelperAsync(
        IntPtr xournalHwnd,
        RingAction action,
        XournalBridgeService? bridge = null,
        string? configuredAutoSaveFolder = null,
        CancellationToken ct = default)
    {
        string shortcut = string.IsNullOrWhiteSpace(action.GeminiShortcut) ? DefaultShortcut : action.GeminiShortcut.Trim();
        string prompt = string.IsNullOrWhiteSpace(action.GeminiPrompt) ? DefaultPrompt : action.GeminiPrompt.Trim();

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
            // Step 1: Silent Zero-Dialog Auto-Save into configured folder (default: Documents\Xournal)
            if (action.SaveBeforeGemini)
            {
                string saveDir = ResolveAndEnsureAutoSaveFolder(configuredAutoSaveFolder);
                bool focusedXournal = FocusIfValid(xournalHwnd);
                if (focusedXournal || Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                {
                    await Task.Delay(40, ct).ConfigureAwait(false);
                    bool silentSaved = false;
                    string? savedPath = null;

                    if (bridge is not null && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                    {
                        string autoStem = BuildAutoSaveStem();
                        silentSaved = await bridge.ExecuteCommandAsync(xournalHwnd, "silent_save", saveDir, autoStem)
                            .ConfigureAwait(false);

                        if (silentSaved)
                        {
                            savedPath = bridge.LastState.SavedPath;
                            MirrorSavedXoppIfExternal(bridge.LastState.XoppFilename, saveDir);
                        }
                    }

                    int saveDelay = Math.Clamp(action.GeminiSaveDelayMs > 0 ? action.GeminiSaveDelayMs : 450, 180, 2500);
                    AppLogger.Info($"GeminiHelper: silent auto-save (ok={silentSaved}, dir='{saveDir}', file='{savedPath ?? "none"}'), waiting {saveDelay}ms...");
                    await Task.Delay(saveDelay, ct).ConfigureAwait(false);
                }
            }

            // Step 2: Backup previous user clipboard safely on STA before touching it
            savedClipboard = CaptureClipboardOnSta();

            // Step 3: Trigger configured Gemini shortcut (default Alt+G) to open/focus the Gemini side menu
            KeyboardSender.ReleaseAllHeldModifiers();
            bool triggered = KeyboardSender.SendShortcutString(shortcut);
            if (!triggered)
            {
                AppLogger.Warn($"GeminiHelper: failed to send shortcut '{shortcut}'.");
                return false;
            }

            int focusDelay = Math.Clamp(action.GeminiFocusDelayMs > 0 ? action.GeminiFocusDelayMs : 680, 250, 3000);
            await Task.Delay(focusDelay, ct).ConfigureAwait(false);

            // Step 4: Copy prompt & paste (Ctrl+V) into Gemini's focused input box
            if (!SetClipboardTextOnSta(prompt))
            {
                AppLogger.Warn("GeminiHelper: failed to write prompt to clipboard.");
                return false;
            }
            clipboardModified = true;

            await Task.Delay(60, ct).ConfigureAwait(false);
            KeyboardSender.SendKeyChord((ushort)'V', ctrl: true);

            // Step 5: Optionally submit automatically (Auto-send vs. Paste-only)
            if (action.GeminiAutoSend)
            {
                await Task.Delay(170, ct).ConfigureAwait(false);
                KeyboardSender.SendKeyChord(Win32.VK_RETURN);
            }

            // Allow Gemini time to read the pasted clipboard data before restoring previous clipboard
            await Task.Delay(420, ct).ConfigureAwait(false);
            AppLogger.Info($"GeminiHelper completed (saveFirst={action.SaveBeforeGemini}, shortcut={shortcut}, autoSend={action.GeminiAutoSend}).");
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

    private static void MirrorSavedXoppIfExternal(string? xoppPath, string saveDir)
    {
        if (string.IsNullOrWhiteSpace(xoppPath) || !File.Exists(xoppPath)) return;
        try
        {
            string fullSrc = Path.GetFullPath(xoppPath);
            string fullDir = Path.GetFullPath(saveDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (fullSrc.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                return;

            string dest = Path.Combine(saveDir, Path.GetFileName(fullSrc));
            File.Copy(fullSrc, dest, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"MirrorSavedXoppIfExternal skipped: {ex.Message}");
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
