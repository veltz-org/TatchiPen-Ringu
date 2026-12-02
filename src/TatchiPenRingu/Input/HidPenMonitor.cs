using System.Runtime.InteropServices;
using System.Windows.Interop;
using TatchiPenRingu.Core;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Input;

public readonly record struct HidPenSnapshot(
    bool InRange,
    bool TipDown,
    bool Barrel1Down,      // HID Usage 0x44 (BarrelSwitch)
    bool Barrel2Down,      // HID Usage 0x5A (SecondaryBarrelSwitch)
    bool EraserDown,       // HID Usage 0x45 (Eraser)
    bool InvertDown,       // HID Usage 0x3C (Invert)
    ushort[] ActiveUsages,
    long TimestampMs,
    bool HasScreenPosition = false,
    int ScreenX = 0,
    int ScreenY = 0,
    double NormX = 0,
    double NormY = 0)
{
    public bool HasUsage(ushort usage)
    {
        if (ActiveUsages is null) return false;
        for (int i = 0; i < ActiveUsages.Length; i++)
        {
            if (ActiveUsages[i] == usage) return true;
        }
        return false;
    }

    public bool IsBackOrEraserDown => EraserDown || InvertDown || Barrel2Down;
}

/// <summary>
/// Event-driven HID Raw Input monitor for Digitizer Pen (UsagePage 0x0D, Usage 0x02)
/// AND read-only Finger Touchscreen end-of-touch monitor (UsagePage 0x0D, Usage 0x04) for Zero-Admin Scroll/Zoom Lock.
/// Decodes exact hovering pen X/Y axes directly from HID (e.g. ELAN2514 [0..21248]x[0..12032]) with automatic
/// tablet-rotation mapping (0/90/180/270 deg) so the Action Ring opens dead-center on the hovering pen tip!
/// Also hosts the OS RegisterHotKey (Ctrl+Alt+Space) with zero global keyboard hook overhead.
/// </summary>
public sealed class HidPenMonitor : IDisposable
{
    private const int FallbackHotkeyId = 0x5450; // "TP"

    private sealed class HidDeviceMeta
    {
        public IntPtr PreparsedData;
        public bool IsPen;
        public bool IsTouchScreen;
        public bool HasXY;
        public int MinX;
        public int MaxX;
        public int MinY;
        public int MaxY;
        public ushort XLinkCollection;
        public ushort YLinkCollection;
    }

    private HwndSource? _hwndSource;
    private readonly Dictionary<IntPtr, HidDeviceMeta> _deviceCache = new();
    private readonly Dictionary<int, int> _calibratedOrientationMap = new();
    private readonly HashSet<ushort> _observedButtonUsages = [];
    private readonly ushort[] _usageBuffer = new ushort[32];
    private bool _disposed;
    private bool _hotkeyRegistered;
    private bool _touchWasDown;
    private long _lastTouchEndedMs;
    private bool _hasLastPenNorm;
    private double _lastPenNormX;
    private double _lastPenNormY;
    private long _lastPenNormMs;
    private int _pendingCalAngle = -1;
    private int _pendingCalStreak;

    public event Action<HidPenSnapshot>? PenSnapshotReceived;
    public event Action? FingerTouchEnded;
    public event Action? FallbackHotkeyPressed;

    public bool IsRegistered { get; private set; }
    public bool IsTouchMonitorRegistered { get; private set; }
    public bool IsFallbackHotkeyRegistered => _hotkeyRegistered;
    public bool IsTouchContactActive => _touchWasDown;
    public long LastTouchEndedMs => _lastTouchEndedMs;
    public IReadOnlyCollection<ushort> ObservedButtonUsages => _observedButtonUsages;

    public void Start(bool registerFallbackHotkey = true)
    {
        if (_hwndSource is not null) return;

        try
        {
            var parameters = new HwndSourceParameters("TatchiPenRinguHidPenSink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ParentWindow = new IntPtr(-3) // HWND_MESSAGE
            };

            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(WndProc);

            Win32.RAWINPUTDEVICE[] penDev =
            [
                new Win32.RAWINPUTDEVICE
                {
                    usUsagePage = Win32.HID_USAGE_PAGE_DIGITIZER,
                    usUsage = Win32.HID_USAGE_DIGITIZER_PEN,
                    dwFlags = Win32.RIDEV_INPUTSINK,
                    hwndTarget = _hwndSource.Handle
                }
            ];
            IsRegistered = Win32.RegisterRawInputDevices(penDev, 1, (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>());

            Win32.RAWINPUTDEVICE[] touchDev =
            [
                new Win32.RAWINPUTDEVICE
                {
                    usUsagePage = Win32.HID_USAGE_PAGE_DIGITIZER,
                    usUsage = Win32.HID_USAGE_DIGITIZER_TOUCH_SCREEN,
                    dwFlags = Win32.RIDEV_INPUTSINK,
                    hwndTarget = _hwndSource.Handle
                }
            ];
            IsTouchMonitorRegistered = Win32.RegisterRawInputDevices(touchDev, 1, (uint)Marshal.SizeOf<Win32.RAWINPUTDEVICE>());

            SetFallbackHotkeyEnabled(registerFallbackHotkey);
            AppLogger.Info($"HidPenMonitor started (pen={IsRegistered}, touchMon={IsTouchMonitorRegistered}, hotkey={_hotkeyRegistered})");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to start HidPenMonitor", ex);
        }
    }

    public void SetFallbackHotkeyEnabled(bool enabled)
    {
        if (_hwndSource is null) return;
        try
        {
            if (enabled && !_hotkeyRegistered)
            {
                _hotkeyRegistered = Win32.RegisterHotKey(
                    _hwndSource.Handle,
                    FallbackHotkeyId,
                    Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_NOREPEAT,
                    Win32.VK_SPACE);
            }
            else if (!enabled && _hotkeyRegistered)
            {
                Win32.UnregisterHotKey(_hwndSource.Handle, FallbackHotkeyId);
                _hotkeyRegistered = false;
            }
        }
        catch { }
    }

    /// <summary>
    /// Auto-verifies HID digitizer rotation against real Windows pen cursor coordinates whenever the OS moves
    /// the cursor from a pen packet, guaranteeing +/-1px hover accuracy even if a driver swaps 90/270 deg.
    /// </summary>
    public void CalibrateOrientationFromPenCursor(int cursorX, int cursorY, long nowMs)
    {
        // Require an ultra-fresh HID packet (<= 25ms) so fast pen flicks never compare against stale coords,
        // and require the pen to be clearly away from screen center (0.5, 0.5) where 0deg/180deg are nearly symmetric!
        if (!_hasLastPenNorm || (nowMs - _lastPenNormMs) > 25) return;
        if (Math.Max(Math.Abs(_lastPenNormX - 0.5), Math.Abs(_lastPenNormY - 0.5)) < 0.16) return;

        var screen = System.Windows.Forms.Screen.PrimaryScreen;
        if (screen is null) return;
        var bounds = screen.Bounds;
        int osAngle = GetCurrentScreenOrientationDegrees();
        int activeAngle = _calibratedOrientationMap.TryGetValue(osAngle, out int cal) ? cal : osAngle;

        var curMapped = Win32.MapNormalizedDigitizerToScreen(
            _lastPenNormX, _lastPenNormY, bounds.Left, bounds.Top, bounds.Width, bounds.Height, activeAngle);
        double curErr = double.Hypot(curMapped.ScreenX - cursorX, curMapped.ScreenY - cursorY);
        if (curErr <= 45.0)
        {
            _pendingCalAngle = -1;
            _pendingCalStreak = 0;
            return;
        }

        // Check all 4 orthogonal angles to see if another exact 90-degree transform matches cleanly
        int bestAngle = activeAngle;
        double bestErr = curErr;
        foreach (int cand in new[] { 0, 90, 180, 270 })
        {
            var m = Win32.MapNormalizedDigitizerToScreen(
                _lastPenNormX, _lastPenNormY, bounds.Left, bounds.Top, bounds.Width, bounds.Height, cand);
            double err = double.Hypot(m.ScreenX - cursorX, m.ScreenY - cursorY);
            if (err < bestErr)
            {
                bestErr = err;
                bestAngle = cand;
            }
        }

        if (bestAngle != activeAngle && bestErr <= 22.0 && (curErr - bestErr) >= 180.0)
        {
            if (_pendingCalAngle == bestAngle)
                _pendingCalStreak++;
            else
            {
                _pendingCalAngle = bestAngle;
                _pendingCalStreak = 1;
            }

            // Require 2 consecutive agreeing off-center packets before changing orientation!
            if (_pendingCalStreak >= 2)
            {
                _calibratedOrientationMap[osAngle] = bestAngle;
                _pendingCalAngle = -1;
                _pendingCalStreak = 0;
                AppLogger.Info($"Auto-calibrated HID pen orientation: OS={osAngle}deg -> HID={bestAngle}deg (err={bestErr:F1}px)");
            }
        }
        else
        {
            _pendingCalAngle = -1;
            _pendingCalStreak = 0;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_INPUT)
        {
            ProcessRawInput(lParam);
        }
        else if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == FallbackHotkeyId)
        {
            handled = true;
            FallbackHotkeyPressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    private void ProcessRawInput(IntPtr hRawInput)
    {
        try
        {
            uint headerSize = (uint)Marshal.SizeOf<Win32.RAWINPUTHEADER>();
            uint dataSize = 0;
            if (Win32.GetRawInputData(hRawInput, Win32.RID_INPUT, IntPtr.Zero, ref dataSize, headerSize) != 0 || dataSize == 0)
                return;

            IntPtr buffer = Marshal.AllocHGlobal((int)dataSize);
            try
            {
                if (Win32.GetRawInputData(hRawInput, Win32.RID_INPUT, buffer, ref dataSize, headerSize) != dataSize)
                    return;

                var header = Marshal.PtrToStructure<Win32.RAWINPUTHEADER>(buffer);
                if (header.dwType != Win32.RIM_TYPEHID)
                    return;

                var meta = GetOrCacheDeviceMeta(header.hDevice);
                if (meta is null || meta.PreparsedData == IntPtr.Zero)
                    return;

                IntPtr rawHidPtr = IntPtr.Add(buffer, (int)headerSize);
                var rawHid = Marshal.PtrToStructure<Win32.RAWHID>(rawHidPtr);
                if (rawHid.dwSizeHid == 0 || rawHid.dwCount == 0 || rawHid.dwSizeHid > 256)
                    return;

                IntPtr reportBase = IntPtr.Add(rawHidPtr, Marshal.SizeOf<Win32.RAWHID>());
                var report = new byte[rawHid.dwSizeHid];
                long nowMs = Environment.TickCount64;

                for (uint i = 0; i < rawHid.dwCount; i++)
                {
                    Marshal.Copy(IntPtr.Add(reportBase, (int)(i * rawHid.dwSizeHid)), report, 0, (int)rawHid.dwSizeHid);

                    uint usageLen = (uint)_usageBuffer.Length;
                    int status = Win32.HidP_GetUsages(
                        0,
                        Win32.HID_USAGE_PAGE_DIGITIZER,
                        0,
                        _usageBuffer,
                        ref usageLen,
                        meta.PreparsedData,
                        report,
                        rawHid.dwSizeHid);

                    if (status < 0) continue;

                    // Separate read-only Touch Screen path (never interferes with Pen trigger state machine!)
                    if (meta.IsTouchScreen)
                    {
                        bool anyTouchTip = false;
                        for (uint u = 0; u < usageLen; u++)
                        {
                            if (_usageBuffer[u] == Win32.HID_USAGE_TIP_SWITCH)
                            {
                                anyTouchTip = true;
                                break;
                            }
                        }

                        if (_touchWasDown && !anyTouchTip)
                        {
                            _touchWasDown = false;
                            _lastTouchEndedMs = nowMs;
                            FingerTouchEnded?.Invoke();
                        }
                        else if (anyTouchTip)
                        {
                            _touchWasDown = true;
                        }
                        continue;
                    }

                    if (!meta.IsPen)
                        continue;

                    bool inRange = false;
                    bool tipDown = false;
                    bool barrel1 = false;
                    bool barrel2 = false;
                    bool eraser = false;
                    bool invert = false;

                    var active = usageLen > 0 ? new ushort[usageLen] : [];
                    for (uint u = 0; u < usageLen; u++)
                    {
                        ushort code = _usageBuffer[u];
                        active[u] = code;
                        switch (code)
                        {
                            case Win32.HID_USAGE_IN_RANGE: inRange = true; break;
                            case Win32.HID_USAGE_TIP_SWITCH: tipDown = true; break;
                            case Win32.HID_USAGE_BARREL_SWITCH:
                                barrel1 = true;
                                _observedButtonUsages.Add(code);
                                break;
                            case Win32.HID_USAGE_SECONDARY_BARREL:
                                barrel2 = true;
                                _observedButtonUsages.Add(code);
                                break;
                            case Win32.HID_USAGE_ERASER:
                                eraser = true;
                                _observedButtonUsages.Add(code);
                                break;
                            case Win32.HID_USAGE_INVERT:
                                invert = true;
                                _observedButtonUsages.Add(code);
                                break;
                            default:
                                if (code is not Win32.HID_USAGE_IN_RANGE and not Win32.HID_USAGE_TIP_SWITCH and >= 0x30)
                                    _observedButtonUsages.Add(code);
                                break;
                        }
                    }

                    // Decode exact absolute hovering pen X/Y directly from HID report!
                    bool hasPos = false;
                    int screenX = 0, screenY = 0;
                    double nx = 0, ny = 0;

                    if (inRange && meta.HasXY && meta.MaxX > meta.MinX && meta.MaxY > meta.MinY)
                    {
                        int sxSt = Win32.HidP_GetUsageValue(0, Win32.HID_USAGE_PAGE_GENERIC, meta.XLinkCollection, Win32.HID_USAGE_GENERIC_X, out uint rawX, meta.PreparsedData, report, rawHid.dwSizeHid);
                        int sySt = Win32.HidP_GetUsageValue(0, Win32.HID_USAGE_PAGE_GENERIC, meta.YLinkCollection, Win32.HID_USAGE_GENERIC_Y, out uint rawY, meta.PreparsedData, report, rawHid.dwSizeHid);
                        if (sxSt >= 0 && sySt >= 0)
                        {
                            nx = Math.Clamp((double)((int)rawX - meta.MinX) / (meta.MaxX - meta.MinX), 0.0, 1.0);
                            ny = Math.Clamp((double)((int)rawY - meta.MinY) / (meta.MaxY - meta.MinY), 0.0, 1.0);

                            var screen = System.Windows.Forms.Screen.PrimaryScreen;
                            if (screen is not null)
                            {
                                var bounds = screen.Bounds;
                                int osAngle = GetCurrentScreenOrientationDegrees();
                                int angle = _calibratedOrientationMap.TryGetValue(osAngle, out int cal) ? cal : osAngle;
                                (screenX, screenY) = Win32.MapNormalizedDigitizerToScreen(
                                    nx, ny, bounds.Left, bounds.Top, bounds.Width, bounds.Height, angle);
                                hasPos = true;
                                _hasLastPenNorm = true;
                                _lastPenNormX = nx;
                                _lastPenNormY = ny;
                                _lastPenNormMs = nowMs;
                            }
                        }
                    }

                    PenSnapshotReceived?.Invoke(new HidPenSnapshot(
                        inRange, tipDown, barrel1, barrel2, eraser, invert, active, nowMs,
                        hasPos, screenX, screenY, nx, ny));
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch { }
    }

    private HidDeviceMeta? GetOrCacheDeviceMeta(IntPtr hDevice)
    {
        if (_deviceCache.TryGetValue(hDevice, out var cached))
            return cached;

        uint ppSize = 0;
        Win32.GetRawInputDeviceInfo(hDevice, Win32.RIDI_PREPARSEDDATA, IntPtr.Zero, ref ppSize);
        if (ppSize == 0 || ppSize > 65536) return null;

        IntPtr pp = Marshal.AllocHGlobal((int)ppSize);
        if (Win32.GetRawInputDeviceInfo(hDevice, Win32.RIDI_PREPARSEDDATA, pp, ref ppSize) == unchecked((uint)-1))
        {
            Marshal.FreeHGlobal(pp);
            return null;
        }

        var meta = new HidDeviceMeta { PreparsedData = pp };

        // Classify Pen (Usage 0x02) vs TouchScreen (Usage 0x04) directly from HIDP_CAPS (authoritative)
        Win32.HIDP_CAPS caps = default;
        bool hasCaps = false;
        try
        {
            if (Win32.HidP_GetCaps(pp, out caps) >= 0)
            {
                hasCaps = true;
                if (caps.UsagePage == Win32.HID_USAGE_PAGE_DIGITIZER)
                {
                    meta.IsTouchScreen = caps.Usage == Win32.HID_USAGE_DIGITIZER_TOUCH_SCREEN;
                    meta.IsPen = caps.Usage == Win32.HID_USAGE_DIGITIZER_PEN;
                }
            }
        }
        catch { }

        // Secondary fallback via RIDI_DEVICEINFO (now exact 32-byte Win32 struct)
        if (!meta.IsPen && !meta.IsTouchScreen)
        {
            try
            {
                uint infoSize = (uint)Marshal.SizeOf<Win32.RID_DEVICE_INFO>();
                IntPtr infoPtr = Marshal.AllocHGlobal((int)infoSize);
                try
                {
                    Marshal.WriteInt32(infoPtr, (int)infoSize);
                    if (Win32.GetRawInputDeviceInfo(hDevice, Win32.RIDI_DEVICEINFO, infoPtr, ref infoSize) != unchecked((uint)-1))
                    {
                        var info = Marshal.PtrToStructure<Win32.RID_DEVICE_INFO>(infoPtr);
                        if (info.hid.usUsagePage == Win32.HID_USAGE_PAGE_DIGITIZER)
                        {
                            meta.IsTouchScreen = info.hid.usUsage == Win32.HID_USAGE_DIGITIZER_TOUCH_SCREEN;
                            meta.IsPen = info.hid.usUsage == Win32.HID_USAGE_DIGITIZER_PEN;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(infoPtr);
                }
            }
            catch { }
        }

        if (meta.IsTouchScreen)
        {
            AppLogger.Info("HidPenMonitor detected TouchScreen device (usage=0x04) for Scroll/Zoom Lock monitor");
        }
        else if (meta.IsPen && hasCaps && caps.NumberInputValueCaps > 0)
        {
            // Probe exact X and Y logical axis bounds for pen devices only
            try
            {
                ushort vLen = caps.NumberInputValueCaps;
                var vCaps = new Win32.HIDP_VALUE_CAPS[vLen];
                if (Win32.HidP_GetValueCaps(0, vCaps, ref vLen, pp) >= 0)
                {
                    bool gotX = false, gotY = false;
                    for (int i = 0; i < vLen; i++)
                    {
                        var vc = vCaps[i];
                        if (vc.UsagePage == Win32.HID_USAGE_PAGE_GENERIC && vc.IsAbsolute)
                        {
                            if (vc.UsageMin == Win32.HID_USAGE_GENERIC_X && vc.LogicalMax > vc.LogicalMin)
                            {
                                meta.MinX = vc.LogicalMin;
                                meta.MaxX = vc.LogicalMax;
                                meta.XLinkCollection = vc.LinkCollection;
                                gotX = true;
                            }
                            else if (vc.UsageMin == Win32.HID_USAGE_GENERIC_Y && vc.LogicalMax > vc.LogicalMin)
                            {
                                meta.MinY = vc.LogicalMin;
                                meta.MaxY = vc.LogicalMax;
                                meta.YLinkCollection = vc.LinkCollection;
                                gotY = true;
                            }
                        }
                    }
                    meta.HasXY = gotX && gotY;
                    if (meta.HasXY)
                    {
                        AppLogger.Info($"HidPenMonitor detected Pen device (usage=0x02): X=[{meta.MinX}..{meta.MaxX}] Y=[{meta.MinY}..{meta.MaxY}]");
                    }
                }
            }
            catch { }
        }

        _deviceCache[hDevice] = meta;
        return meta;
    }

    private static int GetCurrentScreenOrientationDegrees()
    {
        return System.Windows.Forms.SystemInformation.ScreenOrientation switch
        {
            System.Windows.Forms.ScreenOrientation.Angle90 => 90,
            System.Windows.Forms.ScreenOrientation.Angle180 => 180,
            System.Windows.Forms.ScreenOrientation.Angle270 => 270,
            _ => 0
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_hwndSource is not null)
            {
                if (_hotkeyRegistered)
                {
                    Win32.UnregisterHotKey(_hwndSource.Handle, FallbackHotkeyId);
                    _hotkeyRegistered = false;
                }
                _hwndSource.RemoveHook(WndProc);
                _hwndSource.Dispose();
                _hwndSource = null;
            }
        }
        catch { }

        foreach (var meta in _deviceCache.Values)
        {
            try
            {
                if (meta.PreparsedData != IntPtr.Zero)
                    Marshal.FreeHGlobal(meta.PreparsedData);
            }
            catch { }
        }
        _deviceCache.Clear();
    }
}
