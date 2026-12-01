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
/// - Serialized with a semaphore &amp; cooldown so rapid taps NEVER cause an open-close-open toggle flicker.
/// - Never kills TextInputHost unnecessarily (only if Windows is currently stuck in full-width Docked mode).
/// - Never launches TabTip.exe AND immediately calls ITipInvocation.Toggle back-to-back (root cause of open-close-open).
/// - Elevates the floating Touch Keyboard cleanly on top even when Xournal++ is in fullscreen mode.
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

            // Already open in Floating Compact mode — keep it open cleanly without toggling/flickering!
            if (initialState == TouchKeyboardVisualState.FloatingCompact)
            {
                EnsureCompactFloatingPreferences();
                PromoteKeyboardAboveFullscreenWindow();
                _lastOpenedMs = now;
                AppLogger.Info("TouchKeyboardService: floating compact keyboard already open.");
                return true;
            }

            // Re-entry guard against rapid double-invocation right after opening
            if ((now - _lastOpenedMs) < 420)
                return true;

            bool dockedPrefWasSet = IsDockedPreferenceSet();

            // Only reset TextInputHost if the keyboard is currently stuck Docked OR HKCU had Docked=1 cached
            if (initialState == TouchKeyboardVisualState.Docked || dockedPrefWasSet)
            {
                await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: initialState == TouchKeyboardVisualState.Docked)
                    .ConfigureAwait(false);
            }
            else
            {
                EnsureCompactFloatingPreferences();
            }

            // Permit Windows TextInputHost / TabTip to surface on top of fullscreen windows (e.g. Xournal++ F11)
            AllowTouchKeyboardForeground();

            // Attempt 1: Clean single COM ITipInvocation.Toggle() — opens ONCE without launching TabTip.exe separately!
            bool invoked = InvokeTipToggle(targetForegroundHwnd);
            if (!invoked && File.Exists(TabTipExePath))
            {
                // Only start TabTip.exe directly if COM server wasn't running yet
                try { Process.Start(new ProcessStartInfo(TabTipExePath) { UseShellExecute = true }); } catch { }
            }

            // Poll gently for up to 720ms (non-blocking) for the floating compact pane to appear cleanly
            var state = await WaitForKeyboardStateAsync(maxWaitMs: 720).ConfigureAwait(false);

            // If still closed after TabTip startup, perform ONE clean toggle
            if (state == TouchKeyboardVisualState.Closed)
            {
                EnsureCompactFloatingPreferences();
                InvokeTipToggle(targetForegroundHwnd);
                state = await WaitForKeyboardStateAsync(maxWaitMs: 650).ConfigureAwait(false);
            }

            // If Windows forced full-width Docked mode, reset once and open in Compact Floating mode
            if (state == TouchKeyboardVisualState.Docked)
            {
                AppLogger.Warn("TouchKeyboardService detected Docked mode; resetting cleanly to Floating Compact.");
                await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: true).ConfigureAwait(false);
                AllowTouchKeyboardForeground();
                InvokeTipToggle(targetForegroundHwnd);
                state = await WaitForKeyboardStateAsync(maxWaitMs: 720).ConfigureAwait(false);
            }

            if (state == TouchKeyboardVisualState.FloatingCompact)
            {
                PromoteKeyboardAboveFullscreenWindow();
                _lastOpenedMs = Environment.TickCount64;
                AppLogger.Info("TouchKeyboardService verified Floating Compact keyboard open cleanly (single pass).");
                return true;
            }

            // Safety: never leave full-size docked keyboard shifting the screen
            if (state == TouchKeyboardVisualState.Docked)
            {
                InvokeTipToggle(targetForegroundHwnd);
                return false;
            }

            AppLogger.Warn("TouchKeyboardService could not confirm Floating Compact keyboard open.");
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
            await Task.Delay(55).ConfigureAwait(false);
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
    /// Ensures the visible Floating Compact Touch Keyboard sits on top even when Xournal++ is fullscreen.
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
                    if (Win32.GetWindowRect(hwnd, out var r) && r.Width > 80 && r.Height > 80)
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

    private static bool IsDockedPreferenceSet()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(TabletTipKeyPath, writable: false);
            if (key is null) return false;
            return key.GetValue("EdgeTargetDockedState") is int v && v != 0;
        }
        catch { return false; }
    }

    private static async Task ResetTextInputHostAndForceCompactPrefsAsync(bool closeVisibleDockedFirst)
    {
        if (closeVisibleDockedFirst)
        {
            InvokeTipToggle(IntPtr.Zero);
            await Task.Delay(180).ConfigureAwait(false);
        }

        foreach (var proc in Process.GetProcessesByName("TextInputHost"))
        {
            try
            {
                proc.Kill();
                proc.WaitForExit(1000);
            }
            catch { }
            finally { proc.Dispose(); }
        }

        await Task.Delay(140).ConfigureAwait(false);
        EnsureCompactFloatingPreferences();
        await Task.Delay(320).ConfigureAwait(false);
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

    public static bool TryGetKeyboardRect(out Win32.RECT rect)
    {
        rect = default;
        try
        {
            var pane = (Win32.IFrameworkInputPane)new Win32.FrameworkInputPane();
            try
            {
                pane.Location(out rect);
                return rect.Width > 0 && rect.Height > 0;
            }
            finally
            {
                Marshal.ReleaseComObject(pane);
            }
        }
        catch
        {
            return false;
        }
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
