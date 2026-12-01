using System.Windows.Interop;
using System.Windows.Threading;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Event-driven, Zero-Admin, Zero-Snap-Back PT_TOUCH input shield for Pen Lock:
/// - Uses a native Win32 WS_EX_LAYERED HwndSource with SetLayeredWindowAttributes(LWA_ALPHA, bAlpha=1):
///   every single pixel over Xournal++'s client canvas is 100% solid to PT_TOUCH hit-testing from frame 0
///   while visually invisible (alpha 1/255) and using ZERO WPF GPU/render surfaces and ZERO polling timers!
/// - Whenever the stylus is NOT hovering (!penInRange) and no real mouse is moving, intercepts and swallows
///   ALL 1-finger scroll &amp; 2-finger pinch-zoom PT_TOUCH messages BEFORE Xournal++ ever receives them (ZERO jump-back!).
/// - The instant the stylus enters hover range (~15mm above glass), flips WS_EX_TRANSPARENT ON in &lt;0.05ms
///   so PT_PEN writing, toolbar taps, and moving/rotating Xournal++'s Setsquare &amp; Compass rulers work 100% natively!
/// </summary>
public sealed class TouchShieldWindow : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Win32.WinEventDelegate _locationEventProc;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private IntPtr _targetXournalHwnd;
    private IntPtr _locationHook;
    private bool _active;
    private bool _penInRange;
    private bool _ringVisible;
    private bool _isCurrentlyTransparent;
    private long _mousePassThroughUntilMs;
    private bool _disposed;

    public bool IsShieldActive => _active && _hwnd != IntPtr.Zero && Win32.IsWindowVisible(_hwnd);
    public bool IsPassThrough => _isCurrentlyTransparent;

    public TouchShieldWindow(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _locationEventProc = OnTargetLocationChanged;
    }

    public void ActivateForWindow(IntPtr xournalHwnd)
    {
        if (_disposed || xournalHwnd == IntPtr.Zero || !Win32.IsWindow(xournalHwnd))
            return;

        _dispatcher.BeginInvoke(() =>
        {
            if (_disposed || !Win32.IsWindow(xournalHwnd)) return;
            EnsureNativeShieldCreated();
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
            if (_locationHook != IntPtr.Zero)
            {
                Win32.UnhookWinEvent(_locationHook);
                _locationHook = IntPtr.Zero;
            }
            if (_hwnd != IntPtr.Zero && Win32.IsWindow(_hwnd))
            {
                Win32.ShowWindow(_hwnd, Win32.SW_HIDE);
            }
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

    public void SetRingVisible(bool ringVisible)
    {
        if (_ringVisible == ringVisible) return;
        _ringVisible = ringVisible;
        if (!_active || _disposed) return;
        ApplyPassThroughStateFast();
    }

    public void NotifyRealMouseMoved(long nowMs)
    {
        _mousePassThroughUntilMs = nowMs + 750;
        if (!_active || _disposed) return;
        if (!_isCurrentlyTransparent)
            ApplyPassThroughStateFast();
    }

    private void DeactivateOnUiThread()
    {
        UninstallLocationHook();
        if (_hwnd != IntPtr.Zero && Win32.IsWindow(_hwnd))
        {
            Win32.ShowWindow(_hwnd, Win32.SW_HIDE);
        }
    }

    private void EnsureNativeShieldCreated()
    {
        if (_hwndSource is not null && _hwnd != IntPtr.Zero && Win32.IsWindow(_hwnd))
            return;

        const int WS_POPUP = unchecked((int)0x80000000);
        int exStyle = Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST | Win32.WS_EX_LAYERED;

        var p = new HwndSourceParameters("TatchiPen Ringu PT_TOUCH Shield")
        {
            Width = 10,
            Height = 10,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = WS_POPUP,
            ExtendedWindowStyle = exStyle,
            UsesPerPixelOpacity = false
        };

        _hwndSource = new HwndSource(p);
        _hwnd = _hwndSource.Handle;
        _hwndSource.AddHook(WndProc);

        // Alpha=1/255 guarantees EVERY pixel is 100% solid to PT_TOUCH hit-testing while completely invisible!
        Win32.SetLayeredWindowAttributes(_hwnd, 0, 1, Win32.LWA_ALPHA);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(Win32.MA_NOACTIVATE);
        }

        if (msg == Win32.WM_NCHITTEST)
        {
            if (_penInRange || _ringVisible || Environment.TickCount64 < _mousePassThroughUntilMs)
            {
                handled = true;
                return new IntPtr(Win32.HTTRANSPARENT);
            }

            IntPtr extra = Win32.GetMessageExtraInfo();
            if (Win32.IsStrictlyPenMessageExtraInfo(extra))
            {
                handled = true;
                return new IntPtr(Win32.HTTRANSPARENT);
            }

            handled = true;
            return new IntPtr(Win32.HTCLIENT);
        }

        // Intercept & swallow ALL PT_TOUCH single-finger scroll & multi-touch pinch-zoom messages before Xournal++!
        if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN
            or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE or Win32.WM_POINTERCAPTURECHANGED)
        {
            uint pointerId = Win32.GetPointerIdFromWParam(wParam);
            if (Win32.GetPointerType(pointerId, out int pointerType) && Win32.IsStrictlyPenPointerType(pointerType))
            {
                // Stylus arrived slightly ahead of HID InRange — immediately flip transparent!
                _penInRange = true;
                ApplyPassThroughStateFast();
            }

            handled = true;
            return IntPtr.Zero;
        }

        if (msg is Win32.WM_TOUCH or Win32.WM_GESTURE or Win32.WM_MOUSEWHEEL or Win32.WM_MOUSEHWHEEL)
        {
            handled = true;
            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    private void ApplyPassThroughStateFast()
    {
        if (_hwnd == IntPtr.Zero || !Win32.IsWindow(_hwnd)) return;

        bool shouldPassThrough = !_active || _penInRange || _ringVisible || Environment.TickCount64 < _mousePassThroughUntilMs;
        int ex = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        int desired = shouldPassThrough
            ? (ex | Win32.WS_EX_TRANSPARENT)
            : (ex & ~Win32.WS_EX_TRANSPARENT);

        if (desired != ex)
        {
            Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, desired);
        }
        _isCurrentlyTransparent = shouldPassThrough;
    }

    private void SyncBoundsToTarget()
    {
        if (!_active || _hwnd == IntPtr.Zero || _targetXournalHwnd == IntPtr.Zero) return;
        if (!Win32.IsWindow(_targetXournalHwnd) || !Win32.IsWindowVisible(_targetXournalHwnd) || Win32.IsIconic(_targetXournalHwnd))
        {
            Win32.ShowWindow(_hwnd, Win32.SW_HIDE);
            return;
        }

        if (!Win32.GetClientRect(_targetXournalHwnd, out var clientRect) || clientRect.Width <= 40 || clientRect.Height <= 40)
            return;

        var topLeft = new Win32.POINT { X = 0, Y = 0 };
        if (!Win32.ClientToScreen(_targetXournalHwnd, ref topLeft))
            return;

        // Keep shield behind the radial wheel if the wheel is currently open
        uint flags = Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW;
        if (_ringVisible) flags |= Win32.SWP_NOZORDER;

        Win32.SetWindowPos(
            _hwnd,
            Win32.HWND_TOPMOST,
            topLeft.X,
            topLeft.Y,
            clientRect.Width,
            clientRect.Height,
            flags);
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
    }

    private void UninstallLocationHook()
    {
        if (_locationHook != IntPtr.Zero)
        {
            try { Win32.UnhookWinEvent(_locationHook); } catch { }
            _locationHook = IntPtr.Zero;
        }
    }

    private void OnTargetLocationChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_active || hwnd != _targetXournalHwnd || idObject != Win32.OBJID_WINDOW)
            return;
        SyncBoundsToTarget();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DeactivateSync();
        try
        {
            if (_hwndSource is not null)
            {
                if (_dispatcher.CheckAccess()) _hwndSource.Dispose();
                else _dispatcher.BeginInvoke(() => { try { _hwndSource?.Dispose(); } catch { } });
                _hwndSource = null;
                _hwnd = IntPtr.Zero;
            }
        }
        catch { }
    }
}
