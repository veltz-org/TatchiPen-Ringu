using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Event-driven, Zero-Admin, Zero-Snap-Back PT_TOUCH input shield for Pen Lock.
/// - Covers ONLY Xournal++'s client canvas area (never the titlebar, taskbar, or other apps) while Pen Lock is ON.
/// - Whenever the stylus is NOT hovering (!penInRange) and the user is not actively moving a mouse,
///   absorbs all PT_TOUCH finger scrolling and pinch-zooming BEFORE Xournal++ ever receives them (ZERO snap-back!).
/// - The instant the stylus comes within hover range (~15mm above screen), immediately flips WS_EX_TRANSPARENT ON
///   (<0.05ms) so PT_PEN writing, toolbar taps, and moving/rotating Xournal++'s Setsquare & Compass rulers
///   pass straight through at full native smoothness!
/// - Zero background polling timers: tracks Xournal++ window bounds via Win32 EVENT_OBJECT_LOCATIONCHANGE only.
/// </summary>
public sealed class TouchShieldWindow : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Win32.WinEventDelegate _locationEventProc;
    private Window? _window;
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
            EnsureWindowCreated();
            _targetXournalHwnd = xournalHwnd;
            _active = true;
            InstallLocationHook(xournalHwnd);
            SyncBoundsToTarget();
            ApplyPassThroughState();
        });
    }

    public void Deactivate()
    {
        _active = false;
        _targetXournalHwnd = IntPtr.Zero;
        if (_disposed) return;

        if (_dispatcher.CheckAccess())
        {
            DeactivateOnUiThread();
        }
        else
        {
            _dispatcher.BeginInvoke(DeactivateOnUiThread);
        }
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

        // Flip WS_EX_TRANSPARENT immediately (thread-safe Win32 call for sub-millisecond stylus handoff!)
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
        {
            ApplyPassThroughStateFast();
        }
    }

    private void DeactivateOnUiThread()
    {
        UninstallLocationHook();
        if (_hwnd != IntPtr.Zero && Win32.IsWindow(_hwnd))
        {
            Win32.ShowWindow(_hwnd, Win32.SW_HIDE);
        }
    }

    private void EnsureWindowCreated()
    {
        if (_window is not null) return;

        _window = new Window
        {
            Title = "TatchiPen Ringu Touch Guard",
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), // Alpha=1 intercepts PT_TOUCH while 100% visually invisible
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            Width = 10,
            Height = 10,
            Left = -32000,
            Top = -32000
        };

        var helper = new WindowInteropHelper(_window);
        _hwnd = helper.EnsureHandle();

        int ex = Win32.GetWindowLong(_hwnd, Win32.GWL_EXSTYLE);
        ex |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST | Win32.WS_EX_LAYERED;
        Win32.SetWindowLong(_hwnd, Win32.GWL_EXSTYLE, ex);

        var src = HwndSource.FromHwnd(_hwnd);
        src?.AddHook(WndProc);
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
            // Extra safety: if pen is in range, ring is open, or extra info is explicitly pen/real mouse -> pass straight through!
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

        // Silently swallow PT_TOUCH finger touches and gestures before they ever reach Xournal++!
        if (msg is Win32.WM_POINTERENTER or Win32.WM_POINTERUPDATE or Win32.WM_POINTERDOWN
            or Win32.WM_POINTERUP or Win32.WM_POINTERLEAVE or Win32.WM_POINTERCAPTURECHANGED)
        {
            uint pointerId = Win32.GetPointerIdFromWParam(wParam);
            if (Win32.GetPointerType(pointerId, out int pointerType) && Win32.IsStrictlyPenPointerType(pointerType))
            {
                // Stylus arrived before HID InRange flipped — immediately go transparent!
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

    private void ApplyPassThroughState()
    {
        if (_hwnd == IntPtr.Zero || !Win32.IsWindow(_hwnd)) return;
        if (!_active)
        {
            Win32.ShowWindow(_hwnd, Win32.SW_HIDE);
            return;
        }

        ApplyPassThroughStateFast();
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

        Win32.SetWindowPos(
            _hwnd,
            Win32.HWND_TOPMOST,
            topLeft.X,
            topLeft.Y,
            clientRect.Width,
            clientRect.Height,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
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
            if (_window is not null)
            {
                if (_dispatcher.CheckAccess()) _window.Close();
                else _dispatcher.BeginInvoke(() => { try { _window?.Close(); } catch { } });
                _window = null;
            }
        }
        catch { }
    }
}
