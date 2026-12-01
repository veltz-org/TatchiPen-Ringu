using System.Diagnostics;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Multi-layer Scroll &amp; Zoom Palm Guard for Xournal++ (runs 100% unprivileged asInvoker):
///   Layer 1 (Zero Admin): Blocks wheel, horizontal wheel, trackpad scroll, and touch-emulated mouse scroll via WH_MOUSE_LL.
///   Layer 2 (Zero Admin): Snapshots Xournal++'s locked Zoom &amp; Page via TatchiPenRinguBridge and automatically snaps back
///                         any accidental finger pinch-zoom or page jump detected by the HID touchscreen monitor!
///   Layer 3 (Optional 1-Time Standard UAC): Hardware-level finger touchscreen mute (HID\ELAN2514&amp;COL01 only — NEVER COL04 stylus)
///                         with user-executable Scheduled Tasks and automatic crash/sleep/focus-change recovery.
/// </summary>
public sealed class ScrollZoomLockService : IDisposable
{
    private const string DisableTaskName = "TatchiPenRinguTouchDisable";
    private const string EnableTaskName = "TatchiPenRinguTouchEnable";

    private readonly AppSettings _settings;
    private readonly InputHookService _inputHook;
    private readonly XournalBridgeService _bridge;
    private bool _isLocked;
    private bool _hardwareTouchCurrentlyDisabled;
    private bool _hardwareTasksInstalled;
    private string? _detectedTouchInstanceId;
    private double _lockedZoom;
    private int _lockedPage;
    private long _lastRestoreMs;
    private CancellationTokenSource? _restoreCts;

    public bool IsLocked => _isLocked;
    public bool IsHardwareTouchTaskReady => _hardwareTasksInstalled;
    public string? DetectedTouchScreenId => _detectedTouchInstanceId;
    public double LockedZoom => _lockedZoom;
    public int LockedPage => _lockedPage;

    public event Action<bool>? LockStateChanged;

    public ScrollZoomLockService(AppSettings settings, InputHookService inputHook, XournalBridgeService bridge)
    {
        _settings = settings;
        _inputHook = inputHook;
        _bridge = bridge;
    }

    public async Task InitializeAsync()
    {
        _detectedTouchInstanceId = _settings.TouchScreenInstanceId ?? await DetectTouchScreenInstanceIdAsync().ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(_detectedTouchInstanceId) && _settings.TouchScreenInstanceId != _detectedTouchInstanceId)
        {
            _settings.TouchScreenInstanceId = _detectedTouchInstanceId;
            _settings.Save();
        }

        _hardwareTasksInstalled = await CheckHardwareTasksInstalledAsync().ConfigureAwait(false);

        if (_settings.TouchLockWasActive)
        {
            AppLogger.Warn("Startup crash recovery: TouchLockWasActive was true -> force re-enabling touchscreen.");
            if (_hardwareTasksInstalled)
            {
                await RunScheduledTaskAsync(EnableTaskName).ConfigureAwait(false);
            }
            _settings.TouchLockWasActive = false;
            _settings.Save();
        }

        AppLogger.Info($"ScrollZoomLockService ready (touchId={_detectedTouchInstanceId ?? "none"}, hwTaskReady={_hardwareTasksInstalled})");
    }

    public async Task<bool> ToggleAsync(IntPtr targetXournalHwnd = default)
    {
        await SetLockedAsync(!_isLocked, "user_toggle", targetXournalHwnd).ConfigureAwait(false);
        return _isLocked;
    }

    public async Task SetLockedAsync(bool locked, string reason, IntPtr targetXournalHwnd = default)
    {
        if (_isLocked == locked && (!locked || !_hardwareTasksInstalled || _hardwareTouchCurrentlyDisabled))
            return;

        _isLocked = locked;
        _inputHook.IsScrollZoomLocked = locked;

        if (locked)
        {
            // Layer 2 (Zero-Admin): Snapshot exact Xournal++ zoom & page so accidental finger pinch-zooms/page jumps auto-revert!
            IntPtr xHwnd = targetXournalHwnd != IntPtr.Zero ? targetXournalHwnd : Win32.GetForegroundWindow();
            if (Win32.IsXournalWindow(xHwnd))
            {
                var st = await _bridge.SyncStateAsync(xHwnd).ConfigureAwait(false);
                if (st is not null && st.Zoom > 0.05)
                {
                    _lockedZoom = st.Zoom;
                    _lockedPage = Math.Max(1, st.Page);
                }
            }

            if (_hardwareTasksInstalled)
            {
                _settings.TouchLockWasActive = true;
                _settings.Save();
                if (await RunScheduledTaskAsync(DisableTaskName).ConfigureAwait(false))
                {
                    _hardwareTouchCurrentlyDisabled = true;
                }
            }
        }
        else
        {
            CancelPendingRestore();
            _lockedZoom = 0;
            _lockedPage = 0;
            if (_hardwareTasksInstalled || _hardwareTouchCurrentlyDisabled)
            {
                await EnsureHardwareTouchEnabledAsync(reason).ConfigureAwait(false);
            }
        }

        AppLogger.Info($"Scroll/Zoom Lock set to {locked} (reason={reason}, hwTouchMuted={_hardwareTouchCurrentlyDisabled}, anchorZoom={_lockedZoom:F3}, anchorPage={_lockedPage})");
        LockStateChanged?.Invoke(_isLocked);
    }

    /// <summary>
    /// Called when an intentional Zoom or Page action is run from the ring while locked, so the anchor updates cleanly.
    /// </summary>
    public void RefreshAnchorFromState(XournalState state)
    {
        if (!_isLocked || !state.BridgeResponded) return;
        if (state.Zoom > 0.05) _lockedZoom = state.Zoom;
        if (state.Page >= 1) _lockedPage = state.Page;
    }

    /// <summary>
    /// Called by HID touchscreen event monitor (Zero-Admin Layer 2) when a finger/palm touch ends in Xournal++
    /// strictly while Pen Lock is ON and hardware touch mute isn't active.
    /// Cancels immediately if Lock is turned OFF so zooming NEVER bounces back when unlocked!
    /// </summary>
    public async Task OnFingerTouchEndedInXournalAsync(IntPtr xournalHwnd)
    {
        if (!_isLocked || _hardwareTouchCurrentlyDisabled || _lockedZoom <= 0.05)
            return;

        long now = Environment.TickCount64;
        if (now - _lastRestoreMs < 350) return;
        _lastRestoreMs = now;

        CancelPendingRestore();
        var cts = new CancellationTokenSource();
        _restoreCts = cts;

        try
        {
            // Wait briefly for GTK3 touch inertial scroll/zoom gesture completion; cancel immediately if unlocked!
            await Task.Delay(140, cts.Token).ConfigureAwait(false);
            if (cts.IsCancellationRequested || !_isLocked || _hardwareTouchCurrentlyDisabled || _lockedZoom <= 0.05)
                return;
            if (!Win32.IsXournalWindow(Win32.GetForegroundWindow()))
                return;

            await _bridge.RestoreLockedViewportAsync(xournalHwnd, _lockedZoom, _lockedPage).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    private void CancelPendingRestore()
    {
        try
        {
            _restoreCts?.Cancel();
            _restoreCts?.Dispose();
            _restoreCts = null;
        }
        catch { }
    }

    public async Task OnForegroundChangedAsync(bool isXournalActive)
    {
        if (!_isLocked) return;

        if (!isXournalActive && _hardwareTouchCurrentlyDisabled)
        {
            await EnsureHardwareTouchEnabledAsync("left_xournal").ConfigureAwait(false);
        }
        else if (isXournalActive && _hardwareTasksInstalled && !_hardwareTouchCurrentlyDisabled)
        {
            _settings.TouchLockWasActive = true;
            _settings.Save();
            if (await RunScheduledTaskAsync(DisableTaskName).ConfigureAwait(false))
            {
                _hardwareTouchCurrentlyDisabled = true;
            }
        }
    }

    public void EmergencyUnlockSync(string reason)
    {
        _isLocked = false;
        _lockedZoom = 0;
        _lockedPage = 0;
        _inputHook.IsScrollZoomLocked = false;
        if (_hardwareTouchCurrentlyDisabled || _settings.TouchLockWasActive)
        {
            try
            {
                if (_hardwareTasksInstalled) RunScheduledTaskSync(EnableTaskName);
            }
            catch { }
            _hardwareTouchCurrentlyDisabled = false;
            _settings.TouchLockWasActive = false;
            _settings.Save();
        }
        AppLogger.Info($"Scroll/Zoom emergency unlock ({reason})");
        LockStateChanged?.Invoke(false);
    }

    /// <summary>
    /// Optional one-time standard UAC setup: creates two tightly-scoped Windows Scheduled Tasks
    /// (Disable/Enable ONLY the finger touchscreen device ID, NEVER the stylus) AND grants the current user
    /// direct execute permission so unprivileged TatchiPen Ringu can toggle them seamlessly with 0 UAC prompts thereafter!
    /// </summary>
    public async Task<(bool Success, string Message)> InstallHardwareTouchTasksWithUacAsync()
    {
        var touchId = _detectedTouchInstanceId ?? await DetectTouchScreenInstanceIdAsync().ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(touchId))
            return (false, "No separate HID touchscreen device was detected.");

        if (!InputSanitizer.IsSafeDeviceInstanceId(touchId))
            return (false, "Safety guard aborted setup because device ID failed validation or matched stylus collection.");

        try
        {
            string currentUser = $"{Environment.UserDomainName}\\{Environment.UserName}";
            string psScript =
                $"$ErrorActionPreference='Stop'; " +
                $"$id='{touchId}'; " +
                $"$actDis=New-ScheduledTaskAction -Execute 'pnputil.exe' -Argument ('/disable-device \"'+$id+'\"'); " +
                $"$actEn=New-ScheduledTaskAction -Execute 'pnputil.exe' -Argument ('/enable-device \"'+$id+'\"'); " +
                $"$prin=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest; " +
                $"$set=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 15); " +
                $"Register-ScheduledTask -TaskName '{DisableTaskName}' -Action $actDis -Principal $prin -Settings $set -Force | Out-Null; " +
                $"Register-ScheduledTask -TaskName '{EnableTaskName}' -Action $actEn -Principal $prin -Settings $set -Force | Out-Null; " +
                $"$svc=New-Object -ComObject Schedule.Service; $svc.Connect(); $folder=$svc.GetFolder('\\'); " +
                $"$sid=(New-Object System.Security.Principal.NTAccount('{currentUser.Replace("'", "''")}')).Translate([System.Security.Principal.SecurityIdentifier]).Value; " +
                $"foreach($tn in @('{DisableTaskName}','{EnableTaskName}')){{ " +
                $"  $t=$folder.GetTask($tn); $sddl=$t.GetSecurityDescriptor(0xF); " +
                $"  if($sddl -notlike \"*$sid*\"){{ $t.SetSecurityDescriptor($sddl + \"(A;;GRGX;;;$sid)\", 0) }} " +
                $"}}";

            string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(psScript));
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {encoded}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc is null) return (false, "UAC setup was cancelled.");
            await proc.WaitForExitAsync().ConfigureAwait(false);

            _hardwareTasksInstalled = await CheckHardwareTasksInstalledAsync().ConfigureAwait(false);
            return _hardwareTasksInstalled
                ? (true, $"Full hardware finger-touch mute enabled for {touchId} (stylus stays 100% active, zero UAC prompts from now on).")
                : (false, "Scheduled tasks were not created (UAC declined or denied). Zero-admin Wheel + Zoom/Page Anchor Lock remains active.");
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Hardware touch task UAC setup cancelled or failed: {ex.Message}");
            return (false, $"Setup cancelled or failed: {ex.Message}");
        }
    }

    private async Task EnsureHardwareTouchEnabledAsync(string reason)
    {
        if (_hardwareTasksInstalled)
        {
            await RunScheduledTaskAsync(EnableTaskName).ConfigureAwait(false);
        }
        _hardwareTouchCurrentlyDisabled = false;
        if (_settings.TouchLockWasActive)
        {
            _settings.TouchLockWasActive = false;
            _settings.Save();
        }
        AppLogger.Info($"Hardware touchscreen re-enabled ({reason})");
    }

    private static async Task<string?> DetectTouchScreenInstanceIdAsync()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"(Get-PnpDevice -Class HIDClass -Status OK | Where-Object { $_.FriendlyName -eq 'HID-compliant touch screen' } | Select-Object -First 1 -ExpandProperty InstanceId)\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var output = (await proc.StandardOutput.ReadToEndAsync().ConfigureAwait(false)).Trim();
            await proc.WaitForExitAsync().ConfigureAwait(false);
            return InputSanitizer.IsSafeDeviceInstanceId(output) ? output : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> CheckHardwareTasksInstalledAsync()
        => await QueryTaskExistsAsync(DisableTaskName).ConfigureAwait(false)
           && await QueryTaskExistsAsync(EnableTaskName).ConfigureAwait(false);

    private static async Task<bool> QueryTaskExistsAsync(string taskName)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{taskName}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync().ConfigureAwait(false);
            return proc.ExitCode == 0;
        }
        catch { return false; }
    }

    private static async Task<bool> RunScheduledTaskAsync(string taskName)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Run /TN \"{taskName}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync().ConfigureAwait(false);
            return proc.ExitCode == 0;
        }
        catch { return false; }
    }

    private static void RunScheduledTaskSync(string taskName)
    {
        var psi = new ProcessStartInfo("schtasks.exe", $"/Run /TN \"{taskName}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proc = Process.Start(psi);
        proc?.WaitForExit(3000);
    }

    public void Dispose() => EmergencyUnlockSync("app_exit");
}
