using System.IO;
using System.Text.RegularExpressions;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;

namespace TatchiPenRingu.Core;

/// <summary>
/// Centralized security validation &amp; sanitization for all user-editable ring actions,
/// URLs/app paths, Xournal++ bridge commands, shortcuts, process names, and updater URLs.
/// Prevents command injection, protocol-handler abuse, unsafe scripts, and zip-slip traversal.
/// </summary>
public static partial class InputSanitizer
{
    private static readonly HashSet<string> AllowedXournalCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "pen", "pen_color", "pen_size", "pen_line_style", "toggle_pen_fill",
        "highlighter", "highlighter_size", "toggle_highlighter_fill",
        "laser_pen", "image", "select_pdf_text",
        "eraser", "eraser_mode", "eraser_size",
        "draw_line", "draw_rect", "draw_ellipse", "draw_arrow", "draw_double_arrow", "draw_spline", "draw_coords", "draw_shape_rec",
        "setsquare", "compass", "toggle_grid_snap", "toggle_rot_snap",
        "select_rect", "select_lasso", "select_object", "select_all", "vertical_space", "hand",
        "text", "latex",
        "undo", "redo", "cut", "copy", "paste", "delete_selection",
        "save", "silent_save", "export_pdf", "export_pdf_silent", "toggle_fullscreen",
        "page_new_after", "page_new_before", "page_duplicate", "page_move_up", "page_move_down", "page_delete",
        "page_prev", "page_next", "toggle_sidebar", "page_bg",
        "layer_new", "layer_next", "layer_prev",
        "zoom_fit", "zoom_100", "zoom_in", "zoom_out",
        "restore_viewport", "sync"
    };

    private static readonly HashSet<string> BlockedExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe",
        "mshta.exe", "rundll32.exe", "regsvr32.exe", "msiexec.exe", "schtasks.exe",
        "reg.exe", "certutil.exe", "bitsadmin.exe", "bash.exe", "wsl.exe"
    };

    private static readonly HashSet<string> TrustedGitHubHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "api.github.com",
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "github-releases.githubusercontent.com",
        "raw.githubusercontent.com"
    };

    private static readonly char[] ShellDangerChars = ['|', '&', ';', '`', '$', '<', '>', '\r', '\n', '\0', '"'];

    [GeneratedRegex(@"^#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?$")]
    private static partial Regex HexColorRegex();

    public static bool IsValidHexColor(string? hex)
        => !string.IsNullOrWhiteSpace(hex) && HexColorRegex().IsMatch(hex.Trim());

    [GeneratedRegex(@"^[A-Za-z0-9._\-\s]{1,64}$")]
    private static partial Regex SafeArgRegex();

    [GeneratedRegex(@"^[A-Za-z0-9._\-]{1,64}$")]
    private static partial Regex ProcessNameRegex();

    [GeneratedRegex(@"^[A-Za-z0-9\\&_]{4,180}$")]
    private static partial Regex DeviceInstanceIdRegex();

    public static bool TryValidateLaunchTarget(string? rawTarget, out string normalized, out string error)
    {
        normalized = "";
        error = "";

        if (string.IsNullOrWhiteSpace(rawTarget))
        {
            error = "Target URL or app path cannot be empty.";
            return false;
        }

        string trimmed = rawTarget.Trim();
        if (trimmed.Length > 512 || trimmed.IndexOfAny(['\r', '\n', '\0']) >= 0)
        {
            error = "Target contains invalid characters or exceeds maximum length.";
            return false;
        }

        // Case 1: Safe web URL (https:// or http:// only — block file://, javascript:, ms-msdt:, etc.)
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
             uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
        {
            if (string.IsNullOrWhiteSpace(uri.Host))
            {
                error = "URL must contain a valid hostname.";
                return false;
            }
            normalized = uri.AbsoluteUri;
            return true;
        }

        // Reject any other URI scheme (javascript:, file:, shell:, ms-msdt:, etc.)
        if (trimmed.Contains("://", StringComparison.Ordinal) ||
            (trimmed.Length > 2 && trimmed.IndexOf(':') is > 1 and < 16))
        {
            error = "Only https://, http:// URLs or local .exe/.lnk application paths are permitted.";
            return false;
        }

        // Case 2: Existing local .exe or .lnk desktop application path (no shell metacharacters, no command interpreters)
        if (trimmed.IndexOfAny(ShellDangerChars) >= 0)
        {
            error = "Application path cannot contain shell metacharacters or arguments.";
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch
        {
            error = "Application path is malformed.";
            return false;
        }

        string ext = Path.GetExtension(fullPath);
        if (!ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            error = "Only .exe or .lnk desktop applications are allowed (scripts/batch files are blocked for safety).";
            return false;
        }

        string fileName = Path.GetFileName(fullPath);
        if (BlockedExecutables.Contains(fileName))
        {
            error = $"Launching system interpreter '{fileName}' is blocked for security.";
            return false;
        }

        if (!File.Exists(fullPath))
        {
            error = $"Application file not found: {fullPath}";
            return false;
        }

        normalized = fullPath;
        return true;
    }

    public static bool TryValidateXournalCommand(string? cmd, string? arg1, string? arg2, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(cmd) || !AllowedXournalCommands.Contains(cmd.Trim()))
        {
            error = $"Unknown or unsupported Xournal++ command: '{cmd}'.";
            return false;
        }

        if (cmd.Trim().Equals("silent_save", StringComparison.OrdinalIgnoreCase) ||
            cmd.Trim().Equals("export_pdf_silent", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(arg1) && !TryValidateAutoSaveFolder(arg1, out _, out error))
                return false;
            if (!IsSafeBridgeArg(arg2))
            {
                error = "Silent save filename prefix contains invalid characters.";
                return false;
            }
            return true;
        }

        if (!IsSafeBridgeArg(arg1) || !IsSafeBridgeArg(arg2))
        {
            error = "Xournal++ command argument contains invalid characters.";
            return false;
        }

        return true;
    }

    public static bool TryValidateAutoSaveFolder(string? rawFolder, out string normalized, out string error)
    {
        normalized = "";
        error = "";
        if (string.IsNullOrWhiteSpace(rawFolder))
        {
            normalized = AppPaths.DefaultXournalAutoSaveDir;
            return true;
        }

        string trimmed = rawFolder.Trim();
        if (trimmed.Length > 260 || trimmed.IndexOfAny(ShellDangerChars) >= 0 || trimmed.Contains("..", StringComparison.Ordinal))
        {
            error = "Auto-save folder path contains invalid characters or traversal segments.";
            return false;
        }

        try
        {
            string full = Path.GetFullPath(trimmed);
            if (!Path.IsPathRooted(full))
            {
                error = "Auto-save folder must be an absolute path.";
                return false;
            }
            normalized = full;
            return true;
        }
        catch
        {
            error = "Auto-save folder path is malformed.";
            return false;
        }
    }

    public static bool IsSafeBridgeArg(string? arg)
    {
        if (string.IsNullOrEmpty(arg)) return true;
        if (arg.Contains('|') || arg.IndexOfAny(['\r', '\n', '\0']) >= 0) return false;
        return SafeArgRegex().IsMatch(arg);
    }

    public static bool TryValidateRingAction(RingAction action, out string error)
    {
        error = "";
        switch (action.Kind)
        {
            case RingActionKind.XournalCommand:
            case RingActionKind.TextToolWithOptionalKeyboard:
                return TryValidateXournalCommand(action.Command, action.Arg1, action.Arg2, out error);

            case RingActionKind.CustomShortcut:
                if (!KeyboardSender.TryParseShortcut(action.Shortcut, out var parsed))
                {
                    error = $"Invalid shortcut '{action.Shortcut}'. Use format like Ctrl+Shift+S.";
                    return false;
                }
                // Block accidental Win+R (Run dialog) or Ctrl+Alt+Del
                if (parsed.Win && parsed.Key == 'R')
                {
                    error = "Shortcut Win+R is blocked for safety.";
                    return false;
                }
                return true;

            case RingActionKind.OpenUrlOrApp:
                return TryValidateLaunchTarget(action.UrlOrApp, out _, out error);

            case RingActionKind.GeminiHomeworkHelper:
                string gemShortcut = string.IsNullOrWhiteSpace(action.GeminiShortcut) ? "Alt+G" : action.GeminiShortcut.Trim();
                if (!KeyboardSender.TryParseShortcut(gemShortcut, out var gemParsed))
                {
                    error = $"Invalid Gemini shortcut '{gemShortcut}'. Use format like Alt+G.";
                    return false;
                }
                if (gemParsed.Win && gemParsed.Key == 'R')
                {
                    error = "Shortcut Win+R is blocked for safety.";
                    return false;
                }
                if (action.GeminiStartNewChat && !string.IsNullOrWhiteSpace(action.GeminiNewChatShortcut))
                {
                    if (!KeyboardSender.TryParseShortcut(action.GeminiNewChatShortcut.Trim(), out var ncParsed) || (ncParsed.Win && ncParsed.Key == 'R'))
                    {
                        error = $"Invalid Gemini New Chat shortcut '{action.GeminiNewChatShortcut}'.";
                        return false;
                    }
                }
                if (string.IsNullOrWhiteSpace(action.GeminiPrompt) || action.GeminiPrompt.Length > 2000)
                {
                    error = "Gemini helper prompt must be between 1 and 2000 characters.";
                    return false;
                }
                return true;

            case RingActionKind.ToggleScrollZoomLock:
            case RingActionKind.OpenCompactKeyboard:
            case RingActionKind.OpenClipboardHistory:
                return true;

            default:
                error = "Unsupported action kind.";
                return false;
        }
    }

    public static bool TryValidateTrustedGitHubHttpsUrl(string? url, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed)) return false;
        if (!parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!TrustedGitHubHosts.Contains(parsed.Host)) return false;
        uri = parsed;
        return true;
    }

    public static bool IsSafeDeviceInstanceId(string? id)
        => !string.IsNullOrWhiteSpace(id)
           && DeviceInstanceIdRegex().IsMatch(id)
           && !id.Contains("COL04", StringComparison.OrdinalIgnoreCase);

    public static string SanitizeLabel(string? text, string fallback = "Action", int maxLen = 40)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var clean = new string(text.Trim().Where(c => !char.IsControl(c)).ToArray());
        if (clean.Length == 0) return fallback;
        return clean.Length <= maxLen ? clean : clean[..maxLen];
    }

    public static string SanitizeHexColor(string? hex, string fallback = "#00C8A8")
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var t = hex.Trim();
        return HexColorRegex().IsMatch(t) ? t : fallback;
    }

    public static bool IsValidProcessName(string? name)
        => !string.IsNullOrWhiteSpace(name) && ProcessNameRegex().IsMatch(name.Trim());

    public static string SanitizeFileName(string? name, string fallback = "download.bin")
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        string baseName = Path.GetFileName(name.Trim());
        var clean = new string(baseName.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_').ToArray());
        return string.IsNullOrWhiteSpace(clean) ? fallback : clean;
    }
}
