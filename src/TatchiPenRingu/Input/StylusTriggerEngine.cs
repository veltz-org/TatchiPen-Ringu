using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Input;

public enum TriggerDecisionKind
{
    PassThrough,
    ConsumeOnly,
    ConsumeAndDeferHold,
    ConsumeAndDeferSecondTap,
    ConsumeAndOpenRing,
    FlushPendingRightDown,
    ReplayPendingSingleRightClick
}

public enum HidTriggerActionKind
{
    None,
    ArmHoldTimer,
    CancelHoldTimer,
    OpenRing,
    ToggleCloseRing
}

public readonly record struct TriggerDecision(
    TriggerDecisionKind Kind,
    int X = 0,
    int Y = 0,
    int DeferMs = 0,
    string Reason = "");

public readonly record struct HidTriggerDecision(
    HidTriggerActionKind Kind,
    int DeferMs = 0,
    string Reason = "");

/// <summary>
/// Pure, deterministic, event-driven state machine for TatchiPen Ringu's HP MPP 2.0 Tilt Pen triggers.
///
/// Works DIRECTLY from HID Raw Input (WM_INPUT / ELAN2514) so Xournal++'s native WM_POINTER handling
/// can NEVER swallow or conflict with the stylus trigger:
/// - Default: First (front/lower) barrel button via HoverShortPress (short press &amp; release while hovering, Tip=0).
///   * Normal writing (Tip=1, button off) is 100% untouched.
///   * Back/eraser button stays 100% free as eraser.
///   * Holding first button + touching screen (Tip=1 during press) cancels hover trigger so right-click select/copy works with 0ms delay!
/// - Configurable alternatives: HoverHold, HoverDoubleTap, DoubleRightClick, and Back / Both / Any button choices.
/// </summary>
public sealed class StylusTriggerEngine
{
    private enum RightButtonState
    {
        Idle,
        HoldingFirstDown,
        WaitingSecondDown,
        SuppressingTriggerUp
    }

    private readonly object _lock = new();

    // Trigger configuration
    public StylusTriggerButton TriggerButton { get; set; } = StylusTriggerButton.FirstBarrelButton;
    public StylusTriggerGesture TriggerGesture { get; set; } = StylusTriggerGesture.HoverShortPress;
    public ushort FirstButtonHidUsage { get; set; } = Win32.HID_USAGE_BARREL_SWITCH; // 0x44
    public ushort TopButtonHidUsage { get; set; } = Win32.HID_USAGE_INVERT; // 0x3C / tail cap

    // Timing & movement thresholds
    public int HoverShortPressMaxMs { get; set; } = 420;
    public int HoldTriggerMs { get; set; } = 220;
    public int HoldFlushMs { get; set; } = 210;
    public int SecondTapWaitMs { get; set; } = 240;
    public int DoubleTapWindowMs { get; set; } = 360;
    public int HoverDoubleTapWindowMs { get; set; } = 480;
    public int HoverArmExpiryMs { get; set; } = 1500;
    public int DragThresholdPx { get; set; } = 12;
    public int DoubleTapRadiusPx { get; set; } = 34;
    public int PostOpenDebounceMs { get; set; } = 220;

    // Mouse double-right-click state
    private RightButtonState _state = RightButtonState.Idle;
    private int _firstX;
    private int _firstY;
    private long _firstDownMs;
    private long _firstUpMs;
    private long _lastTriggerOpenMs = -10_000;

    // Direct HID pen button state
    private bool _prevTargetBtnDown;
    private bool _hidPressActive;
    private bool _hidSawTipDuringPress;
    private bool _hidHoldFiredForCurrentPress;
    private long _hidPressStartedMs;
    private int _hidHoverTapCount;
    private bool _hidSawReleaseAfterTap1;
    private long _hidFirstTapRiseMs;
    private bool _isHoverArmedForTipTouch;
    private long _hoverArmedAtMs;
    private long _hoverReleaseGraceUntilMs;

    public bool IsHoverArmed
    {
        get { lock (_lock) return _isHoverArmedForTipTouch; }
    }

    public bool IsIdle
    {
        get { lock (_lock) return _state == RightButtonState.Idle; }
    }

    public bool EvaluateTargetButtonDown(in HidPenSnapshot snap)
    {
        bool firstDown = FirstButtonHidUsage switch
        {
            Win32.HID_USAGE_BARREL_SWITCH => snap.Barrel1Down,
            Win32.HID_USAGE_SECONDARY_BARREL => snap.Barrel2Down,
            Win32.HID_USAGE_ERASER => snap.EraserDown,
            Win32.HID_USAGE_INVERT => snap.InvertDown,
            _ => snap.HasUsage(FirstButtonHidUsage)
        };

        bool backDown = FirstButtonHidUsage is Win32.HID_USAGE_ERASER or Win32.HID_USAGE_INVERT
            ? (snap.Barrel1Down || snap.Barrel2Down)
            : (snap.EraserDown || snap.Barrel2Down);

        bool topCapDown = TopButtonHidUsage switch
        {
            Win32.HID_USAGE_INVERT => snap.InvertDown || snap.EraserDown,
            Win32.HID_USAGE_ERASER => snap.EraserDown || snap.InvertDown,
            Win32.HID_USAGE_SECONDARY_BARREL => snap.Barrel2Down,
            Win32.HID_USAGE_BARREL_SWITCH => snap.Barrel1Down,
            _ => snap.HasUsage(TopButtonHidUsage)
        };

        return TriggerButton switch
        {
            StylusTriggerButton.FirstBarrelButton => firstDown,
            StylusTriggerButton.BackEraserButton => backDown,
            StylusTriggerButton.TopCapButton => topCapDown,
            StylusTriggerButton.BothButtons => firstDown && backDown,
            StylusTriggerButton.AnyBarrelButton => snap.Barrel1Down || snap.Barrel2Down,
            _ => firstDown
        };
    }

    /// <summary>
    /// Processes a raw HID pen packet directly from ELAN2514 (WM_INPUT).
    /// Returns an immediate HidTriggerDecision when the ring should open, close, or arm/cancel a hover-hold timer.
    /// </summary>
    public HidTriggerDecision OnHidPenSnapshot(in HidPenSnapshot snap, bool isTargetContext, bool ringCurrentlyOpen)
    {
        lock (_lock)
        {
            long nowMs = snap.TimestampMs;

            if (!snap.InRange)
            {
                bool hadPress = _hidPressActive;
                bool cleanQuickReleaseOnLift =
                    hadPress &&
                    !_hidSawTipDuringPress &&
                    !ringCurrentlyOpen &&
                    isTargetContext &&
                    TriggerGesture == StylusTriggerGesture.HoverShortPress &&
                    (nowMs - _hidPressStartedMs) <= HoverShortPressMaxMs &&
                    (nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs;

                ResetHidLocked();
                _prevTargetBtnDown = false;

                if (cleanQuickReleaseOnLift)
                {
                    _lastTriggerOpenMs = nowMs;
                    return new HidTriggerDecision(HidTriggerActionKind.OpenRing, 0, $"hid_hover_short_press_lift_{TriggerButton}");
                }

                return hadPress ? new HidTriggerDecision(HidTriggerActionKind.CancelHoldTimer, 0, "out_of_range")
                                : new HidTriggerDecision(HidTriggerActionKind.None);
            }

            bool targetDown = EvaluateTargetButtonDown(in snap);
            bool rose = targetDown && !_prevTargetBtnDown;
            bool fell = !targetDown && _prevTargetBtnDown;
            _prevTargetBtnDown = targetDown;

            // If user touches screen during an active hover press, mark tip contact so normal tip+button
            // actions (right-click select/copy or back-button erasing) pass through untouched!
            if (snap.TipDown && _hidPressActive)
            {
                _hidSawTipDuringPress = true;
                if (TriggerGesture == StylusTriggerGesture.HoverHold && !_hidHoldFiredForCurrentPress)
                {
                    return new HidTriggerDecision(HidTriggerActionKind.CancelHoldTimer, 0, "tip_contact_cancelled_hold");
                }
            }

            // While ring is already open: a quick hover tap of the trigger button cleanly toggles it closed
            if (ringCurrentlyOpen)
            {
                if (rose && !snap.TipDown && (nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs)
                {
                    _hidPressActive = true;
                    _hidSawTipDuringPress = false;
                    _hidPressStartedMs = nowMs;
                }
                else if (fell && _hidPressActive)
                {
                    bool cleanTap = !_hidSawTipDuringPress && (nowMs - _hidPressStartedMs) <= HoverShortPressMaxMs;
                    _hidPressActive = false;
                    if (cleanTap && (nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs)
                    {
                        return new HidTriggerDecision(HidTriggerActionKind.ToggleCloseRing, 0, "hid_button_toggle_close");
                    }
                }
                return new HidTriggerDecision(HidTriggerActionKind.None);
            }

            if (!isTargetContext)
            {
                if (!targetDown) ResetHidLocked();
                return new HidTriggerDecision(HidTriggerActionKind.None);
            }

            // Gesture 1 (DEFAULT): Hover Short Press — click & release barrel button while hovering (Tip=0)
            if (TriggerGesture == StylusTriggerGesture.HoverShortPress)
            {
                if (rose && !snap.TipDown)
                {
                    _hidPressActive = true;
                    _hidSawTipDuringPress = false;
                    _hidPressStartedMs = nowMs;
                }
                else if (fell && _hidPressActive)
                {
                    long heldMs = nowMs - _hidPressStartedMs;
                    bool hadTip = _hidSawTipDuringPress;
                    _hidPressActive = false;
                    _hidSawTipDuringPress = false;

                    if (!hadTip && heldMs <= HoverShortPressMaxMs && (nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs)
                    {
                        _lastTriggerOpenMs = nowMs;
                        return new HidTriggerDecision(HidTriggerActionKind.OpenRing, 0, $"hid_hover_short_press_{TriggerButton}");
                    }
                }
                return new HidTriggerDecision(HidTriggerActionKind.None);
            }

            // Gesture 2: Hover Hold — hold barrel button while hovering for HoldTriggerMs (Tip=0)
            if (TriggerGesture == StylusTriggerGesture.HoverHold)
            {
                if (rose && !snap.TipDown)
                {
                    _hidPressActive = true;
                    _hidSawTipDuringPress = false;
                    _hidHoldFiredForCurrentPress = false;
                    _hidPressStartedMs = nowMs;
                    return new HidTriggerDecision(HidTriggerActionKind.ArmHoldTimer, HoldTriggerMs, "arm_hid_hover_hold");
                }
                if (fell && _hidPressActive)
                {
                    _hidPressActive = false;
                    _hidSawTipDuringPress = false;
                    _hidHoldFiredForCurrentPress = false;
                    return new HidTriggerDecision(HidTriggerActionKind.CancelHoldTimer, 0, "released_before_hold");
                }
                return new HidTriggerDecision(HidTriggerActionKind.None);
            }

            // Gesture 3: Hover Double-Tap — double-tap barrel button while hovering (Tip=0)
            if (TriggerGesture == StylusTriggerGesture.HoverDoubleTap)
            {
                if (!snap.TipDown)
                {
                    if (rose)
                    {
                        if (_hidHoverTapCount == 1 && _hidSawReleaseAfterTap1 && (nowMs - _hidFirstTapRiseMs) <= HoverDoubleTapWindowMs)
                        {
                            _hidHoverTapCount = 0;
                            _hidSawReleaseAfterTap1 = false;
                            // Also arm tip-touch fallback for double-tap-and-hold+touch compatibility
                            _isHoverArmedForTipTouch = false;
                            if ((nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs)
                            {
                                _lastTriggerOpenMs = nowMs;
                                return new HidTriggerDecision(HidTriggerActionKind.OpenRing, 0, $"hid_hover_double_tap_{TriggerButton}");
                            }
                        }
                        else
                        {
                            _hidHoverTapCount = 1;
                            _hidSawReleaseAfterTap1 = false;
                            _hidFirstTapRiseMs = nowMs;
                        }
                    }
                    else if (fell && _hidHoverTapCount == 1)
                    {
                        _hidSawReleaseAfterTap1 = true;
                    }
                }
                else
                {
                    _hidHoverTapCount = 0;
                    _hidSawReleaseAfterTap1 = false;
                }
                return new HidTriggerDecision(HidTriggerActionKind.None);
            }

            // Gesture 4: DoubleRightClick — also allow hover double-tap-and-hold + tip touch arming!
            if (TriggerGesture == StylusTriggerGesture.DoubleRightClick && !snap.TipDown)
            {
                if (rose)
                {
                    if (_hidHoverTapCount == 1 && _hidSawReleaseAfterTap1 && (nowMs - _hidFirstTapRiseMs) <= HoverDoubleTapWindowMs)
                    {
                        _hidHoverTapCount = 2;
                        _isHoverArmedForTipTouch = true;
                        _hoverArmedAtMs = nowMs;
                        _hoverReleaseGraceUntilMs = 0;
                    }
                    else
                    {
                        _hidHoverTapCount = 1;
                        _hidSawReleaseAfterTap1 = false;
                        _hidFirstTapRiseMs = nowMs;
                        _isHoverArmedForTipTouch = false;
                    }
                }
                else if (fell)
                {
                    if (_hidHoverTapCount == 1) _hidSawReleaseAfterTap1 = true;
                    else if (_isHoverArmedForTipTouch) _hoverReleaseGraceUntilMs = nowMs + 180;
                }

                if (_isHoverArmedForTipTouch &&
                    ((nowMs - _hoverArmedAtMs) > HoverArmExpiryMs || (_hoverReleaseGraceUntilMs > 0 && nowMs > _hoverReleaseGraceUntilMs)))
                {
                    ResetHidLocked();
                }
            }

            return new HidTriggerDecision(HidTriggerActionKind.None);
        }
    }

    public HidTriggerDecision OnHidHoldTimerElapsed(long nowMs, bool isTargetContext, bool ringCurrentlyOpen)
    {
        lock (_lock)
        {
            if (ringCurrentlyOpen || !isTargetContext || TriggerGesture != StylusTriggerGesture.HoverHold)
                return new HidTriggerDecision(HidTriggerActionKind.None);

            if (_hidPressActive && !_hidSawTipDuringPress && !_hidHoldFiredForCurrentPress &&
                (nowMs - _hidPressStartedMs) >= HoldTriggerMs &&
                (nowMs - _lastTriggerOpenMs) >= PostOpenDebounceMs)
            {
                _hidHoldFiredForCurrentPress = true;
                _lastTriggerOpenMs = nowMs;
                return new HidTriggerDecision(HidTriggerActionKind.OpenRing, 0, $"hid_hover_hold_{TriggerButton}");
            }

            return new HidTriggerDecision(HidTriggerActionKind.None);
        }
    }

    /// <summary>
    /// Backward-compatible helper for hover-arm tests &amp; mouse double-right-click trigger.
    /// </summary>
    public void OnHidPenReport(bool inRange, bool tipDown, bool barrelDown, long nowMs)
    {
        var snap = new HidPenSnapshot(inRange, tipDown, barrelDown, false, false, false,
            barrelDown ? [Win32.HID_USAGE_BARREL_SWITCH] : [], nowMs);
        OnHidPenSnapshot(in snap, isTargetContext: true, ringCurrentlyOpen: false);
    }

    public TriggerDecision OnRightDown(int x, int y, bool isTargetContext, long nowMs)
    {
        lock (_lock)
        {
            if ((nowMs - _lastTriggerOpenMs) < PostOpenDebounceMs)
            {
                _state = RightButtonState.SuppressingTriggerUp;
                return new TriggerDecision(TriggerDecisionKind.ConsumeOnly, x, y, 0, "post_open_debounce");
            }

            if (isTargetContext && IsHoverArmedValidLocked(nowMs))
            {
                ResetHidLocked();
                _state = RightButtonState.SuppressingTriggerUp;
                _lastTriggerOpenMs = nowMs;
                return new TriggerDecision(TriggerDecisionKind.ConsumeAndOpenRing, x, y, 0, "hover_double_tap_hold");
            }

            if (!isTargetContext)
            {
                if (_state == RightButtonState.WaitingSecondDown)
                {
                    int fx = _firstX, fy = _firstY;
                    _state = RightButtonState.Idle;
                    return new TriggerDecision(TriggerDecisionKind.ReplayPendingSingleRightClick, fx, fy, 0, "context_lost_flush");
                }
                return new TriggerDecision(TriggerDecisionKind.PassThrough, x, y);
            }

            if (_state == RightButtonState.Idle)
            {
                _firstX = x;
                _firstY = y;
                _firstDownMs = nowMs;
                _state = RightButtonState.HoldingFirstDown;
                return new TriggerDecision(TriggerDecisionKind.ConsumeAndDeferHold, x, y, HoldFlushMs, "first_down_deferred");
            }

            if (_state == RightButtonState.WaitingSecondDown)
            {
                bool withinTime = (nowMs - _firstDownMs) <= DoubleTapWindowMs;
                bool withinDist = DistanceSquared(x, y, _firstX, _firstY) <= (DoubleTapRadiusPx * DoubleTapRadiusPx);

                if (withinTime && withinDist)
                {
                    _state = RightButtonState.SuppressingTriggerUp;
                    _lastTriggerOpenMs = nowMs;
                    ResetHidLocked();
                    return new TriggerDecision(TriggerDecisionKind.ConsumeAndOpenRing, x, y, 0, "quick_double_right_tap");
                }

                int fx = _firstX, fy = _firstY;
                _state = RightButtonState.Idle;
                return new TriggerDecision(TriggerDecisionKind.ReplayPendingSingleRightClick, fx, fy, 0, "second_tap_missed");
            }

            if (_state == RightButtonState.SuppressingTriggerUp)
                return new TriggerDecision(TriggerDecisionKind.ConsumeOnly, x, y, 0, "suppressing_extra_down");

            return new TriggerDecision(TriggerDecisionKind.PassThrough, x, y);
        }
    }

    public TriggerDecision OnRightUp(int x, int y, long nowMs)
    {
        lock (_lock)
        {
            if (_state == RightButtonState.SuppressingTriggerUp)
            {
                _state = RightButtonState.Idle;
                return new TriggerDecision(TriggerDecisionKind.ConsumeOnly, x, y, 0, "suppress_trigger_up");
            }

            if (_state == RightButtonState.HoldingFirstDown)
            {
                _firstUpMs = nowMs;
                _state = RightButtonState.WaitingSecondDown;
                int remaining = Math.Clamp(SecondTapWaitMs, 80, DoubleTapWindowMs);
                return new TriggerDecision(TriggerDecisionKind.ConsumeAndDeferSecondTap, _firstX, _firstY, remaining, "await_second_tap");
            }

            return new TriggerDecision(TriggerDecisionKind.PassThrough, x, y);
        }
    }

    public TriggerDecision OnPointerMove(int x, int y, long nowMs)
    {
        lock (_lock)
        {
            if (_state == RightButtonState.HoldingFirstDown)
            {
                if (DistanceSquared(x, y, _firstX, _firstY) > (DragThresholdPx * DragThresholdPx))
                {
                    int fx = _firstX, fy = _firstY;
                    _state = RightButtonState.Idle;
                    return new TriggerDecision(TriggerDecisionKind.FlushPendingRightDown, fx, fy, 0, "right_drag_detected");
                }
            }
            else if (_state == RightButtonState.WaitingSecondDown)
            {
                if (DistanceSquared(x, y, _firstX, _firstY) > (DoubleTapRadiusPx * DoubleTapRadiusPx))
                {
                    int fx = _firstX, fy = _firstY;
                    _state = RightButtonState.Idle;
                    return new TriggerDecision(TriggerDecisionKind.ReplayPendingSingleRightClick, fx, fy, 0, "moved_away_single_click");
                }
            }

            return new TriggerDecision(TriggerDecisionKind.PassThrough, x, y);
        }
    }

    public TriggerDecision OnDeferTimerElapsed(long nowMs)
    {
        lock (_lock)
        {
            if (_state == RightButtonState.HoldingFirstDown && (nowMs - _firstDownMs) >= HoldFlushMs)
            {
                int fx = _firstX, fy = _firstY;
                _state = RightButtonState.Idle;
                return new TriggerDecision(TriggerDecisionKind.FlushPendingRightDown, fx, fy, 0, "hold_timeout_flush");
            }

            if (_state == RightButtonState.WaitingSecondDown && (nowMs - _firstUpMs) >= SecondTapWaitMs)
            {
                int fx = _firstX, fy = _firstY;
                _state = RightButtonState.Idle;
                return new TriggerDecision(TriggerDecisionKind.ReplayPendingSingleRightClick, fx, fy, 0, "single_click_timeout_replay");
            }

            return new TriggerDecision(TriggerDecisionKind.PassThrough);
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _state = RightButtonState.Idle;
            ResetHidLocked();
        }
    }

    private bool IsHoverArmedValidLocked(long nowMs)
    {
        if (!_isHoverArmedForTipTouch) return false;
        if ((nowMs - _hoverArmedAtMs) > HoverArmExpiryMs || (_hoverReleaseGraceUntilMs > 0 && nowMs > _hoverReleaseGraceUntilMs))
        {
            ResetHidLocked();
            return false;
        }
        return true;
    }

    private void ResetHidLocked()
    {
        _hidPressActive = false;
        _hidSawTipDuringPress = false;
        _hidHoldFiredForCurrentPress = false;
        _hidHoverTapCount = 0;
        _hidSawReleaseAfterTap1 = false;
        _isHoverArmedForTipTouch = false;
        _hoverArmedAtMs = 0;
        _hoverReleaseGraceUntilMs = 0;
    }

    private static int DistanceSquared(int x1, int y1, int x2, int y2)
    {
        int dx = x1 - x2;
        int dy = y1 - y2;
        return dx * dx + dy * dy;
    }
}
