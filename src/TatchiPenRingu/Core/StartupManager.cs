using System.IO;
using Microsoft.Win32;

namespace TatchiPenRingu.Core;

/// <summary>
/// Two-way Windows Startup manager synchronized with BOTH:
///   1. HKCU\Software\Microsoft\Windows\CurrentVersion\Run
///   2. HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run
/// Enabling or disabling startup inside TatchiPen Ringu updates Windows Settings &amp; Task Manager,
/// and toggling TatchiPen Ringu in Windows Settings / Task Manager is reflected immediately in-app!
/// </summary>
public static class StartupManager
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string StartupApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string ValueName = "TatchiPenRingu";

    // Windows 11 StartupApproved 12-byte status blobs:
    //   0x02 00 00 00 ... = Explicitly Enabled in Windows Settings / Task Manager
    //   0x03 00 00 00 ... = Explicitly Disabled in Windows Settings / Task Manager
    public static readonly byte[] ApprovedEnabledBytes = [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
    public static readonly byte[] ApprovedDisabledBytes = [0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    public static bool IsStartupApprovedBlobDisabled(byte[]? blob)
        => blob is { Length: >= 4 } && blob[0] >= 0x03 && (blob[0] & 0x01) == 1;

    public static bool IsDisabledInWindowsStartupApps(string? approvedSubKeyOverride = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(approvedSubKeyOverride ?? StartupApprovedKeyPath, writable: false);
            if (key?.GetValue(ValueName) is byte[] blob)
                return IsStartupApprovedBlobDisabled(blob);
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsEnabled(string? runKeyOverride = null, string? approvedKeyOverride = null)
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(runKeyOverride ?? RunKeyPath, writable: false);
            var val = runKey?.GetValue(ValueName) as string;
            if (string.IsNullOrWhiteSpace(val))
                return false;

            // Two-way sync: if user disabled TatchiPen Ringu in Windows Settings / Task Manager, reflect OFF!
            if (IsDisabledInWindowsStartupApps(approvedKeyOverride))
                return false;

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string GetSyncStatusDescription()
    {
        bool hasRun = !string.IsNullOrWhiteSpace(GetRegisteredCommand());
        bool disabledByWindows = IsDisabledInWindowsStartupApps();

        if (hasRun && !disabledByWindows)
            return "Enabled (Synced with Windows Settings & Task Manager)";
        if (hasRun && disabledByWindows)
            return "Disabled in Windows Startup Apps (Toggle ON here to re-enable in Windows)";
        return "Disabled (Synced with Windows Settings)";
    }

    public static string? GetRegisteredCommand(string? runKeyOverride = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKeyOverride ?? RunKeyPath, writable: false);
            return key?.GetValue(ValueName) as string;
        }
        catch
        {
            return null;
        }
    }

    public static bool SetEnabled(
        bool enable,
        string? exePathOverride = null,
        string? runKeyOverride = null,
        string? approvedKeyOverride = null)
    {
        try
        {
            string runPath = runKeyOverride ?? RunKeyPath;
            string approvedPath = approvedKeyOverride ?? StartupApprovedKeyPath;

            using var runKey = Registry.CurrentUser.OpenSubKey(runPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(runPath, writable: true);
            if (runKey is null) return false;

            using var approvedKey = Registry.CurrentUser.OpenSubKey(approvedPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(approvedPath, writable: true);

            if (enable)
            {
                var currentExe = Environment.ProcessPath;
                var exePath = exePathOverride
                    ?? (!string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe)
                        ? currentExe
                        : AppPaths.InstalledExePath);
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                runKey.SetValue(ValueName, $"\"{exePath}\" --minimized", RegistryValueKind.String);
                // Explicitly clear any Windows Settings / Task Manager disabled bit!
                approvedKey?.SetValue(ValueName, ApprovedEnabledBytes, RegistryValueKind.Binary);
                AppLogger.Info($"Startup enabled & synced with StartupApproved: \"{exePath}\" --minimized");
            }
            else
            {
                runKey.DeleteValue(ValueName, throwOnMissingValue: false);
                approvedKey?.DeleteValue(ValueName, throwOnMissingValue: false);
                AppLogger.Info("Startup disabled & cleaned from Run and StartupApproved");
            }

            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to update Windows startup entry", ex);
            return false;
        }
    }
}
