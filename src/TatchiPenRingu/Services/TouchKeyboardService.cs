using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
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
/// Strictly opens the native Windows 11 Touch Keyboard in Floating Compact mode —
/// NEVER leaves the full-width docked keyboard open (which shifts and resizes active windows).
/// </summary>
public sealed class TouchKeyboardService
{
    private const string TabletTipKeyPath = @"Software\Microsoft\TabletTip\1.7";
    private const string TabTipExePath = @"C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe";

    public async Task<bool> OpenFloatingCompactKeyboardAsync()
    {
        try
        {
            var initialState = GetKeyboardVisualState();
            bool prefsAlreadyCompact = AreCompactFloatingPreferencesSet();

            // Already visibly open in Floating Compact mode — keep it open without flickering
            if (initialState == TouchKeyboardVisualState.FloatingCompact && prefsAlreadyCompact)
            {
                AppLogger.Info("TouchKeyboardService: floating compact keyboard is already open.");
                return true;
            }

            // If currently docked or preferences need forcing, close & terminate TextInputHost BEFORE writing HKCU
            // so TextInputHost cannot overwrite EdgeTargetDockedState=0 back to 1 on shutdown!
            if (initialState == TouchKeyboardVisualState.Docked || !prefsAlreadyCompact)
            {
                await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: initialState == TouchKeyboardVisualState.Docked)
                    .ConfigureAwait(false);
            }
            else
            {
                EnsureCompactFloatingPreferences();
            }

            EnsureTabTipRunning();

            for (int attempt = 0; attempt < 3; attempt++)
            {
                var cur = GetKeyboardVisualState();
                if (cur == TouchKeyboardVisualState.FloatingCompact)
                {
                    AppLogger.Info($"TouchKeyboardService verified Floating Compact keyboard open (attempt={attempt}).");
                    return true;
                }

                // Never allow full-size Docked keyboard to stay open shifting the screen
                if (cur == TouchKeyboardVisualState.Docked)
                {
                    AppLogger.Warn($"TouchKeyboardService detected Docked keyboard (attempt={attempt}); dismissing and forcing Floating Compact.");
                    await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: true).ConfigureAwait(false);
                    EnsureTabTipRunning();
                }

                // Re-assert floating compact registry values immediately prior to toggling
                EnsureCompactFloatingPreferences();
                bool toggled = InvokeTipToggle();
                await Task.Delay(attempt == 0 ? 280 : 380).ConfigureAwait(false);

                cur = GetKeyboardVisualState();
                if (cur == TouchKeyboardVisualState.FloatingCompact)
                {
                    AppLogger.Info($"TouchKeyboardService opened Floating Compact keyboard (attempt={attempt + 1}).");
                    return true;
                }

                if (cur == TouchKeyboardVisualState.Docked)
                {
                    AppLogger.Warn($"TouchKeyboardService rejected Docked keyboard on attempt {attempt + 1}; resetting to Compact.");
                    await ResetTextInputHostAndForceCompactPrefsAsync(closeVisibleDockedFirst: true).ConfigureAwait(false);
                    EnsureTabTipRunning();
                    continue;
                }

                if (!toggled && File.Exists(TabTipExePath))
                {
                    try { Process.Start(new ProcessStartInfo(TabTipExePath) { UseShellExecute = true }); } catch { }
                    await Task.Delay(340).ConfigureAwait(false);
                }
            }

            // Final safety check: if Windows somehow still opened Docked, close it so it never shifts/resizes Xournal++
            if (GetKeyboardVisualState() == TouchKeyboardVisualState.Docked)
            {
                AppLogger.Warn("TouchKeyboardService: dismissing unexpected Docked keyboard to protect screen layout.");
                InvokeTipToggle();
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
    }

    private static async Task ResetTextInputHostAndForceCompactPrefsAsync(bool closeVisibleDockedFirst)
    {
        if (closeVisibleDockedFirst)
        {
            InvokeTipToggle();
            await Task.Delay(200).ConfigureAwait(false);
        }

        // Terminate TextInputHost cleanly BEFORE writing registry so it cannot flush stale Docked state back to HKCU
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

        await Task.Delay(180).ConfigureAwait(false);
        EnsureCompactFloatingPreferences();
        await Task.Delay(420).ConfigureAwait(false);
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

        // EdgeTargetDockedState = 0 forces floating/undocked mode so Windows never resizes/shifts desktop windows
        changed |= SetDwordIfDifferent(key, "EdgeTargetDockedState", 0);
        // LayoutPreference = 3 selects the Windows 11 Compact (one-handed floating) layout for both touch and pen
        changed |= SetDwordIfDifferent(key, "KeyboardLayoutPreference", 3);
        changed |= SetDwordIfDifferent(key, "KeyboardPenLayoutPreference", 3);
        changed |= SetDwordIfDifferent(key, "LastUsedModalityWasHandwriting", 0);
        changed |= SetDwordIfDifferent(key, "EnableDesktopModeAutoInvoke", 1);

        // Ensure valid floating screen coordinates exist so Windows spawns it centered-bottom as a floating window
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

    private static void EnsureTabTipRunning()
    {
        try
        {
            if (Process.GetProcessesByName("TabTip").Length == 0 && File.Exists(TabTipExePath))
            {
                Process.Start(new ProcessStartInfo(TabTipExePath) { UseShellExecute = true });
                Thread.Sleep(180);
            }
        }
        catch { }
    }

    private static bool InvokeTipToggle()
    {
        bool success = false;
        var thread = new Thread(() =>
        {
            try
            {
                var host = (Win32.ITipInvocation)new Win32.UIHostNoLaunch();
                try
                {
                    host.Toggle(Win32.GetDesktopWindow());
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
