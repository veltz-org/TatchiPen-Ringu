using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Input;

/// <summary>
/// Battery-optimized, privacy-hardened, strictly stylus-only input coordinator:
/// - ZERO always-on WH_KEYBOARD_LL hook (uses OS RegisterHotKey; installs Esc/task-switch hook ONLY while wheel is open).
/// - ZERO always-on WH_MOUSE_LL hook (installs WH_MOUSE_LL ONLY while Pen Lock is ON; 0 idle wakeups when unlocked!).
/// - Calibrates HID digitizer orientation directly against Windows pen cursor inside OnHidPenSnapshot.
/// - NEVER triggers from regular mouse clicks or finger touchscreen taps.
/// - NEVER logs or stores unrelated keystrokes or inputs.
/// - Fires PenInRangeChanged directly to TouchShieldWindow for sub-millisecond PT_PEN pass-through during Pen Lock.
/// </summary>
public sealed class InputHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly StylusTriggerEngine _triggerEngine;
    private readonly HidPenMonitor _hidPenMonitor;
    private readonly DispatcherTimer _hidHoldTimer;

    private readonly Win32.LowLevelHookProc _lockMouseProc;
    private readonly Win32.LowLevelHookProc _ringOpenKeyboardProc;
    private readonly Win32.WinEventDelegate _foregroundProc;

    private IntPtr _moduleHandle;
    private IntPtr _lockMouseHook;
    private IntPtr _ringOpenKeyboardHook;
    private IntPtr _foregroundHook;
    private bool _disposed;
    private bool _ringVisible;
    private bool _scrollZoomLocked;
    private bool _liveTesterCaptureActive;
    private bool _lastPenInRange;
    private IntPtr _ringOwnerHwnd;
    private IntPtr _demoCanvasHwnd;

    private bool _hasLastHidScreenPos;
    private int _lastHidScreenX;
    private int _lastHidScreenY;
    private long _lastHidScreenPosMs;
    private bool _hasLastNativePenPos;
    private int _lastNativePenX;
    private int _lastNativePenY;
    private long _lastNativePenMs;
    private long _lastOrientationCalMs;

    public event Action<int, int, IntPtr, string>? RingTriggerRequested;
    public event Action<string>? EmergencyDismissRequested;
    public event Action<IntPtr>? ForegroundWindowChanged;
    public event Action<HidPenSnapshot>? LivePenSnapshotReceived;
    public event Action<int, int, bool>? PenHoverMovedWhileRingOpen;
    public event Action<bool>? PenInRangeChanged;
    public event Action<bool>? RingVisibilityChanged;
    public event Action<long>? RealMouseMovedWhileLocked;
    public event Action<IntPtr>? XournalToolbarClickedWhileLocked;

    public bool IsRingVisible
    {
        get => _ringVisible;
        set
        {
            if (_ringVisible == value) return;
            _ringVisible = value;
            UpdateConditionalEscapeHook(value);
            RingVisibilityChanged?.Invoke(value);
        }
    }

    public bool IsScrollZoomLocked
    {
        get => _scrollZoomLocked;
        set
        {
            if (_scrollZoomLocked == value) return;
            _scrollZoomLocked = value;
            UpdateConditionalLockMouseHook(value);
        }
    }

    public bool LiveTesterCaptureActive
    {
        get => _liveTesterCaptureActive;
        set => _liveTesterCaptureActive = value;
    }

    public IntPtr RingOverlayHwnd
    {
        get => _ringOwnerHwnd;
        set => _ringOwnerHwnd = value;
    }

    public IntPtr DemoCanvasHwnd
    {
        get => _demoCanvasHwnd;
        set => _demoCanvasHwnd = value;
    }

    public StylusTriggerEngine TriggerEngine => _triggerEngine;
    public bool IsMouseHookActive => _lockMouseHook != IntPtr.Zero;
    public bool IsKeyboardHookActive => _ringOpenKeyboardHook != IntPtr.Zero;
    public bool IsFallbackHotkeyActive => _hidPenMonitor.IsFallbackHotkeyRegistered;
    public bool IsHidPenActive => _hidPenMonitor.IsRegistered;
    public IReadOnlyCollection<ushort> ObservedPenButtonUsages => _hidPenMonitor.ObservedButtonUsages;

    public InputHookService(Dispatcher dispatcher, AppSettings settings)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _triggerEngine = new StylusTriggerEngine();
        ApplySettings();

        _hidPenMonitor = new HidPenMonitor();
        _hidPenMonitor.PenSnapshotReceived += OnHidPenSnapshot;
        _hidPenMonitor.FallbackHotkeyPressed += OnFallbackHotkeyPressed;

        _hidHoldTimer = new DispatcherTimer(DispatcherPriority.Send, _dispatcher);
        _hidHoldTimer.Tick += OnHidHoldTimerTick;

        _lockMouseProc = LockScrollGuardCallback;
        _ringOpenKeyboardProc = RingOpenKeyboardHookCallback;
        _foregroundProc = ForegroundEventCallback;
    }

    public void ApplySettings()
    {
        _triggerEngine.TriggerButton = _settings.TriggerButton;
        _triggerEngine.TriggerGesture = _settings.TriggerGesture == StylusTriggerGesture.DoubleRightClick
            ? StylusTriggerGesture.HoverShortPress
            : _settings.TriggerGesture;
        _triggerEngine.FirstButtonHidUsage = _settings.FirstButtonHidUsage == 0
            ? Win32.HID_USAGE_BARREL_SWITCH
            : _settings.FirstButtonHidUsage;
        _triggerEngine.TopButtonHidUsage = _settings.TopButtonHidUsage == 0
            ? Win32.HID_USAGE_INVERT
            : _settings.TopButtonHidUsage;
        _triggerEngine.HoverShortPressMaxMs = Math.Clamp(_settings.HoverShortPressMaxMs, 150, 900);
        _triggerEngine.HoldTriggerMs = Math.Clamp(_settings.HoldTriggerMs, 120, 700);
        _triggerEngine.DoubleTapWindowMs = Math.Clamp(_settings.DoubleTapWindowMs, 200, 600);
        _triggerEngine.HoverDoubleTapWindowMs = Math.Clamp(_settings.HoverHoldArmWindowMs, 280, 900);

        _hidPenMonitor?.SetFallbackHotkeyEnabled(_settings.EnableFallbackHotkey);
    }

    public void Start()
    {
        _hidPenMonitor.Start(registerFallbackHotkey: _settings.EnableFallbackHotkey);

        using var curProc = Process.GetCurrentProcess();
        using var curMod = curProc.MainModule;
        _moduleHandle = Win32.GetModuleHandle(curMod?.ModuleName);

        // Battery optimization: NO always-on WH_MOUSE_LL and NO always-on WH_KEYBOARD_LL at startup!
        // Only lightweight OS event-driven foreground hook + HID Raw Input Pen sink + RegisterHotKey.
        _foregroundHook = Win32.SetWinEventHook(
            Win32.EVENT_SYSTEM_FOREGROUND,
            Win32.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _foregroundProc,
            0,
            0,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        AppLogger.Info($"InputHookService started (stylusOnly=True, alwaysOnKbHook=False, alwaysOnMouseHook=False, hotkey={IsFallbackHotkeyActive}, hidPen={IsHidPenActive}, fgHook={_foregroundHook != IntPtr.Zero}, button={_settings.TriggerButton}, gesture={_settings.TriggerGesture}, firstUsage=0x{_settings.FirstButtonHidUsage:X2})");
    }

    public void ResetState()
    {
        _triggerEngine.Reset();
        _dispatcher.BeginInvoke(() => _hidHoldTimer.Stop());
    }

    private void UpdateConditionalEscapeHook(bool install)
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            if (install)
            {
                if (_ringOpenKeyboardHook == IntPtr.Zero && _moduleHandle != IntPtr.Zero)
                {
                    _ringOpenKeyboardHook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _ringOpenKeyboardProc, _moduleHandle, 0);
                }
            }
            else if (_ringOpenKeyboardHook != IntPtr.Zero)
            {
                Win32.UnhookWindowsHookEx(_ringOpenKeyboardHook);
                _ringOpenKeyboardHook = IntPtr.Zero;
            }
        });
    }

    private void UpdateConditionalLockMouseHook(bool install)
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            if (install)
            {
                if (_lockMouseHook == IntPtr.Zero && _moduleHandle != IntPtr.Zero)
                {
                    _lockMouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _lockMouseProc, _moduleHandle, 0);
                }
            }
            else if (_lockMouseHook != IntPtr.Zero)
            {
                Win32.UnhookWindowsHookEx(_lockMouseHook);
                _lockMouseHook = IntPtr.Zero;
            }
        });
    }

    private void OnFallbackHotkeyPressed()
    {
        if (!_settings.TriggersEnabled || !_settings.EnableFallbackHotkey) return;

        if (_ringVisible)
        {
            EmergencyDismissRequested?.Invoke("hotkey_toggle_off");
            return;
        }

        IntPtr fg = Win32.GetForegroundWindow();
        var (x, y) = ResolveBestPenOrFallbackPoint();
        RingTriggerRequested?.Invoke(x, y, fg, "hotkey_ctrl_alt_space");
    }

    private void OnHidPenSnapshot(HidPenSnapshot snap)
    {
        if (snap.InRange != _lastPenInRange)
        {
            _lastPenInRange = snap.InRange;
            PenInRangeChanged?.Invoke(snap.InRange);
        }

        if (snap.HasScreenPosition)
        {
            _hasLastHidScreenPos = true;
            _lastHidScreenX = snap.ScreenX;
            _lastHidScreenY = snap.ScreenY;
            _lastHidScreenPosMs = snap.TimestampMs;

            // Lightweight orientation verification using Windows Ink cursor without needing any global WH_MOUSE_LL hook!
            // Calibrates immediately on first hover (when _lastOrientationCalMs == 0) and periodically thereafter.
            if (snap.InRange && (_lastOrientationCalMs == 0 || (snap.TimestampMs - _lastOrientationCalMs) >= 1200))
            {
                _lastOrientationCalMs = snap.TimestampMs;
                if (Win32.GetCursorPos(out var curPt))
                {
                    _hidPenMonitor.CalibrateOrientationFromPenCursor(curPt.X, curPt.Y, snap.TimestampMs);
                }
            }

            if (_ringVisible)
            {
                PenHoverMovedWhileRingOpen?.Invoke(snap.ScreenX, snap.ScreenY, snap.TipDown);
            }
        }

        LivePenSnapshotReceived?.Invoke(snap);

        if (!_settings.TriggersEnabled || _liveTesterCaptureActive)
            return;

        IntPtr fg = Win32.GetForegroundWindow();
        bool isTargetContext = IsForegroundTargetAllowed(fg);

        var decision = _triggerEngine.OnHidPenSnapshot(in snap, isTargetContext, _ringVisible);
        switch (decision.Kind)
        {
            case HidTriggerActionKind.ArmHoldTimer:
                _hidHoldTimer.Stop();
                _hidHoldTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(decision.DeferMs, 80, 800));
                _hidHoldTimer.Start();
                break;

            case HidTriggerActionKind.CancelHoldTimer:
                _hidHoldTimer.Stop();
                break;

            case HidTriggerActionKind.OpenRing:
                _hidHoldTimer.Stop();
                var (x, y) = ResolveExactPenPoint(in snap);
                RingTriggerRequested?.Invoke(x, y, fg, decision.Reason);
                break;

            case HidTriggerActionKind.ToggleCloseRing:
                _hidHoldTimer.Stop();
                EmergencyDismissRequested?.Invoke(decision.Reason);
                break;
        }
    }

    private void OnHidHoldTimerTick(object? sender, EventArgs e)
    {
        _hidHoldTimer.Stop();
        if (!_settings.TriggersEnabled || _liveTesterCaptureActive) return;

        IntPtr fg = Win32.GetForegroundWindow();
        bool allowed = IsForegroundTargetAllowed(fg);
        var decision = _triggerEngine.OnHidHoldTimerElapsed(Environment.TickCount64, allowed, _ringVisible);
        if (decision.Kind == HidTriggerActionKind.OpenRing)
        {
            var (x, y) = ResolveBestPenOrFallbackPoint();
            RingTriggerRequested?.Invoke(x, y, fg, decision.Reason);
        }
    }

    public void RecordNativePenScreenPosition(int screenX, int screenY, long nowMs)
    {
        _hasLastNativePenPos = true;
        _lastNativePenX = screenX;
        _lastNativePenY = screenY;
        _lastNativePenMs = nowMs;
    }

    private (int X, int Y) ResolveExactPenPoint(in HidPenSnapshot snap)
    {
        // Always spawn at live DPI-aware PT_PEN / HID stylus tip coordinates (never stale mouse GetCursorPos!)
        if (_hasLastNativePenPos && (snap.TimestampMs - _lastNativePenMs) <= 40)
            return (_lastNativePenX, _lastNativePenY);

        if (snap.HasScreenPosition)
            return (snap.ScreenX, snap.ScreenY);

        return ResolveBestPenOrFallbackPoint();
    }

    private (int X, int Y) ResolveBestPenOrFallbackPoint()
    {
        long now = Environment.TickCount64;
        if (_hasLastNativePenPos && (now - _lastNativePenMs) <= 2500 &&
            (!_hasLastHidScreenPos || _lastNativePenMs >= _lastHidScreenPosMs))
            return (_lastNativePenX, _lastNativePenY);

        // Prefer recent live HID stylus coordinates over mouse cursor
        if (_hasLastHidScreenPos && (now - _lastHidScreenPosMs) <= 3000)
            return (_lastHidScreenX, _lastHidScreenY);

        Win32.GetCursorPos(out var pt);
        return (pt.X, pt.Y);
    }

    private bool IsForegroundTargetAllowed(IntPtr fg)
    {
        if (_demoCanvasHwnd != IntPtr.Zero && fg == _demoCanvasHwnd)
            return true;

        string? fgProc = Win32.GetProcessNameForWindow(fg);
        bool isSelf = string.Equals(fgProc, AppPaths.AppInternalName, StringComparison.OrdinalIgnoreCase);
        return !isSelf && _settings.IsProcessAllowed(fgProc);
    }

    /// <summary>
    /// Installed STRICTLY ONLY while Pen Lock is ON (unhooked with 0% CPU whenever unlocked):
    /// 1) Blocks scroll wheel, horizontal wheel, and touch-promoted mouse clicks inside Xournal++.
    /// 2) Notifies TouchShieldWindow when real desktop mouse moves so normal mouse clicking still passes through.
    /// </summary>
    private IntPtr LockScrollGuardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !_scrollZoomLocked)
            return Win32.CallNextHookEx(_lockMouseHook, nCode, wParam, lParam);

        try
        {
            var hookStruct = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
            if (Win32.IsSynthetic(hookStruct.dwExtraInfo))
                return Win32.CallNextHookEx(_lockMouseHook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            bool isTouch = Win32.IsTouchExtraInfo(hookStruct.dwExtraInfo);
            bool isPen = Win32.IsPenExtraInfo(hookStruct.dwExtraInfo);

            IntPtr fg = Win32.GetForegroundWindow();
            if (!_ringVisible && Win32.IsXournalWindow(fg))
            {
                bool isWheel = msg is Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL;
                if (isWheel || (isTouch && msg != Win32.WM_MOUSEMOVE))
                {
                    return (IntPtr)1;
                }

                // If user clicks inside Xournal++'s top toolbar (e.g. Setsquare / Compass toolbar buttons!)
                // while Touch Lock is ON, notify ScrollZoomLockService to sync ruler pass-through immediately!
                if (msg == Win32.WM_LBUTTONUP && !isTouch)
                {
                    if (Win32.GetWindowRect(fg, out var wr))
                    {
                        var (_, _, scaleY) = Win32.GetMonitorMetricsAt(hookStruct.pt.X, hookStruct.pt.Y);
                        int topStrip = (int)Math.Round(135 * Math.Max(1.0, scaleY));
                        if (hookStruct.pt.Y >= wr.Top && hookStruct.pt.Y <= wr.Top + topStrip)
                        {
                            XournalToolbarClickedWhileLocked?.Invoke(fg);
                        }
                    }
                }

                // Real physical mouse/touchpad movement lets mouse clicks pass through TouchShieldWindow cleanly,
                // STRICTLY gated so touch-promoted WM_MOUSEMOVE during/right after finger touch NEVER drops Touch Lock!
                long nowMs = Environment.TickCount64;
                bool recentFingerTouch = _hidPenMonitor.IsTouchContactActive || (nowMs - _hidPenMonitor.LastTouchEndedMs) < 500;
                if (msg == Win32.WM_MOUSEMOVE && !isTouch && !isPen && !recentFingerTouch)
                {
                    RealMouseMovedWhileLocked?.Invoke(nowMs);
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("LockScrollGuardCallback exception", ex);
        }

        return Win32.CallNextHookEx(_lockMouseHook, nCode, wParam, lParam);
    }

    /// <summary>
    /// Minimal conditional hook installed STRICTLY ONLY while the radial wheel overlay is visible.
    /// Checks ONLY Esc / Win / Alt+Tab to dismiss the wheel cleanly — NEVER inspects, stores, or logs any other keys.
    /// </summary>
    private IntPtr RingOpenKeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !_ringVisible)
            return Win32.CallNextHookEx(_ringOpenKeyboardHook, nCode, wParam, lParam);

        try
        {
            var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
            if (Win32.IsSynthetic(kb.dwExtraInfo))
                return Win32.CallNextHookEx(_ringOpenKeyboardHook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            if (msg is Win32.WM_KEYDOWN or Win32.WM_SYSKEYDOWN)
            {
                if (kb.vkCode == Win32.VK_ESCAPE)
                {
                    _triggerEngine.Reset();
                    _dispatcher.BeginInvoke(() =>
                    {
                        _hidHoldTimer.Stop();
                        KeyboardSender.ReleaseAllHeldModifiers();
                        EmergencyDismissRequested?.Invoke("escape_key");
                    });
                    return (IntPtr)1;
                }

                if (kb.vkCode is Win32.VK_LWIN or Win32.VK_RWIN ||
                    (kb.vkCode == Win32.VK_TAB && (Win32.IsKeyDown(Win32.VK_LMENU) || Win32.IsKeyDown(Win32.VK_RMENU))))
                {
                    _triggerEngine.Reset();
                    _dispatcher.BeginInvoke(() => EmergencyDismissRequested?.Invoke("task_switch_key"));
                }
            }
        }
        catch { }

        return Win32.CallNextHookEx(_ringOpenKeyboardHook, nCode, wParam, lParam);
    }

    private void ForegroundEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (hwnd == _ringOwnerHwnd) return;

        _triggerEngine.Reset();
        _dispatcher.BeginInvoke(() =>
        {
            _hidHoldTimer.Stop();
            if (_ringVisible) EmergencyDismissRequested?.Invoke("foreground_changed");
            ForegroundWindowChanged?.Invoke(hwnd);
        });
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        // Ignore routine AC/battery StatusChange events so plugging/unplugging power never disrupts Pen Lock!
        if (e.Mode != PowerModes.Suspend) return;

        AppLogger.Info($"PowerModeChanged: {e.Mode}");
        _triggerEngine.Reset();
        _dispatcher.BeginInvoke(() =>
        {
            _hidHoldTimer.Stop();
            KeyboardSender.ReleaseAllHeldModifiers();
            EmergencyDismissRequested?.Invoke($"power_{e.Mode}");
        });
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        AppLogger.Info($"SessionSwitch: {e.Reason}");
        _triggerEngine.Reset();
        _dispatcher.BeginInvoke(() =>
        {
            _hidHoldTimer.Stop();
            KeyboardSender.ReleaseAllHeldModifiers();
            EmergencyDismissRequested?.Invoke($"session_{e.Reason}");
        });
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
        try { SystemEvents.SessionSwitch -= OnSessionSwitch; } catch { }
        try { _hidHoldTimer.Stop(); } catch { }

        if (_lockMouseHook != IntPtr.Zero) { Win32.UnhookWindowsHookEx(_lockMouseHook); _lockMouseHook = IntPtr.Zero; }
        if (_ringOpenKeyboardHook != IntPtr.Zero) { Win32.UnhookWindowsHookEx(_ringOpenKeyboardHook); _ringOpenKeyboardHook = IntPtr.Zero; }
        if (_foregroundHook != IntPtr.Zero) { Win32.UnhookWinEvent(_foregroundHook); _foregroundHook = IntPtr.Zero; }

        _hidPenMonitor.Dispose();
        KeyboardSender.ReleaseAllHeldModifiers();
        AppLogger.Info("InputHookService cleanly unhooked and disposed.");
    }
}
