using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TatchiPenRingu.Core;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppActivationMode
{
    XournalOnly,
    AllowedAppsOnly,
    Everywhere
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppThemeMode
{
    System,
    Dark,
    Light
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StylusTriggerButton
{
    FirstBarrelButton,   // Front/lower side barrel button (default: HID 0x44 BarrelSwitch, or auto-detected usage)
    BackEraserButton,    // Back/upper side barrel button (HID 0x45 Eraser / 0x5A SecondaryBarrel)
    TopCapButton,        // Top/tail cap eraser button (HID 0x3C Invert / 0x45 Eraser, or auto-detected usage)
    BothButtons,         // Both side barrel buttons pressed together
    AnyBarrelButton      // Either primary (0x44) or secondary (0x5A) side barrel button
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StylusTriggerGesture
{
    HoverShortPress,     // Default: short press & release while hovering (Tip=0); tip contact cancels so writing stays untouched
    HoverHold,           // Press & hold while hovering for HoldTriggerMs
    HoverDoubleTap,      // Quickly double-tap the pen button while hovering
    DoubleRightClick     // Legacy deserialization alias (auto-migrated to HoverShortPress for strictly stylus-only operation)
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WheelVisualStyle
{
    MinimalOpen,          // Default: frameless floating circular medallions with clean accent rims & maximum canvas visibility
    SoftPills,            // Airy rounded-squircle floating pads with clean top notch markers
    SegmentedArc,         // Sculpted modern floating annular arc petals with crisp radial seams
    OrbitNodes,           // Minimal geometric orbital wireframe connecting precision circular nodes
    PrecisionDials,       // Chamfered architectural octagonal instrument pads around a slim center dial
    IconSignature,        // Bold geometric segmented dial echoing TatchiPen Ringu's flat 2D vector icon
    // Legacy v1.5 aliases (mapped cleanly on load)
    ClassicSegmented,
    IconStyle,
    PrecisionTiles,
    DaylightHighContrast
}

public readonly record struct WheelPalette(
    string BaseHex,
    string SurfaceHex,
    string AltSegmentHex,
    string BorderHex,
    string SegmentAccentHex,
    string ActiveHighlightHex,
    string ActiveTextHex,
    string TextPrimaryHex,
    string TextSecondaryHex,
    string DividerHex,
    bool IsLight,
    bool AlternatingIconSegments);

public sealed class AppSettings
{
    // Startup & Strictly Stylus-Only Triggers
    public bool StartWithWindows { get; set; } = true;
    public bool TriggersEnabled { get; set; } = true;
    public StylusTriggerButton TriggerButton { get; set; } = StylusTriggerButton.FirstBarrelButton;
    public StylusTriggerGesture TriggerGesture { get; set; } = StylusTriggerGesture.HoverShortPress;
    public ushort FirstButtonHidUsage { get; set; } = 0x44; // Default MPP 2.0 Front Side BarrelSwitch
    public ushort TopButtonHidUsage { get; set; } = 0x3C;   // Default MPP 2.0 Top/Tail Invert (or auto-detected)
    public bool EnableFallbackHotkey { get; set; } = true;  // Ctrl+Alt+Space keyboard accessibility shortcut
    public bool AutoOpenCompactKeyboardOnText { get; set; } = true;
    public bool AutoCheckUpdatesOnStartup { get; set; } = true;

    // Per-App Activation
    public AppActivationMode ActivationMode { get; set; } = AppActivationMode.XournalOnly;
    public List<string> AllowedProcessNames { get; set; } = ["xournalpp"];

    // Sensible tuned stylus timing defaults (kept clean in JSON without cluttering Settings UI)
    public int HoverShortPressMaxMs { get; set; } = 420;
    public int HoldTriggerMs { get; set; } = 220;
    public int DoubleTapWindowMs { get; set; } = 360;
    public int HoverHoldArmWindowMs { get; set; } = 480;
    public int SubRingHoverDelayMs { get; set; } = 75;

    // Theme, Per-Wheel-Style Theme Override, Wheel Style & Unified Color Wheel Accent
    public AppThemeMode ThemeMode { get; set; } = AppThemeMode.System;
    public AppThemeMode WheelThemeMode { get; set; } = AppThemeMode.System;
    public WheelVisualStyle WheelStyle { get; set; } = WheelVisualStyle.MinimalOpen;
    public string WheelAccentColorHex { get; set; } = "#2574F5";
    public string GeminiAutoSaveFolder { get; set; } = ""; // Blank => Documents\Xournal
    public double RingScale { get; set; } = 1.05;
    public double RingOpacity { get; set; } = 0.97;
    public bool ShowCenterReadout { get; set; } = true;
    public bool ShowCompactLabels { get; set; } = false;
    public bool HighContrastBorders { get; set; } = false;
    public double AnimationSpeed { get; set; } = 1.0;
    public bool ReducedMotion { get; set; } = false;
    public bool MagneticPullEnabled { get; set; } = true;
    public double MagneticPullStrength { get; set; } = 0.68;

    // Hardware Touchscreen Palm Guard State
    public string? TouchScreenInstanceId { get; set; }
    public bool TouchLockWasActive { get; set; } = false;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public static WheelVisualStyle NormalizeWheelStyle(WheelVisualStyle style) => style switch
    {
        WheelVisualStyle.ClassicSegmented => WheelVisualStyle.SegmentedArc,
        WheelVisualStyle.IconStyle => WheelVisualStyle.IconSignature,
        WheelVisualStyle.PrecisionTiles => WheelVisualStyle.SoftPills,
        WheelVisualStyle.DaylightHighContrast => WheelVisualStyle.SegmentedArc,
        _ => style
    };

    public bool IsEffectiveAppLightTheme() => ThemeMode switch
    {
        AppThemeMode.Light => true,
        AppThemeMode.Dark => false,
        _ => Native.Win32.IsWindowsSystemLightTheme()
    };

    public bool IsEffectiveWheelLightTheme() => WheelThemeMode switch
    {
        AppThemeMode.Light => true,
        AppThemeMode.Dark => false,
        _ => Native.Win32.IsWindowsSystemLightTheme()
    };

    public string ResolveGeminiAutoSaveFolder()
    {
        if (InputSanitizer.TryValidateAutoSaveFolder(GeminiAutoSaveFolder, out var normalized, out _))
            return normalized;
        return AppPaths.DefaultXournalAutoSaveDir;
    }

    public WheelPalette ResolveWheelPalette()
    {
        string accent = InputSanitizer.SanitizeHexColor(WheelAccentColorHex, "#2574F5");
        bool isLight = IsEffectiveWheelLightTheme();
        var normStyle = NormalizeWheelStyle(WheelStyle);

        // Compute readable foreground on top of the active accent fill (WCAG luminance check)
        string activeTextHex = IsBrightHex(accent) ? "#0F172A" : "#FFFFFF";

        if (isLight)
        {
            return normStyle switch
            {
                WheelVisualStyle.IconSignature => new WheelPalette(
                    BaseHex: "#E8EEF7",
                    SurfaceHex: "#FFFFFF",
                    AltSegmentHex: "#EFF4FC",
                    BorderHex: "#94A3B8",
                    SegmentAccentHex: "#64748B",
                    ActiveHighlightHex: accent,
                    ActiveTextHex: activeTextHex,
                    TextPrimaryHex: "#0F172A",
                    TextSecondaryHex: "#475569",
                    DividerHex: "#CBD5E1",
                    IsLight: true,
                    AlternatingIconSegments: true),

                WheelVisualStyle.OrbitNodes => new WheelPalette(
                    BaseHex: "#F1F5FA",
                    SurfaceHex: "#FFFFFF",
                    AltSegmentHex: "#F8FAFC",
                    BorderHex: "#94A3B8",
                    SegmentAccentHex: "#64748B",
                    ActiveHighlightHex: accent,
                    ActiveTextHex: activeTextHex,
                    TextPrimaryHex: "#0F172A",
                    TextSecondaryHex: "#475569",
                    DividerHex: "#CBD5E1",
                    IsLight: true,
                    AlternatingIconSegments: false),

                _ => new WheelPalette(
                    BaseHex: "#F3F6FB",
                    SurfaceHex: "#FFFFFF",
                    AltSegmentHex: "#EEF3FA",
                    BorderHex: "#9EB0C7",
                    SegmentAccentHex: "#475569",
                    ActiveHighlightHex: accent,
                    ActiveTextHex: activeTextHex,
                    TextPrimaryHex: "#0F172A",
                    TextSecondaryHex: "#475569",
                    DividerHex: "#CBD5E1",
                    IsLight: true,
                    AlternatingIconSegments: false)
            };
        }

        // Refined high-contrast Dark Mode palettes
        return normStyle switch
        {
            WheelVisualStyle.IconSignature => new WheelPalette(
                BaseHex: "#141D2B",
                SurfaceHex: "#1E2B40",
                AltSegmentHex: "#26354E",
                BorderHex: "#556A8A",
                SegmentAccentHex: "#CBD5E1",
                ActiveHighlightHex: accent,
                ActiveTextHex: activeTextHex,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B8C7DC",
                DividerHex: "#0C121D",
                IsLight: false,
                AlternatingIconSegments: true),

            WheelVisualStyle.OrbitNodes => new WheelPalette(
                BaseHex: "#101621",
                SurfaceHex: "#192232",
                AltSegmentHex: "#1E293B",
                BorderHex: "#526582",
                SegmentAccentHex: "#CBD5E1",
                ActiveHighlightHex: accent,
                ActiveTextHex: activeTextHex,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B6C6DC",
                DividerHex: "#0A0E16",
                IsLight: false,
                AlternatingIconSegments: false),

            WheelVisualStyle.PrecisionDials => new WheelPalette(
                BaseHex: "#121720",
                SurfaceHex: "#1B2332",
                AltSegmentHex: "#212B3D",
                BorderHex: "#52637D",
                SegmentAccentHex: "#CBD5E1",
                ActiveHighlightHex: accent,
                ActiveTextHex: activeTextHex,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B4C4DA",
                DividerHex: "#0B0F16",
                IsLight: false,
                AlternatingIconSegments: false),

            _ => new WheelPalette( // MinimalOpen (Default), SoftPills, SegmentedArc
                BaseHex: "#131924",
                SurfaceHex: "#1C2434",
                AltSegmentHex: "#222C3F",
                BorderHex: "#526582",
                SegmentAccentHex: "#CBD5E1",
                ActiveHighlightHex: accent,
                ActiveTextHex: activeTextHex,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B8C7DC",
                DividerHex: "#0B1018",
                IsLight: false,
                AlternatingIconSegments: false)
        };
    }

    public static bool IsBrightHex(string hex)
    {
        try
        {
            string h = hex.TrimStart('#');
            if (h.Length == 8) h = h[2..];
            if (h.Length != 6) return false;
            int r = Convert.ToInt32(h[0..2], 16);
            int g = Convert.ToInt32(h[2..4], 16);
            int b = Convert.ToInt32(h[4..6], 16);
            double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            return lum >= 0.68;
        }
        catch { return false; }
    }

    public bool IsProcessAllowed(string? processName)
    {
        if (ActivationMode == AppActivationMode.Everywhere)
            return true;

        if (string.IsNullOrWhiteSpace(processName))
            return false;

        if (ActivationMode == AppActivationMode.XournalOnly)
            return processName.Equals("xournalpp", StringComparison.OrdinalIgnoreCase);

        return AllowedProcessNames.Any(p =>
            !string.IsNullOrWhiteSpace(p) &&
            NormalizeProcName(p).Equals(NormalizeProcName(processName), StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeProcName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];
        return trimmed;
    }

    public static AppSettings Load()
    {
        try
        {
            AppPaths.EnsureDirectories();
            if (!File.Exists(AppPaths.SettingsFile))
                return new AppSettings();

            var json = File.ReadAllText(AppPaths.SettingsFile);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts) ?? new AppSettings();
            if (loaded.AllowedProcessNames is null || loaded.AllowedProcessNames.Count == 0)
                loaded.AllowedProcessNames = ["xournalpp"];
            if (loaded.FirstButtonHidUsage == 0)
                loaded.FirstButtonHidUsage = 0x44;
            if (loaded.TopButtonHidUsage == 0)
                loaded.TopButtonHidUsage = 0x3C;
            if (loaded.TriggerGesture == StylusTriggerGesture.DoubleRightClick)
                loaded.TriggerGesture = StylusTriggerGesture.HoverShortPress;

            // Smooth upgrade from v1.5 legacy styles (if user had DaylightHighContrast, auto-switch ThemeMode to Light!)
            if (loaded.WheelStyle == WheelVisualStyle.DaylightHighContrast)
            {
                loaded.ThemeMode = AppThemeMode.Light;
                loaded.WheelStyle = WheelVisualStyle.SegmentedArc;
            }
            else if (loaded.WheelStyle == WheelVisualStyle.ClassicSegmented)
            {
                // Upgrade default users cleanly to the new v2.0 MinimalOpen default!
                loaded.WheelStyle = WheelVisualStyle.MinimalOpen;
            }
            else
            {
                loaded.WheelStyle = NormalizeWheelStyle(loaded.WheelStyle);
            }

            loaded.WheelAccentColorHex = InputSanitizer.SanitizeHexColor(loaded.WheelAccentColorHex, "#2574F5");
            return loaded;
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to load settings.json; using defaults", ex);
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            AppPaths.EnsureDirectories();
            var tmp = AppPaths.SettingsFile + ".tmp";
            var json = JsonSerializer.Serialize(this, JsonOpts);
            File.WriteAllText(tmp, json);
            File.Move(tmp, AppPaths.SettingsFile, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to save settings.json", ex);
        }
    }
}
