using System.Globalization;
using System.IO;
using System.Text.Json;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

public sealed class XournalState
{
    public string Nonce { get; set; } = "";
    public bool Ok { get; set; }
    public string Error { get; set; } = "";
    public string Tool { get; set; } = "unknown";
    public int Color { get; set; } = -1;
    public int PenColor { get; set; } = -1;
    public string PenSize { get; set; } = "";
    public string PenLineStyle { get; set; } = "plain";
    public bool PenFill { get; set; }
    public int HighlighterColor { get; set; } = -1;
    public string HighlighterSize { get; set; } = "";
    public bool HighlighterFill { get; set; }
    public bool FillActive { get; set; }
    public string EraserType { get; set; } = "";
    public string EraserSize { get; set; } = "";
    public string DrawingType { get; set; } = "";
    public bool Setsquare { get; set; }
    public bool Compass { get; set; }
    public bool GridSnap { get; set; }
    public bool RotSnap { get; set; }
    public bool Fullscreen { get; set; }
    public bool SidebarVisible { get; set; }
    public double Zoom { get; set; } = 1.0;
    public int Page { get; set; } = 1;
    public int PageCount { get; set; } = 1;
    public string PageBg { get; set; } = "";
    public string XoppFilename { get; set; } = "";
    public string SavedPath { get; set; } = "";
    public bool BridgeResponded { get; set; }

    public bool IsAnyRulerActive => Setsquare || Compass;
}

public sealed class XournalBridgeService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };
    private readonly SemaphoreSlim _dispatchLock = new(1, 1);

    public XournalState LastState { get; private set; } = new();
    public int TotalActionsExecuted { get; private set; }
    public event Action<XournalState>? StateUpdated;

    public bool IsTargetWindowValid(IntPtr targetHwnd)
    {
        return targetHwnd != IntPtr.Zero
               && Win32.IsWindow(targetHwnd)
               && Win32.IsWindowVisible(targetHwnd)
               && Win32.IsXournalWindow(targetHwnd);
    }

    public async Task<bool> ExecuteCommandAsync(IntPtr targetHwnd, string cmd, string arg1 = "", string arg2 = "")
    {
        if (!InputSanitizer.TryValidateXournalCommand(cmd, arg1, arg2, out var err))
        {
            AppLogger.Warn($"Blocked invalid Xournal++ command: {err}");
            return false;
        }

        await _dispatchLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!EnsureXournalForeground(targetHwnd))
            {
                AppLogger.Warn($"Blocked Xournal++ command '{cmd}' because Xournal++ is not the active/focused window.");
                return false;
            }

            var nonce = Guid.NewGuid().ToString("N")[..8];
            bool acked = await SendBridgeCommandCoreAsync(nonce, cmd, arg1, arg2).ConfigureAwait(false);
            if (acked)
            {
                if (cmd is not ("sync" or "restore_viewport"))
                    TotalActionsExecuted++;
                return true;
            }

            if (cmd is "sync" or "restore_viewport" or "silent_save" or "export_pdf_silent")
                return false;

            AppLogger.Warn($"TatchiPenRinguBridge did not ack '{cmd}' after retry; using built-in Xournal++ shortcut fallback.");
            bool fallbackOk = ExecuteShortcutFallback(cmd);
            if (fallbackOk) TotalActionsExecuted++;
            return fallbackOk;
        }
        finally
        {
            _dispatchLock.Release();
        }
    }

    public async Task<XournalState?> SyncStateAsync(IntPtr targetHwnd)
    {
        bool ok = await ExecuteCommandAsync(targetHwnd, "sync").ConfigureAwait(false);
        return ok ? LastState : null;
    }

    public Task<bool> RestoreLockedViewportAsync(IntPtr targetHwnd, double lockedZoom, int lockedPage)
    {
        string zStr = lockedZoom.ToString("0.####", CultureInfo.InvariantCulture);
        string pStr = lockedPage.ToString(CultureInfo.InvariantCulture);
        return ExecuteCommandAsync(targetHwnd, "restore_viewport", zStr, pStr);
    }

    public async Task<bool> ExecuteCustomShortcutAsync(IntPtr targetHwnd, string shortcutText)
    {
        if (!KeyboardSender.TryParseShortcut(shortcutText, out var parsed) || (parsed.Win && parsed.Key == 'R'))
        {
            AppLogger.Warn($"Blocked invalid or unsafe custom shortcut: '{shortcutText}'");
            return false;
        }

        await _dispatchLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (targetHwnd != IntPtr.Zero && Win32.IsWindow(targetHwnd) && Win32.IsWindowVisible(targetHwnd))
            {
                if (Win32.GetForegroundWindow() != targetHwnd)
                {
                    Win32.SetForegroundWindow(targetHwnd);
                    await Task.Delay(35).ConfigureAwait(false);
                }
            }

            bool ok = KeyboardSender.SendShortcutString(shortcutText);
            if (ok) TotalActionsExecuted++;
            return ok;
        }
        finally
        {
            _dispatchLock.Release();
        }
    }

    private bool EnsureXournalForeground(IntPtr targetHwnd)
    {
        var fg = Win32.GetForegroundWindow();
        if (Win32.IsXournalWindow(fg)) return true;

        if (IsTargetWindowValid(targetHwnd))
        {
            if (Win32.IsIconic(targetHwnd))
                Win32.ShowWindow(targetHwnd, Win32.SW_RESTORE);
            Win32.SetForegroundWindow(targetHwnd);
            for (int i = 0; i < 10; i++)
            {
                if (Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                    return true;
                Thread.Sleep(12);
            }
        }

        return Win32.IsXournalWindow(Win32.GetForegroundWindow());
    }

    private async Task<bool> SendBridgeCommandCoreAsync(string nonce, string cmd, string arg1, string arg2)
    {
        try
        {
            AppPaths.EnsureDirectories();
            var line = $"{nonce}|{cmd}|{arg1}|{arg2}\n";
            await File.WriteAllTextAsync(AppPaths.BridgeCmdTmpFile, line).ConfigureAwait(false);
            File.Move(AppPaths.BridgeCmdTmpFile, AppPaths.BridgeCmdFile, overwrite: true);

            // Attempt 1 + 1 clean retry if Xournal++ was busy painting or settling from pointer-up
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (!Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                    return false;

                KeyboardSender.SendKeyChord(Win32.VK_F9, ctrl: true, alt: true, shift: true);

                int waitMs = attempt == 0 ? 200 : 280;
                var deadline = Environment.TickCount64 + waitMs;
                while (Environment.TickCount64 < deadline)
                {
                    await Task.Delay(12).ConfigureAwait(false);
                    var parsed = TryReadAck();
                    if (parsed is null) continue;

                    if (string.Equals(parsed.Nonce, nonce, StringComparison.Ordinal))
                    {
                        parsed.BridgeResponded = true;
                        LastState = parsed;
                        StateUpdated?.Invoke(parsed);
                        if (!parsed.Ok)
                        {
                            AppLogger.Warn($"Bridge reported error for '{cmd}': {parsed.Error}");
                        }
                        return parsed.Ok;
                    }
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Bridge dispatch failed for '{cmd}'", ex);
            return false;
        }
    }

    public XournalState? TryReadAck()
    {
        try
        {
            if (!File.Exists(AppPaths.BridgeAckFile)) return null;
            using var fs = new FileStream(AppPaths.BridgeAckFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs);
            var json = reader.ReadToEnd();
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize<XournalState>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    private static bool ExecuteShortcutFallback(string cmd)
    {
        if (!Win32.IsXournalWindow(Win32.GetForegroundWindow()))
            return false;

        if (cmd.StartsWith("draw_", StringComparison.Ordinal))
        {
            KeyboardSender.SendKeyChord((ushort)'P', ctrl: true, shift: true);
            Thread.Sleep(25);
        }

        return cmd switch
        {
            "pen" or "pen_color" or "pen_size" => KeyboardSender.SendKeyChord((ushort)'P', ctrl: true, shift: true),
            "highlighter" or "highlighter_size" => KeyboardSender.SendKeyChord((ushort)'H', ctrl: true, shift: true),
            "eraser" or "eraser_mode" or "eraser_size" => KeyboardSender.SendKeyChord((ushort)'E', ctrl: true, shift: true),
            "text" => KeyboardSender.SendKeyChord((ushort)'T', ctrl: true, shift: true),
            "select_rect" => KeyboardSender.SendKeyChord((ushort)'R', ctrl: true, shift: true),
            "select_lasso" => KeyboardSender.SendKeyChord((ushort)'G', ctrl: true, shift: true),
            "select_object" => KeyboardSender.SendKeyChord((ushort)'O', ctrl: true, shift: true),
            "vertical_space" => KeyboardSender.SendKeyChord((ushort)'V', ctrl: true, shift: true),
            "hand" => KeyboardSender.SendKeyChord((ushort)'A', ctrl: true, shift: true),
            "draw_shape_rec" => KeyboardSender.SendKeyChord((ushort)'1', ctrl: true),
            "draw_rect" => KeyboardSender.SendKeyChord((ushort)'2', ctrl: true),
            "draw_ellipse" => KeyboardSender.SendKeyChord((ushort)'3', ctrl: true),
            "draw_arrow" => KeyboardSender.SendKeyChord((ushort)'4', ctrl: true),
            "draw_coords" => KeyboardSender.SendKeyChord((ushort)'6', ctrl: true),
            "draw_line" => KeyboardSender.SendKeyChord((ushort)'7', ctrl: true),
            "undo" => KeyboardSender.SendKeyChord((ushort)'Z', ctrl: true),
            "redo" => KeyboardSender.SendKeyChord((ushort)'Y', ctrl: true),
            "cut" => KeyboardSender.SendKeyChord((ushort)'X', ctrl: true),
            "copy" => KeyboardSender.SendKeyChord((ushort)'C', ctrl: true),
            "paste" => KeyboardSender.SendKeyChord((ushort)'V', ctrl: true),
            "select_all" => KeyboardSender.SendKeyChord((ushort)'A', ctrl: true),
            "save" => KeyboardSender.SendKeyChord((ushort)'S', ctrl: true),
            "delete_selection" => KeyboardSender.SendKeyChord(Win32.VK_DELETE),
            "page_prev" => KeyboardSender.SendKeyChord(Win32.VK_PRIOR, ctrl: true),
            "page_next" => KeyboardSender.SendKeyChord(Win32.VK_NEXT, ctrl: true),
            "page_new_after" => KeyboardSender.SendKeyChord((ushort)'D', ctrl: true),
            "page_delete" => KeyboardSender.SendKeyChord(Win32.VK_DELETE, ctrl: true, shift: true),
            "toggle_sidebar" => KeyboardSender.SendKeyChord(Win32.VK_F12),
            "toggle_fullscreen" => KeyboardSender.SendKeyChord(Win32.VK_F11),
            "zoom_in" => KeyboardSender.SendKeyChord(0xBB, ctrl: true),
            "zoom_out" => KeyboardSender.SendKeyChord(0xBD, ctrl: true),
            _ => false
        };
    }
}
