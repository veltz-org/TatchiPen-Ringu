using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Input;

/// <summary>
/// Privacy-hardened, strictly stylus-only input coordinator:
/// - NEVER triggers from regular mouse clicks or finger touchscreen taps.
/// - NEVER logs or stores unrelated keystrokes or inputs.
/// - Uses OS RegisterHotKey (Ctrl+Alt+Space) instead of an always-on WH_KEYBOARD_LL hook.
/// - Installs a minimal Esc/task-switch keyboard hook ONLY while the radial wheel is visibly open,
///   and immediately unhooks it when the wheel closes.
/// - Uses exact hovering HID pen X/Y coordinates so the wheel opens dead-center at your stylus tip.
/// </summary>
public sealed class InputHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly StylusTriggerEngine _triggerEngine;
    private readonly HidPenMonitor _hidPenMonitor;
    private readonly DispatcherTimer _hidHoldTimer;

    private readonly Win32.LowLevelHookProc _mouseProc;
    private readonly Win32.LowLevelHookProc _ringOpenKeyboardProc;
    private readonly Win32.WinEventDelegate _foregroundProc;

    private IntPtr _moduleHandle;
    private IntPtr _mouseHook;
    private IntPtr _ringOpenKeyboardHook;
    private IntPtr _foregroundHook;
    private bool _disposed;
    private bool _ringVisible;
    private bool _scrollZoomLocked;
    private bool _liveTesterCaptureActive;
    private IntPtr _ringOwnerHwnd;

    private bool _hasLastHidScreenPos;
    private int _lastHidScreenX;
    private int _lastHidScreenY;
    private long _lastHidScreenPosMs;

    public event Action<int, int, IntPtr, string>? RingTriggerRequested;
    public event Action<string>? EmergencyDismissRequested;
    public event Action<IntPtr>? ForegroundWindowChanged;
    public event Action<IntPtr>? FingerTouchEndedInXournal;
    public event Action<HidPenSnapshot>? LivePenSnapshotReceived;
    public event Action<int, int, bool>? PenHoverMovedWhileRingOpen;

    public bool IsRingVisible
    {
        get => _ringVisible;
        set
        {
            if (_ringVisible == value) return;
            _ringVisible = value;
            UpdateConditionalEscapeHook(value);
        }
    }

    public bool IsScrollZoomLocked
    {
        get => _scrollZoomLocked;
        set => _scrollZoomLocked = value;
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

    public StylusTriggerEngine TriggerEngine => _triggerEngine;
    public bool IsMouseHookActive => _mouseHook != IntPtr.Zero;
    public bool IsKeyboardHookActive => _ringOpenKeyboardHook != IntPtr.Zero;
    public bool IsFallbackHotkeyActive => _hidPenMonitor.IsFallbackHotkeyRegistered;
    public bool IsHidPenActive => _hidPenMonitor.IsRegistered;

    public InputHookService(Dispatcher dispatcher, AppSettings settings)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _triggerEngine = new StylusTriggerEngine();
        ApplySettings();

        _hidPenMonitor = new HidPenMonitor();
        _hidPenMonitor.PenSnapshotReceived += OnHidPenSnapshot;
        _hidPenMonitor.FingerTouchEnded += OnFingerTouchEnded;
        _hidPenMonitor.FallbackHotkeyPressed += OnFallbackHotkeyPressed;

        _hidHoldTimer = new DispatcherTimer(DispatcherPriority.Send, _dispatcher);
        _hidHoldTimer.Tick += OnHidHoldTimerTick;

        _mouseProc = ScrollGuardAndCalibrationCallback;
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

        // Used strictly for pen orientation calibration & Xournal++ Scroll/Zoom Lock (NEVER triggers the ring from mouse/touch!)
        _mouseHook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _mouseProc, _moduleHandle, 0);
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

        AppLogger.Info($"InputHookService started (stylusOnly=True, alwaysOnKbHook=False, hotkey={IsFallbackHotkeyActive}, hidPen={IsHidPenActive}, fgHook={_foregroundHook != IntPtr.Zero}, button={_settings.TriggerButton}, gesture={_settings.TriggerGesture}, firstUsage=0x{_settings.FirstButtonHidUsage:X2})");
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
            else
            {
                if (_ringOpenKeyboardHook != IntPtr.Zero)
                {
                    Win32.UnhookWindowsHookEx(_ringOpenKeyboardHook);
                    _ringOpenKeyboardHook = IntPtr.Zero;
                }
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

    private void OnFingerTouchEnded()
    {
        if (!_scrollZoomLocked || _ringVisible) return;
        IntPtr fg = Win32.GetForegroundWindow();
        if (Win32.IsXournalWindow(fg))
        {
            FingerTouchEndedInXournal?.Invoke(fg);
        }
    }

    private void OnHidPenSnapshot(HidPenSnapshot snap)
    {
        if (snap.HasScreenPosition)
        {
            _hasLastHidScreenPos = true;
            _lastHidScreenX = snap.ScreenX;
            _lastHidScreenY = snap.ScreenY;
            _lastHidScreenPosMs = snap.TimestampMs;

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

    private (int X, int Y) ResolveExactPenPoint(in HidPenSnapshot snap)
    {
        if (snap.HasScreenPosition)
            return (snap.ScreenX, snap.ScreenY);

        return ResolveBestPenOrFallbackPoint();
    }

    private (int X, int Y) ResolveBestPenOrFallbackPoint()
    {
        if (_hasLastHidScreenPos && (Environment.TickCount64 - _lastHidScreenPosMs) <= 450)
            return (_lastHidScreenX, _lastHidScreenY);

        Win32.GetCursorPos(out var pt);
        return (pt.X, pt.Y);
    }

    private bool IsForegroundTargetAllowed(IntPtr fg)
    {
        string? fgProc = Win32.GetProcessNameForWindow(fg);
        bool isSelf = string.Equals(fgProc, AppPaths.AppInternalName, StringComparison.OrdinalIgnoreCase);
        return !isSelf && _settings.IsProcessAllowed(fgProc);
    }

    /// <summary>
    /// Strictly non-triggering low-level hook used ONLY for:
    /// 1) Auto-calibrating HID pen rotation against Windows Ink pen-driven cursor movement.
    /// 2) Blocking accidental scroll wheel / touch-emulated scroll inside Xournal++ while Scroll/Zoom Lock is ON.
    /// Regular mouse clicks and finger taps NEVER trigger, interact with, or dismiss the radial wheel.
    /// </summary>
    private IntPtr ScrollGuardAndCalibrationCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);

        try
        {
            var hookStruct = Marshal.PtrToStructure<Win32.MSLLHOOKSTRUCT>(lParam);
            if (Win32.IsSynthetic(hookStruct.dwExtraInfo))
                return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);

            int msg = wParam.ToInt32();

            // Auto-calibrate HID pen orientation strictly on pen-driven cursor movement
            if (msg == Win32.WM_MOUSEMOVE && Win32.IsPenExtraInfo(hookStruct.dwExtraInfo))
            {
                _hidPenMonitor.CalibrateOrientationFromPenCursor(hookStruct.pt.X, hookStruct.pt.Y, Environment.TickCount64);
            }

            // Layer 1 Scroll/Zoom Lock failsafe inside Xournal++ (blocks wheel & touch-mouse scroll)
            if (_scrollZoomLocked && !_ringVisible)
            {
                bool isWheel = msg is Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL;
                bool isTouchMouse = Win32.IsTouchExtraInfo(hookStruct.dwExtraInfo) && msg != Win32.WM_MOUSEMOVE;
                if ((isWheel || isTouchMouse) && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                {
                    return (IntPtr)1;
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Error("ScrollGuardAndCalibrationCallback exception", ex);
        }

        return Win32.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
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

        if (_mouseHook != IntPtr.Zero) { Win32.UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
        if (_ringOpenKeyboardHook != IntPtr.Zero) { Win32.UnhookWindowsHookEx(_ringOpenKeyboardHook); _ringOpenKeyboardHook = IntPtr.Zero; }
        if (_foregroundHook != IntPtr.Zero) { Win32.UnhookWinEvent(_foregroundHook); _foregroundHook = IntPtr.Zero; }

        _hidPenMonitor.Dispose();
        KeyboardSender.ReleaseAllHeldModifiers();
        AppLogger.Info("InputHookService cleanly unhooked and disposed.");
    }
}
