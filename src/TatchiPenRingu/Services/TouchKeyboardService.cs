using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

public enum TouchKeyboardVisualState
{
    Closed,
    FloatingCompact,
    Docked
}

/// <summary>
/// Opens the native Windows 11 Touch Keyboard strictly in Floating Compact mode ONCE cleanly:
/// - Eliminates the ~50ms open-close bounce: checks BOTH IFrameworkInputPane.Location AND visible
///   TextInputHost.exe window rects (Windows 11 returns an empty 0x0 Location rect for Floating mode
///   because floating keyboards don't reserve app-bar space!), and invokes ITipInvocation.Toggle
///   EXACTLY ONCE per open request.
/// - Recovers cleanly even if the user accidentally tapped Dock or switched to Full/Split layout:
///   writes all HKCU\Software\Microsoft\TabletTip\1.7 Compact Floating preferences, restarts
///   TextInputHost cleanly ONLY when layout/docked state drifted, waits for respawn, then toggles once.
/// - Promotes the floating Touch Keyboard on top even when Xournal++ is in fullscreen (F11) mode.
/// </summary>
public sealed class TouchKeyboardService
{
    private const string TabletTipKeyPath = @"Software\Microsoft\TabletTip\1.7";
    private const string TabTipExePath = @"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe";

    private readonly SemaphoreSlim _openLock = new(1, 1);
    private long _lastOpenedMs;

    public async Task<bool> OpenFloatingCompactKeyboardAsync(IntPtr targetForegroundHwnd = default)
    {
        if (!await _openLock.WaitAsync(0).ConfigureAwait(false))
            return true;

        try
        {
            long now = Environment.TickCount64;
            var initialState = GetKeyboardVisualState();

            // Already open in Floating Compact mode — keep it open cleanly without toggling/flashing!
            if (initialState == TouchKeyboardVisualState.FloatingCompact)
            {
                EnsureCompactFloatingPreferences();
                PromoteKeyboardAboveFullscreenWindow();
                _lastOpenedMs = now;
                AppLogger.Info("TouchKeyboardService: floating compact keyboard already open.");
                return true;
            }

            // Re-entry guard against rapid double-invocation right after opening
            if ((now - _lastOpenedMs) < 550)
                return true;

            bool prefsDrifted = !AreCompactFloatingPreferencesSet();

            // If user accidentally docked the keyboard or switched layout away from Compact Floating,
            // cleanly reset TextInputHost BEFORE toggling so Windows reloads Compact Floating preferences!
            if (initialState == TouchKeyboardVisualState.Docked || prefsDrifted)
            {
                AppLogger.Info($"TouchKeyboardService: recovering Compact Floating layout (initial={initialState}, prefsDrifted={prefsDrifted}).");
                await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: initialState == TouchKeyboardVisualState.Docked)
                    .ConfigureAwait(false);
            }
            else
            {
                EnsureCompactFloatingPreferences();
            }

            AllowTouchKeyboardForeground();

            // Invoke COM ITipInvocation.Toggle() EXACTLY ONCE!
            // Never fire a blind second Toggle — that was the root cause of the ~50ms flash-close bounce!
            bool invoked = InvokeTipToggle(targetForegroundHwnd);
            if (!invoked && File.Exists(TabTipExePath))
            {
                try { Process.Start(new ProcessStartInfo(TabTipExePath) { UseShellExecute = true }); } catch { }
            }

            var state = await WaitForKeyboardStateAsync(maxWaitMs: 1150).ConfigureAwait(false);

            // Only if Windows STILL forced full-width Docked mode do we do one clean recovery pass
            if (state == TouchKeyboardVisualState.Docked)
            {
                AppLogger.Warn("TouchKeyboardService detected Docked mode after open; resetting once to Floating Compact.");
                await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: true).ConfigureAwait(false);
                AllowTouchKeyboardForeground();
                InvokeTipToggle(targetForegroundHwnd);
                state = await WaitForKeyboardStateAsync(maxWaitMs: 1150).ConfigureAwait(false);
            }

            if (state == TouchKeyboardVisualState.FloatingCompact)
            {
                PromoteKeyboardAboveFullscreenWindow();
                _lastOpenedMs = Environment.TickCount64;
                AppLogger.Info("TouchKeyboardService verified Floating Compact keyboard open cleanly (single toggle, zero bounce).");
                return true;
            }

            // If Windows opened floating without reporting a rect yet, wait briefly and promote without double-toggling!
            if (invoked && state == TouchKeyboardVisualState.Closed)
            {
                await Task.Delay(220).ConfigureAwait(false);
                PromoteKeyboardAboveFullscreenWindow();
                _lastOpenedMs = Environment.TickCount64;
                AppLogger.Info("TouchKeyboardService issued single ITipInvocation.Toggle (skipped double-toggle to prevent 50ms bounce).");
                return true;
            }

            // Safety: never leave a full-size docked keyboard resizing the user's windows
            if (state == TouchKeyboardVisualState.Docked)
            {
                InvokeTipToggle(targetForegroundHwnd);
                return false;
            }

            return false;
        }
        catch (Exception ex)
        {
            AppLogger.Error("OpenFloatingCompactKeyboardAsync failed", ex);
            return false;
        }
        finally
        {
            _openLock.Release();
        }
    }

    private static async Task<TouchKeyboardVisualState> WaitForKeyboardStateAsync(int maxWaitMs)
    {
        long deadline = Environment.TickCount64 + maxWaitMs;
        while (Environment.TickCount64 < deadline)
        {
            var st = GetKeyboardVisualState();
            if (st != TouchKeyboardVisualState.Closed)
                return st;
            await Task.Delay(60).ConfigureAwait(false);
        }
        return GetKeyboardVisualState();
    }

    private static void AllowTouchKeyboardForeground()
    {
        try
        {
            foreach (var procName in new[] { "TextInputHost", "TabTip" })
            {
                foreach (var p in Process.GetProcessesByName(procName))
                {
                    try { Win32.AllowSetForegroundWindow(p.Id); } catch { }
                    finally { p.Dispose(); }
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// Ensures the visible Floating Compact Touch Keyboard sits cleanly on top even when Xournal++ is fullscreen.
    /// </summary>
    private static void PromoteKeyboardAboveFullscreenWindow()
    {
        try
        {
            Win32.EnumWindows((hwnd, _) =>
            {
                if (!Win32.IsWindowVisible(hwnd)) return true;
                string? proc = Win32.GetProcessNameForWindow(hwnd);
                if (proc is not null &&
                    (proc.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                     proc.Equals("TabTip", StringComparison.OrdinalIgnoreCase)))
                {
                    if (Win32.GetWindowRect(hwnd, out var r) && r.Width > 120 && r.Height > 100)
                    {
                        Win32.SetWindowPos(
                            hwnd,
                            Win32.HWND_TOPMOST,
                            0, 0, 0, 0,
                            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
                    }
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
    }

    private static async Task ResetTextInputHostAndForceCompactPrefsAsync(bool closeVisibleDockedFirst)
    {
        if (closeVisibleDockedFirst)
        {
            InvokeTipToggle(IntPtr.Zero);
            await Task.Delay(180).ConfigureAwait(false);
        }

        // Write registry preferences BEFORE and AFTER restarting TextInputHost so no stale cached value survives
        EnsureCompactFloatingPreferences();

        foreach (var proc in Process.GetProcessesByName("TextInputHost"))
        {
            try
            {
                proc.Kill();
                proc.WaitForExit(1200);
            }
            catch { }
            finally { proc.Dispose(); }
        }

        await Task.Delay(160).ConfigureAwait(false);
        EnsureCompactFloatingPreferences();

        // Wait cleanly for Windows to respawn TextInputHost so the single Toggle lands on a ready host!
        long respawnDeadline = Environment.TickCount64 + 1400;
        while (Environment.TickCount64 < respawnDeadline)
        {
            var running = Process.GetProcessesByName("TextInputHost");
            bool ready = running.Length > 0;
            foreach (var p in running) p.Dispose();
            if (ready)
            {
                await Task.Delay(180).ConfigureAwait(false);
                break;
            }
            await Task.Delay(80).ConfigureAwait(false);
        }
    }

    public static bool AreCompactFloatingPreferencesSet()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TabletTipKeyPath, writable: false);
            if (key is null) return false;
            return IsDwordEqual(key, "EdgeTargetDockedState", 0) &&
                   IsDwordEqual(key, "KeyboardLayoutPreference", 3) &&
                   IsDwordEqual(key, "KeyboardPenLayoutPreference", 3) &&
                   IsDwordEqual(key, "LastUsedModalityWasHandwriting", 0);
        }
        catch
        {
            return false;
        }
    }

    public static bool EnsureCompactFloatingPreferences()
    {
        bool changed = false;
        using var key = Registry.CurrentUser.CreateSubKey(TabletTipKeyPath, writable: true);
        if (key is null) return false;

        changed |= SetDwordIfDifferent(key, "EdgeTargetDockedState", 0);
        changed |= SetDwordIfDifferent(key, "KeyboardLayoutPreference", 3);
        changed |= SetDwordIfDifferent(key, "KeyboardPenLayoutPreference", 3);
        changed |= SetDwordIfDifferent(key, "LastUsedModalityWasHandwriting", 0);
        changed |= SetDwordIfDifferent(key, "TipbandDesiredVisibility", 1);
        changed |= SetDwordIfDifferent(key, "EnableDesktopModeAutoInvoke", 1);

        if (key.GetValue("OptimizedKeyboardRelativeXPositionOnScreen") is null)
            key.SetValue("OptimizedKeyboardRelativeXPositionOnScreen", 50000, RegistryValueKind.DWord);
        if (key.GetValue("OptimizedKeyboardRelativeYPositionOnScreen") is null)
            key.SetValue("OptimizedKeyboardRelativeYPositionOnScreen", 65000, RegistryValueKind.DWord);

        return changed;
    }

    public static TouchKeyboardVisualState ClassifyKeyboardRect(Win32.RECT rect, int screenWidth)
    {
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return TouchKeyboardVisualState.Closed;

        int safeScreenW = Math.Max(640, screenWidth);
        bool spansScreenEdges = rect.Left <= 16 && rect.Right >= (safeScreenW - 16);
        bool tooWideForCompact = width >= (int)(safeScreenW * 0.65);

        return (spansScreenEdges || tooWideForCompact)
            ? TouchKeyboardVisualState.Docked
            : TouchKeyboardVisualState.FloatingCompact;
    }

    public static TouchKeyboardVisualState GetKeyboardVisualState()
    {
        if (!TryGetKeyboardRect(out var rect))
            return TouchKeyboardVisualState.Closed;

        int screenW = Math.Max(640, Win32.GetSystemMetrics(0)); // SM_CXSCREEN
        return ClassifyKeyboardRect(rect, screenW);
    }

    /// <summary>
    /// Dual Windows 11 visibility probe:
    ///   1. Queries IFrameworkInputPane.Location (reports Docked and sometimes Floating bounds).
    ///   2. Falls back to visible TextInputHost.exe window bounds (crucial on Windows 11 because
    ///      undocked/floating Touch Keyboard often reports 0x0 via IFrameworkInputPane!).
    /// </summary>
    public static bool TryGetKeyboardRect(out Win32.RECT rect)
    {
        rect = default;
        try
        {
            var pane = (Win32.IFrameworkInputPane)new Win32.FrameworkInputPane();
            try
            {
                pane.Location(out rect);
                if (rect.Width > 80 && rect.Height > 80)
                    return true;
            }
            finally
            {
                Marshal.ReleaseComObject(pane);
            }
        }
        catch { }

        return TryFindVisibleTextInputHostRect(out rect);
    }

    private static bool TryFindVisibleTextInputHostRect(out Win32.RECT foundRect)
    {
        Win32.RECT best = default;
        bool found = false;
        int screenW = Math.Max(640, Win32.GetSystemMetrics(0));
        int screenH = Math.Max(480, Win32.GetSystemMetrics(1));

        try
        {
            Win32.EnumWindows((hwnd, _) =>
            {
                if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd)) return true;
                string? proc = Win32.GetProcessNameForWindow(hwnd);
                if (proc is null || !proc.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (Win32.GetWindowRect(hwnd, out var r))
                {
                    int w = r.Width;
                    int h = r.Height;
                    // Real floating/docked Touch Keyboard window is >= 180x140 and NOT a full-screen invisible host cover
                    bool isFullScreenCover = w >= (screenW - 8) && h >= (screenH - 60);
                    if (w >= 180 && h >= 140 && !isFullScreenCover)
                    {
                        best = r;
                        found = true;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }

        foundRect = best;
        return found;
    }

    private static bool InvokeTipToggle(IntPtr targetHwnd)
    {
        bool success = false;
        var thread = new Thread(() =>
        {
            try
            {
                var host = (Win32.ITipInvocation)new Win32.UIHostNoLaunch();
                try
                {
                    IntPtr toggleTarget = (targetHwnd != IntPtr.Zero && Win32.IsWindow(targetHwnd))
                        ? targetHwnd
                        : Win32.GetDesktopWindow();
                    host.Toggle(toggleTarget);
                    success = true;
                }
                finally
                {
                    Marshal.ReleaseComObject(host);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"ITipInvocation.Toggle failed: {ex.Message}");
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(2000);
        return success;
    }

    private static bool IsDwordEqual(RegistryKey key, string name, int desired)
        => key.GetValue(name) is int curInt && curInt == desired;

    private static bool SetDwordIfDifferent(RegistryKey key, string name, int desired)
    {
        if (IsDwordEqual(key, name, desired)) return false;
        key.SetValue(name, desired, RegistryValueKind.DWord);
        return true;
    }
}
