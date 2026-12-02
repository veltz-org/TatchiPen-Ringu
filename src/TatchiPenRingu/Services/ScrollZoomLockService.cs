using System.IO;
using System.Windows.Threading;
using System.Xml.Linq;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Zero-Admin, Zero-Setup, Ruler-Safe Touch Lock (Scroll, Zoom &amp; Scrollbar Palm Guard) for Xournal++:
/// - Works immediately out of the box with ZERO UAC prompts, ZERO scheduled tasks, ZERO black screen,
///   and ZERO notification/sound spam.
/// - Pure native Win32 layered PT_TOUCH guards:
///     * Always-on Scrollbar Guard Strips (vertical + horizontal edges) block accidental palm/finger
///       scrollbar touches even while writing or adjusting rulers.
///     * Ruler-aware Canvas Touch Guard absorbs 1-finger pan &amp; 2-finger pinch-zoom BEFORE Xournal++
///       ever receives them (zero jump-back!), immediately passes PT_PEN writing through at &lt;0.05ms,
///       and automatically steps aside over the canvas whenever Setsquare or Compass is active so
///       2-finger ruler move/rotate/zoom work 100% natively!
/// - Conditional WH_MOUSE_LL wheel/trackpad scroll blocker (installed ONLY while Lock is ON -> 0% idle CPU).
/// </summary>
public sealed class ScrollZoomLockService : IDisposable
{
    private readonly AppSettings _settings;
    private readonly InputHookService _inputHook;
    private readonly TouchShieldWindow _touchShield;
    private readonly XournalBridgeService? _bridge;
    private bool _isLocked;
    private bool _rulerActive;
    private bool _lastFullscreen;
    private bool _scrollbarOnLeft;
    private long _lastToolbarSyncMs;
    private IntPtr _activeXournalHwnd;

    public bool IsLocked => _isLocked;
    public bool IsTouchShieldActive => _touchShield.IsShieldActive;
    public bool IsScrollbarGuardActive => _touchShield.IsScrollbarGuardActive;
    public bool IsRulerActive => _rulerActive;

    public event Action<bool>? LockStateChanged;

    public ScrollZoomLockService(AppSettings settings, InputHookService inputHook, Dispatcher dispatcher, XournalBridgeService? bridge = null)
    {
        _settings = settings;
        _inputHook = inputHook;
        _bridge = bridge;
        _touchShield = new TouchShieldWindow(dispatcher);

        _inputHook.PenInRangeChanged += inRange => _touchShield.SetPenInRange(inRange);
        _inputHook.RealMouseMovedWhileLocked += nowMs => _touchShield.NotifyRealMouseMoved(nowMs);
        _inputHook.RingVisibilityChanged += visible => _touchShield.SetRingVisible(visible);
        _inputHook.XournalToolbarClickedWhileLocked += OnXournalToolbarClickedWhileLocked;
    }

    private void OnXournalToolbarClickedWhileLocked(IntPtr xHwnd)
    {
        if (!_isLocked || _bridge is null) return;
        long now = Environment.TickCount64;
        if ((now - _lastToolbarSyncMs) < 350) return;
        _lastToolbarSyncMs = now;

        _ = Task.Run(async () =>
        {
            await Task.Delay(110).ConfigureAwait(false);
            if (_isLocked && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                await _bridge.SyncStateAsync(xHwnd).ConfigureAwait(false);
        });
    }

    public Task InitializeAsync()
    {
        _scrollbarOnLeft = ReadXournalScrollbarOnLeft();
        AppLogger.Info($"ScrollZoomLockService ready (zeroAdmin=True, pureWin32Shield=True, scrollbarOnLeft={_scrollbarOnLeft})");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Updates ruler-awareness from Xournal++'s live Lua state (Setsquare or Compass active):
    /// when a ruler is open, canvas touch passes through natively for 2-finger ruler move/rotate/zoom
    /// while side/bottom scrollbar guards remain active.
    /// </summary>
    public void UpdateXournalState(XournalState? state)
    {
        if (state is null) return;
        SetRulerActive(state.IsAnyRulerActive);
        if (_lastFullscreen != state.Fullscreen)
        {
            _lastFullscreen = state.Fullscreen;
            if (_isLocked) _touchShield.RefreshBounds();
        }
    }

    public void SetRulerActive(bool rulerActive)
    {
        if (_rulerActive == rulerActive) return;
        _rulerActive = rulerActive;
        _touchShield.SetRulerActive(rulerActive);
        AppLogger.Info($"Touch Lock ruler pass-through set to {rulerActive}");
    }

    public async Task<bool> ToggleAsync(IntPtr targetXournalHwnd = default)
    {
        await SetLockedAsync(!_isLocked, "user_toggle", targetXournalHwnd).ConfigureAwait(false);
        return _isLocked;
    }

    public Task SetLockedAsync(bool locked, string reason, IntPtr targetXournalHwnd = default)
    {
        if (_isLocked == locked)
            return Task.CompletedTask;

        _isLocked = locked;
        _inputHook.IsScrollZoomLocked = locked;

        if (locked)
        {
            _scrollbarOnLeft = ReadXournalScrollbarOnLeft();
            IntPtr xHwnd = targetXournalHwnd != IntPtr.Zero && Win32.IsXournalWindow(targetXournalHwnd)
                ? targetXournalHwnd
                : Win32.GetForegroundWindow();

            if (Win32.IsXournalWindow(xHwnd))
            {
                _activeXournalHwnd = xHwnd;
                _touchShield.SetRulerActive(_rulerActive);
                _touchShield.ActivateForWindow(xHwnd, _scrollbarOnLeft);
                if (_bridge is not null)
                    _ = Task.Run(() => _bridge.SyncStateAsync(xHwnd));
            }
        }
        else
        {
            _activeXournalHwnd = IntPtr.Zero;
            _touchShield.Deactivate();
        }

        AppLogger.Info($"Touch Lock set to {locked} (reason={reason}, rulerPassThrough={_rulerActive})");
        LockStateChanged?.Invoke(_isLocked);
        return Task.CompletedTask;
    }

    public Task OnForegroundChangedAsync(IntPtr fgHwnd)
    {
        if (!_isLocked) return Task.CompletedTask;

        if (!Win32.IsXournalWindow(fgHwnd))
        {
            _touchShield.Deactivate();
        }
        else
        {
            _activeXournalHwnd = fgHwnd;
            _touchShield.SetRulerActive(_rulerActive);
            _touchShield.ActivateForWindow(fgHwnd, _scrollbarOnLeft);
            if (_bridge is not null)
                _ = Task.Run(() => _bridge.SyncStateAsync(fgHwnd));
        }
        return Task.CompletedTask;
    }

    public void EmergencyUnlockSync(string reason)
    {
        _isLocked = false;
        _activeXournalHwnd = IntPtr.Zero;
        _inputHook.IsScrollZoomLocked = false;
        _touchShield.DeactivateSync();
        AppLogger.Info($"Touch Lock unlocked ({reason})");
        LockStateChanged?.Invoke(false);
    }

    private static bool ReadXournalScrollbarOnLeft()
    {
        try
        {
            if (!File.Exists(AppPaths.XournalSettingsFile)) return false;
            var doc = XDocument.Load(AppPaths.XournalSettingsFile);
            var prop = doc.Root?.Elements("property")
                .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), "scrollbarOnLeft", StringComparison.Ordinal));
            return string.Equals((string?)prop?.Attribute("value"), "true", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        EmergencyUnlockSync("app_exit");
        _touchShield.Dispose();
    }
}
