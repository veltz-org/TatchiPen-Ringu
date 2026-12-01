using System.Diagnostics;
using System.Windows.Threading;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Services;

/// <summary>
/// Zero-Snap-Back Pen Lock (Scroll &amp; Zoom Palm Guard) for Xournal++:
///   Layer 1 (Zero Admin — Instant Out of the Box):
///     - Event-driven PT_TOUCH input shield over Xournal++'s canvas when pen is lifted (absorbs finger scrolling &amp;
///       pinch-zooming BEFORE Xournal++ ever receives them -> ZERO snap-back!).
///     - Automatically flips 100% transparent the instant stylus enters hover range (~15mm above glass) so PT_PEN
///       writing AND moving/rotating Xournal++ Setsquare &amp; Compass rulers work smoothly with zero interference.
///     - Conditional WH_MOUSE_LL wheel/trackpad scroll blocker (installed ONLY while Pen Lock is ON for 0% idle battery use).
///   Layer 2 (Optional 1-Time Standard UAC):
///     - Hardware-level finger touchscreen mute (HID\ELAN2514&amp;COL01 only — NEVER COL04 stylus) via user-executable
///       Scheduled Tasks for driver-level finger mute even during simultaneous palm+pen hover, with automatic
///       crash/sleep/focus-loss recovery.
/// </summary>
public sealed class ScrollZoomLockService : IDisposable
{
    private const string DisableTaskName = "TatchiPenRinguTouchDisable";
    private const string EnableTaskName = "TatchiPenRinguTouchEnable";

    private readonly AppSettings _settings;
    private readonly InputHookService _inputHook;
    private readonly TouchShieldWindow _touchShield;
    private bool _isLocked;
    private bool _hardwareTouchCurrentlyDisabled;
    private bool _hardwareTasksInstalled;
    private string? _detectedTouchInstanceId;
    private IntPtr _activeXournalHwnd;

    public bool IsLocked => _isLocked;
    public bool IsHardwareTouchTaskReady => _hardwareTasksInstalled;
    public bool IsTouchShieldActive => _touchShield.IsShieldActive;
    public string? DetectedTouchScreenId => _detectedTouchInstanceId;

    public event Action<bool>? LockStateChanged;

    public ScrollZoomLockService(AppSettings settings, InputHookService inputHook, Dispatcher dispatcher)
    {
        _settings = settings;
        _inputHook = inputHook;
        _touchShield = new TouchShieldWindow(dispatcher);

        _inputHook.PenInRangeChanged += inRange => _touchShield.SetPenInRange(inRange);
        _inputHook.RealMouseMovedWhileLocked += nowMs => _touchShield.NotifyRealMouseMoved(nowMs);
        _inputHook.RingVisibilityChanged += visible => _touchShield.SetRingVisible(visible);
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

        AppLogger.Info($"ScrollZoomLockService ready (zeroSnapBack=True, touchId={_detectedTouchInstanceId ?? "none"}, hwTaskReady={_hardwareTasksInstalled})");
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
            IntPtr xHwnd = targetXournalHwnd != IntPtr.Zero && Win32.IsXournalWindow(targetXournalHwnd)
                ? targetXournalHwnd
                : Win32.GetForegroundWindow();

            if (Win32.IsXournalWindow(xHwnd))
            {
                _activeXournalHwnd = xHwnd;
                if (_hardwareTasksInstalled)
                {
                    _settings.TouchLockWasActive = true;
                    _settings.Save();
                    if (await RunScheduledTaskAsync(DisableTaskName).ConfigureAwait(false))
                    {
                        _hardwareTouchCurrentlyDisabled = true;
                    }
                }

                // If driver-level finger mute isn't active, enable Zero-Admin PT_TOUCH Shield immediately (zero snap-back!)
                if (!_hardwareTouchCurrentlyDisabled)
                {
                    _touchShield.ActivateForWindow(xHwnd);
                }
            }
        }
        else
        {
            _activeXournalHwnd = IntPtr.Zero;
            _touchShield.Deactivate();
            if (_hardwareTasksInstalled || _hardwareTouchCurrentlyDisabled)
            {
                await EnsureHardwareTouchEnabledAsync(reason).ConfigureAwait(false);
            }
        }

        AppLogger.Info($"Pen Lock set to {locked} (reason={reason}, hwTouchMuted={_hardwareTouchCurrentlyDisabled}, ptTouchShield={locked && !_hardwareTouchCurrentlyDisabled})");
        LockStateChanged?.Invoke(_isLocked);
    }

    public async Task OnForegroundChangedAsync(IntPtr fgHwnd)
    {
        if (!_isLocked) return;

        bool isXournalActive = Win32.IsXournalWindow(fgHwnd);
        if (!isXournalActive)
        {
            _touchShield.Deactivate();
            if (_hardwareTouchCurrentlyDisabled)
            {
                await EnsureHardwareTouchEnabledAsync("left_xournal").ConfigureAwait(false);
            }
        }
        else
        {
            _activeXournalHwnd = fgHwnd;
            if (_hardwareTasksInstalled && !_hardwareTouchCurrentlyDisabled)
            {
                _settings.TouchLockWasActive = true;
                _settings.Save();
                if (await RunScheduledTaskAsync(DisableTaskName).ConfigureAwait(false))
                {
                    _hardwareTouchCurrentlyDisabled = true;
                }
            }

            if (!_hardwareTouchCurrentlyDisabled)
            {
                _touchShield.ActivateForWindow(fgHwnd);
            }
        }
    }

    public void EmergencyUnlockSync(string reason)
    {
        _isLocked = false;
        _activeXournalHwnd = IntPtr.Zero;
        _inputHook.IsScrollZoomLocked = false;
        _touchShield.DeactivateSync();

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
        AppLogger.Info($"Pen Lock emergency unlock ({reason})");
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
            return (false, "No separate HID touchscreen device was detected. Zero-Admin PT_TOUCH Shield remains active.");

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
            if (_hardwareTasksInstalled && _isLocked && _activeXournalHwnd != IntPtr.Zero && Win32.IsXournalWindow(Win32.GetForegroundWindow()))
            {
                _touchShield.Deactivate();
                if (await RunScheduledTaskAsync(DisableTaskName).ConfigureAwait(false))
                    _hardwareTouchCurrentlyDisabled = true;
            }

            return _hardwareTasksInstalled
                ? (true, "Hardware finger-touch mute enabled (stylus & Xournal++ rulers stay 100% active, zero UAC prompts from now on).")
                : (false, "Hardware setup was declined. Zero-Admin PT_TOUCH Shield remains active with zero snap-back.");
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

    public void Dispose()
    {
        EmergencyUnlockSync("app_exit");
        _touchShield.Dispose();
    }
}
