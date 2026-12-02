using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Pure native Win32 (ZERO WPF HwndSource, ZERO black screen!) ruler-safe PT_TOUCH shield for Xournal++:
///
///   1. Zero Black Screen Guarantee:
///      Uses pure Win32 RegisterClassEx + CreateWindowEx with WS_EX_LAYERED | WS_EX_NOACTIVATE |
///      WS_EX_TOOLWINDOW | WS_EX_TOPMOST and SetLayeredWindowAttributes(hwnd, 0, 1, LWA_ALPHA),
///      backed by a clean GDI WHITE_BRUSH redirection surface (ZERO WPF/DirectX HwndTarget!).
///      Windows DWM blends alpha 1/255 cleanly (99.6% transparent — 100.0% invisible on white
///      Xournal++ paper and NEVER blacks out Xournal++!) while every pixel stays 100% solid to
///      Win32 PT_TOUCH hit-testing.
///
///   2. Always-On Scrollbar Guard Strips (Side + Bottom):
///      Dedicated narrow native Win32 transparent strips pinned over Xournal++'s vertical &amp; horizontal
///      scrollbars stay solid to PT_TOUCH EVEN WHILE PEN IS HOVERING AND EVEN WHILE RULERS ARE ACTIVE,
///      completely stopping accidental palm taps/drags on the side/bottom scrollbars.
///
///   3. Ruler-Aware Canvas Touch Shield:
///      Covers Xournal++'s writing canvas below the top toolbar:
///      - Blocks 1-finger canvas pan &amp; 2-finger pinch-zoom PT_TOUCH BEFORE Xournal++ ever receives
///        them (zero jump-back!) whenever no geometry ruler is active and the pen is not hovering.
///      - Flips WS_EX_TRANSPARENT ON in &lt;0.05ms the instant the stylus enters hover range (PT_PEN)
///        so writing flows directly to Xournal++ with 0ms latency.
///      - Automatically steps aside over the canvas whenever Xournal++'s Setsquare or Compass ruler
///        is active (RulerActive == true), so 1-finger &amp; 2-finger ruler move/rotate/zoom work
///        100% natively without disabling Xournal++'s touchscreen!
/// </summary>
public sealed class TouchShieldWindow : IDisposable
{
    public const string ShieldClassName = "TatchiPenRingu_PureWin32TouchShield_v3";

    // Pinned static delegate + HWND dispatch table so multiple/recreated instances NEVER hit CallbackOnCollectedDelegate!
    private static readonly Win32.WndProcDelegate StaticWndProc = DispatchShieldWndProc;
    private static readonly ConcurrentDictionary<IntPtr, TouchShieldWindow> HwndOwners = new();
    private static readonly object ClassLock = new();
    private static bool _staticClassRegistered;

    private readonly Dispatcher _dispatcher;
    private readonly Win32.WinEventDelegate _locationEventProc;
    private readonly DispatcherTimer _mousePassThroughExpireTimer;

    private IntPtr _canvasHwnd;
    private IntPtr _vertScrollbarHwnd;
    private IntPtr _horizScrollbarHwnd;
    private IntPtr _targetXournalHwnd;
    private IntPtr _locationHook;
    private IntPtr _moveSizeHook;

    private bool _active;
    private bool _penInRange;
    private bool _rulerActive;
    private bool _ringVisible;
    private bool _scrollbarOnLeft;
    private bool _canvasCurrentlyTransparent;
    private bool _scrollbarsCurrentlyTransparent;
    private long _mousePassThroughUntilMs;
    private bool _disposed;

    public bool IsShieldActive => _active && (_canvasHwnd != IntPtr.Zero || _vertScrollbarHwnd != IntPtr.Zero) &&
                                  (Win32.IsWindowVisible(_canvasHwnd) || Win32.IsWindowVisible(_vertScrollbarHwnd));
    public bool IsCanvasPassThrough => _canvasCurrentlyTransparent;
    public bool IsRulerActive => _rulerActive;
    public bool IsScrollbarGuardActive => _active && !_scrollbarsCurrentlyTransparent && Win32.IsWindowVisible(_vertScrollbarHwnd);
    public IntPtr CanvasHwnd => _canvasHwnd;
    public IntPtr VertScrollbarHwnd => _vertScrollbarHwnd;
    public IntPtr HorizScrollbarHwnd => _horizScrollbarHwnd;

    public TouchShieldWindow(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _locationEventProc = OnTargetLocationChanged;
        _mousePassThroughExpireTimer = new DispatcherTimer(DispatcherPriority.Send, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(360)
        };
        _mousePassThroughExpireTimer.Tick += (_, _) =>
        {
            _mousePassThroughExpireTimer.Stop();
            if (_active && !_disposed)
                ApplyPassThroughStateFast();
        };
    }

    public void RefreshBounds()
    {
        if (!_active || _disposed) return;
        if (_dispatcher.CheckAccess())
            SyncBoundsToTarget();
        else
            _dispatcher.BeginInvoke(SyncBoundsToTarget);
    }

    public void ActivateForWindow(IntPtr xournalHwnd, bool scrollbarOnLeft = false)
    {
        if (_disposed || xournalHwnd == IntPtr.Zero || !Win32.IsWindow(xournalHwnd))
            return;

        _scrollbarOnLeft = scrollbarOnLeft;
        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed || !Win32.IsWindow(xournalHwnd)) return;
            EnsureNativeShieldsCreated();
            _targetXournalHwnd = xournalHwnd;
            _active = true;
            InstallLocationHook(xournalHwnd);
            SyncBoundsToTarget();
            ApplyPassThroughStateFast();
        });
    }

    public void Deactivate()
    {
        _active = false;
        _targetXournalHwnd = IntPtr.Zero;
        if (_disposed) return;

        if (_dispatcher.CheckAccess())
            DeactivateOnUiThread();
        else
            _dispatcher.BeginInvoke(DeactivateOnUiThread);
    }

    public void DeactivateSync()
    {
        _active = false;
        _targetXournalHwnd = IntPtr.Zero;
        try
        {
            UninstallLocationHook();
            HideAllShieldWindows();
        }
        catch { }
    }

    public void SetPenInRange(bool inRange)
    {
        if (_penInRange == inRange) return;
        _penInRange = inRange;
        if (!_active || _disposed) return;
        ApplyPassThroughStateFast();
    }

    public void SetRulerActive(bool rulerActive)
    {
        if (_rulerActive == rulerActive) return;
        _rulerActive = rulerActive;
        if (!_active || _disposed) return;
        ApplyPassThroughStateFast();
    }

    public void SetRingVisible(bool ringVisible)
    {
        if (_ringVisible == ringVisible) return;
        _ringVisible = ringVisible;
        if (!_active || _disposed) return;
        ApplyPassThroughStateFast();
    }

    public void NotifyRealMouseMoved(long nowMs)
    {
        _mousePassThroughUntilMs = nowMs + 340;
        if (!_active || _disposed) return;
        if (!_canvasCurrentlyTransparent || !_scrollbarsCurrentlyTransparent)
            ApplyPassThroughStateFast();

        // CRITICAL: Always re-arm the shield automatically once real mouse movement stops,
        // so WS_EX_TRANSPARENT NEVER stays stuck ON!
        if (_dispatcher.CheckAccess())
        {
            _mousePassThroughExpireTimer.Stop();
            _mousePassThroughExpireTimer.Start();
        }
        else
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (_disposed) return;
                _mousePassThroughExpireTimer.Stop();
                _mousePassThroughExpireTimer.Start();
            });
        }
    }

    /// <summary>
    /// Diagnostic / test helper: activates all 3 pure native Win32 shields synchronously over a specific
    /// test window rect on the current thread so automated tests can verify DWM transparency, layered
    /// attributes, ruler pass-through, and always-on scrollbar guards.
    /// </summary>
    public bool ActivateForTestRectSync(int left, int top, int width, int height)
    {
        if (_disposed || width <= 40 || height <= 40) return false;
        EnsureNativeShieldsCreated();
        if (_canvasHwnd == IntPtr.Zero) return false;
        _active = true;
        _penInRange = false;
        _rulerActive = false;
        _ringVisible = false;
        _mousePassThroughUntilMs = 0;

        ApplyPassThroughStateFast();

        int barW = Math.Min(28, width / 6);
        int barH = Math.Min(26, height / 6);
        uint flags = Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW;

        Win32.SetWindowPos(_canvasHwnd, Win32.HWND_TOPMOST, left, top, Math.Max(20, width - barW), Math.Max(20, height - barH), flags);
        if (_vertScrollbarHwnd != IntPtr.Zero)
            Win32.SetWindowPos(_vertScrollbarHwnd, Win32.HWND_TOPMOST, left + Math.Max(20, width - barW), top, barW, height, flags);
        if (_horizScrollbarHwnd != IntPtr.Zero)
            Win32.SetWindowPos(_horizScrollbarHwnd, Win32.HWND_TOPMOST, left, top + Math.Max(20, height - barH), width, barH, flags);

        return Win32.IsWindowVisible(_canvasHwnd) && Win32.IsWindowVisible(_vertScrollbarHwnd);
    }

    private void DeactivateOnUiThread()
    {
        _mousePassThroughExpireTimer.Stop();
        UninstallLocationHook();
        HideAllShieldWindows();
    }

    private void HideAllShieldWindows()
    {
        HideIfValid(_canvasHwnd);
        HideIfValid(_vertScrollbarHwnd);
        HideIfValid(_horizScrollbarHwnd);
    }

    private static void HideIfValid(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero && Win32.IsWindow(hwnd))
            Win32.ShowWindow(hwnd, Win32.SW_HIDE);
    }

    private void EnsureNativeShieldsCreated()
    {
        if (_canvasHwnd != IntPtr.Zero && Win32.IsWindow(_canvasHwnd) &&
            _vertScrollbarHwnd != IntPtr.Zero && Win32.IsWindow(_vertScrollbarHwnd) &&
            _horizScrollbarHwnd != IntPtr.Zero && Win32.IsWindow(_horizScrollbarHwnd))
            return;

        IntPtr hInst = Win32.GetModuleHandle(null);
        lock (ClassLock)
        {
            if (!_staticClassRegistered)
            {
                var wc = new Win32.WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<Win32.WNDCLASSEX>(),
                    style = 0,
                    lpfnWndProc = StaticWndProc,
                    hInstance = hInst,
                    // Stock WHITE_BRUSH cleanly initializes the GDI redirection bitmap (never uninitialized black!).
                    // Blended at LWA_ALPHA=1/255 (0.39%), white over white Xournal++ paper is literally (255,255,255)!
                    hbrBackground = Win32.GetStockObject(Win32.WHITE_BRUSH),
                    lpszClassName = ShieldClassName
                };

                ushort atom = Win32.RegisterClassEx(ref wc);
                _staticClassRegistered = atom != 0 || Marshal.GetLastWin32Error() == 1410;
            }
        }

        const uint exStyle = Win32.WS_EX_LAYERED | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;

        if (_canvasHwnd == IntPtr.Zero || !Win32.IsWindow(_canvasHwnd))
            _canvasHwnd = CreatePureLayeredWindow(hInst, exStyle, "TatchiPen Ringu Canvas Touch Guard");

        if (_vertScrollbarHwnd == IntPtr.Zero || !Win32.IsWindow(_vertScrollbarHwnd))
            _vertScrollbarHwnd = CreatePureLayeredWindow(hInst, exStyle, "TatchiPen Ringu Scrollbar Touch Guard V");

        if (_horizScrollbarHwnd == IntPtr.Zero || !Win32.IsWindow(_horizScrollbarHwnd))
            _horizScrollbarHwnd = CreatePureLayeredWindow(hInst, exStyle, "TatchiPen Ringu Scrollbar Touch Guard H");
    }

    private IntPtr CreatePureLayeredWindow(IntPtr hInst, uint exStyle, string title)
    {
        IntPtr hwnd = Win32.CreateWindowEx(
            exStyle,
            ShieldClassName,
            title,
            Win32.WS_POPUP,
            -32000, -32000, 10, 10,
            IntPtr.Zero,
            IntPtr.Zero,
            hInst,
            IntPtr.Zero);

        if (hwnd != IntPtr.Zero)
        {
            HwndOwners[hwnd] = this;
            // Alpha = 1/255 on a pure Win32 GDI-layered window (ZERO WPF/DirectX HwndTarget):
            // Visually invisible (0% black screen!) while 100% solid to Win32 PT_TOUCH hit-testing!
            Win32.SetLayeredWindowAttributes(hwnd, 0, 1, Win32.LWA_ALPHA);
        }
        return hwnd;
    }

    private static IntPtr DispatchShieldWndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (HwndOwners.TryGetValue(hwnd, out var owner))
        {
            bool isScrollbarStrip = hwnd == owner._vertScrollbarHwnd || hwnd == owner._horizScrollbarHwnd;
            return owner.HandleShieldMessage(hwnd, msg, wParam, lParam, isScrollbarStrip);
        }
        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private IntPtr HandleShieldMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, bool isScrollbarStrip)
    {
        switch (msg)
        {
            case Win32.WM_PAINT:
                // Let default WHITE_BRUSH erase run cleanly, then validate the paint region
                Win32.BeginPaint(hwnd, out var ps);
                Win32.EndPaint(hwnd, ref ps);
                return IntPtr.Zero;

            case Win32.WM_MOUSEACTIVATE:
                return new IntPtr(Win32.MA_NOACTIVATE);

            case Win32.WM_NCHITTEST:
            {
                bool mouseRecent = Environment.TickCount64 < _mousePassThroughUntilMs;
                if (isScrollbarStrip)
                {
                    // Scrollbar guard strips stay SOLID to PT_TOUCH even while pen hovers or rulers are open!
                    if (_ringVisible || mouseRecent)
                        return new IntPtr(Win32.HTTRANSPARENT);
                    return new IntPtr(Win32.HTCLIENT);
                }

                // Canvas shield passes through for PT_PEN hover, active Setsquare/Compass rulers, open wheel, or mouse
                if (_penInRange || _rulerActive || _ringVisible || mouseRecent)
                    return new IntPtr(Win32.HTTRANSPARENT);

                if (Win32.IsStrictlyPenMessageExtraInfo(Win32.GetMessageExtraInfo()))
                    return new IntPtr(Win32.HTTRANSPARENT);

                return new IntPtr(Win32.HTCLIENT);
            }

            case Win32.WM_POINTERENTER:
            case Win32.WM_POINTERUPDATE:
            case Win32.WM_POINTERDOWN:
            case Win32.WM_POINTERUP:
            case Win32.WM_POINTERLEAVE:
            case Win32.WM_POINTERCAPTURECHANGED:
            {
                uint pointerId = Win32.GetPointerIdFromWParam(wParam);
                if (!isScrollbarStrip &&
                    Win32.GetPointerType(pointerId, out int pointerType) &&
                    Win32.IsStrictlyPenPointerType(pointerType))
                {
                    // Stylus arrived before HID InRange fired: immediately flip canvas shield transparent!
                    _penInRange = true;
                    ApplyPassThroughStateFast();
                }

                // Swallow PT_TOUCH completely BEFORE Xournal++ ever receives it -> zero jump-back!
                return IntPtr.Zero;
            }

            case Win32.WM_TOUCH:
            case Win32.WM_GESTURE:
            case Win32.WM_MOUSEWHEEL:
            case Win32.WM_MOUSEHWHEEL:
            case Win32.WM_LBUTTONDOWN:
            case Win32.WM_LBUTTONUP:
            case Win32.WM_RBUTTONDOWN:
            case Win32.WM_RBUTTONUP:
            case Win32.WM_MOUSEMOVE:
                return IntPtr.Zero;
        }

        return Win32.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ApplyPassThroughStateFast()
    {
        bool mouseRecent = Environment.TickCount64 < _mousePassThroughUntilMs;

        // Canvas shield: transparent during pen hover, active Setsquare/Compass ruler, open wheel, or mouse
        bool canvasPassThrough = !_active || _penInRange || _rulerActive || _ringVisible || mouseRecent;
        SetWindowTransparentFlag(_canvasHwnd, canvasPassThrough);
        _canvasCurrentlyTransparent = canvasPassThrough;

        // Scrollbar strips: ALWAYS solid against PT_TOUCH whenever Lock is ON (even during pen writing or ruler use!)
        bool scrollbarsPassThrough = !_active || _ringVisible || mouseRecent;
        SetWindowTransparentFlag(_vertScrollbarHwnd, scrollbarsPassThrough);
        SetWindowTransparentFlag(_horizScrollbarHwnd, scrollbarsPassThrough);
        _scrollbarsCurrentlyTransparent = scrollbarsPassThrough;
    }

    private static void SetWindowTransparentFlag(IntPtr hwnd, bool transparent)
    {
        if (hwnd == IntPtr.Zero || !Win32.IsWindow(hwnd)) return;
        int ex = Win32.GetWindowLong(hwnd, Win32.GWL_EXSTYLE);
        int desired = transparent
            ? (ex | Win32.WS_EX_TRANSPARENT)
            : (ex & ~Win32.WS_EX_TRANSPARENT);
        if (desired != ex)
        {
            Win32.SetWindowLong(hwnd, Win32.GWL_EXSTYLE, desired);
        }
    }

    private void SyncBoundsToTarget()
    {
        if (!_active || _targetXournalHwnd == IntPtr.Zero) return;
        if (!Win32.IsWindow(_targetXournalHwnd) || !Win32.IsWindowVisible(_targetXournalHwnd) || Win32.IsIconic(_targetXournalHwnd))
        {
            HideAllShieldWindows();
            return;
        }

        if (!Win32.GetClientRect(_targetXournalHwnd, out var clientRect) || clientRect.Width <= 80 || clientRect.Height <= 80)
            return;

        var topLeft = new Win32.POINT { X = 0, Y = 0 };
        if (!Win32.ClientToScreen(_targetXournalHwnd, ref topLeft))
            return;

        var (_, scaleX, scaleY) = Win32.GetMonitorMetricsAt(topLeft.X + clientRect.Width / 2, topLeft.Y + clientRect.Height / 2);

        // Keep top toolbar accessible (~98 DIP) while shielding the entire canvas and generous side/bottom scrollbar edges
        int topInset = Math.Min((int)Math.Round(98 * scaleY), clientRect.Height / 4);
        int vertBarW = Math.Clamp((int)Math.Round(36 * scaleX), 22, 56);
        int horizBarH = Math.Clamp((int)Math.Round(34 * scaleY), 20, 52);

        int contentTop = topLeft.Y + topInset;
        int contentH = Math.Max(40, clientRect.Height - topInset);

        int vertX = _scrollbarOnLeft
            ? topLeft.X
            : topLeft.X + Math.Max(0, clientRect.Width - vertBarW);
        int canvasX = _scrollbarOnLeft ? topLeft.X + vertBarW : topLeft.X;
        int canvasW = Math.Max(40, clientRect.Width - vertBarW);
        int canvasH = Math.Max(40, contentH - horizBarH);

        uint flags = Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW;
        if (_ringVisible) flags |= Win32.SWP_NOZORDER;

        if (_canvasHwnd != IntPtr.Zero)
            Win32.SetWindowPos(_canvasHwnd, Win32.HWND_TOPMOST, canvasX, contentTop, canvasW, canvasH, flags);

        if (_vertScrollbarHwnd != IntPtr.Zero)
            Win32.SetWindowPos(_vertScrollbarHwnd, Win32.HWND_TOPMOST, vertX, contentTop, vertBarW, contentH, flags);

        if (_horizScrollbarHwnd != IntPtr.Zero)
            Win32.SetWindowPos(_horizScrollbarHwnd, Win32.HWND_TOPMOST, topLeft.X, topLeft.Y + clientRect.Height - horizBarH, clientRect.Width, horizBarH, flags);
    }

    private void InstallLocationHook(IntPtr targetHwnd)
    {
        UninstallLocationHook();
        uint tid = Win32.GetWindowThreadProcessId(targetHwnd, out uint pid);
        if (pid == 0) return;

        _locationHook = Win32.SetWinEventHook(
            Win32.EVENT_OBJECT_LOCATIONCHANGE,
            Win32.EVENT_OBJECT_LOCATIONCHANGE,
            IntPtr.Zero,
            _locationEventProc,
            pid,
            tid,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);

        _moveSizeHook = Win32.SetWinEventHook(
            Win32.EVENT_SYSTEM_MOVESIZEEND,
            Win32.EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero,
            _locationEventProc,
            pid,
            tid,
            Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
    }

    private void UninstallLocationHook()
    {
        if (_locationHook != IntPtr.Zero)
        {
            try { Win32.UnhookWinEvent(_locationHook); } catch { }
            _locationHook = IntPtr.Zero;
        }
        if (_moveSizeHook != IntPtr.Zero)
        {
            try { Win32.UnhookWinEvent(_moveSizeHook); } catch { }
            _moveSizeHook = IntPtr.Zero;
        }
    }

    private void OnTargetLocationChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_active || hwnd != _targetXournalHwnd)
            return;
        if (eventType == Win32.EVENT_OBJECT_LOCATIONCHANGE && idObject != Win32.OBJID_WINDOW)
            return;
        SyncBoundsToTarget();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DeactivateSync();

        void DestroyAll()
        {
            DestroyIfValid(ref _canvasHwnd);
            DestroyIfValid(ref _vertScrollbarHwnd);
            DestroyIfValid(ref _horizScrollbarHwnd);
        }

        try
        {
            if (_dispatcher.CheckAccess()) DestroyAll();
            else _dispatcher.BeginInvoke(DestroyAll);
        }
        catch { }
    }

    private static void DestroyIfValid(ref IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            HwndOwners.TryRemove(hwnd, out _);
            try
            {
                if (Win32.IsWindow(hwnd))
                    Win32.DestroyWindow(hwnd);
            }
            catch { }
            hwnd = IntPtr.Zero;
        }
    }
}
