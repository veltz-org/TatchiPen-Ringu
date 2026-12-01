using System.Collections.Specialized;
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
///   1. Optionally saves the active Xournal++ notebook (Ctrl+S) and waits safely for disk/Google Drive sync.
///   2. Triggers the configured Gemini shortcut (default Alt+G) and waits for Gemini's input box to focus.
///   3. Safely backs up the user's previous clipboard, pastes the configured helper prompt (Ctrl+V),
///      optionally submits with Enter (Auto-send toggle), and restores the user's previous clipboard.
/// </summary>
public sealed class GeminiHelperService
{
    public const string DefaultPrompt =
        "Sync my latest Xournal++ files from Google Drive to the right place, look at what I wrote, tell me if I did it right or wrong, and explain step-by-step how to solve or finish it.";

    public const string DefaultShortcut = "Alt+G";

    private readonly SemaphoreSlim _runLock = new(1, 1);

    public async Task<bool> RunHomeworkHelperAsync(
        IntPtr xournalHwnd,
        RingAction action,
        XournalBridgeService? bridge = null,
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
            // Step 1: Save Xournal++ (.xopp) cleanly first so Google Drive starts syncing latest notes
            if (action.SaveBeforeGemini)
            {
                bool focusedXournal = FocusIfValid(xournalHwnd);
                if (focusedXournal || Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                {
                    await Task.Delay(40, ct).ConfigureAwait(false);
                    bool savedViaBridge = false;
                    if (bridge is not null && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                    {
                        savedViaBridge = await bridge.ExecuteCommandAsync(xournalHwnd, "save").ConfigureAwait(false);
                    }
                    if (!savedViaBridge)
                    {
                        KeyboardSender.SendKeyChord((ushort)'S', ctrl: true);
                    }

                    int saveDelay = Math.Clamp(action.GeminiSaveDelayMs > 0 ? action.GeminiSaveDelayMs : 480, 180, 2500);
                    AppLogger.Info($"GeminiHelper: saved Xournal++ (bridge={savedViaBridge}), waiting {saveDelay}ms...");
                    await Task.Delay(saveDelay, ct).ConfigureAwait(false);
                }
            }

            // Step 2: Backup previous user clipboard safely on STA before touching it
            savedClipboard = CaptureClipboardOnSta();

            // Step 3: Trigger configured Gemini shortcut (default Alt+G) to summon/focus Gemini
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
                    BitmapSource? img = null;
                    if (text is null && files is null && Clipboard.ContainsImage())
                    {
                        var src = Clipboard.GetImage();
                        if (src is not null)
                        {
                            if (src.CanFreeze) src.Freeze();
                            img = src;
                        }
                    }

                    backup = new ClipboardBackup { Text = text, FileDropList = files, Image = img };
                    return;
                }
                catch
                {
                    Thread.Sleep(30);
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
                    Thread.Sleep(35);
                }
            }
        });
        return ok;
    }

    public static void RestoreClipboardOnSta(ClipboardBackup backup)
    {
        RunOnSta(() =>
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (backup.Text is not null)
                    {
                        Clipboard.SetText(backup.Text);
                    }
                    else if (backup.FileDropList is not null && backup.FileDropList.Count > 0)
                    {
                        Clipboard.SetFileDropList(backup.FileDropList);
                    }
                    else if (backup.Image is not null)
                    {
                        Clipboard.SetImage(backup.Image);
                    }
                    else
                    {
                        Clipboard.Clear();
                    }
                    return;
                }
                catch
                {
                    Thread.Sleep(35);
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

        var thread = new Thread(() =>
        {
            try { action(); } catch { }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join(2000);
    }
}
