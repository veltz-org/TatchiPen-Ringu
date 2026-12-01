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
    ClassicSegmented,     // Default: clean dark segmented ring with outer arc accent, center info circle & crisp icons
    IconStyle,            // Matches the flat 2D vector app icon: dark slate-navy base, matte light-gray & Color Wheel alternating segments
    PrecisionTiles,       // Rounded squircle pads resting on a slim structural dial ring
    DaylightHighContrast, // Accessible bright porcelain dial with dark charcoal ink & Color Wheel active accents
    MinimalOpen           // Clean frameless open radial medallions with maximum canvas visibility
}

public readonly record struct WheelPalette(
    string BaseHex,
    string SurfaceHex,
    string AltSegmentHex,
    string BevelHex,
    string SegmentAccentHex,
    string ActiveHighlightHex,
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

    // Stylus Trigger Sensitivity
    public int HoverShortPressMaxMs { get; set; } = 420;
    public int HoldTriggerMs { get; set; } = 220;
    public int DoubleTapWindowMs { get; set; } = 360;
    public int HoverHoldArmWindowMs { get; set; } = 480;
    public int SubRingHoverDelayMs { get; set; } = 85;

    // Wheel Visual Customizations — Unified Color Wheel Accent applies across ALL Wheel Styles automatically!
    public WheelVisualStyle WheelStyle { get; set; } = WheelVisualStyle.ClassicSegmented;
    public string WheelAccentColorHex { get; set; } = "#2574F5"; // Cobalt blue matching flat 2D vector icon
    public double RingScale { get; set; } = 1.05;
    public double RingOpacity { get; set; } = 0.97;
    public bool ShowCenterReadout { get; set; } = true;
    public bool ShowCompactLabels { get; set; } = false;
    public bool HighContrastBorders { get; set; } = false;
    public double AnimationSpeed { get; set; } = 1.0;
    public bool ReducedMotion { get; set; } = false;
    public bool MagneticPullEnabled { get; set; } = true;
    public double MagneticPullStrength { get; set; } = 0.72;

    // Hardware Touchscreen Palm Guard State
    public string? TouchScreenInstanceId { get; set; }
    public bool TouchLockWasActive { get; set; } = false;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public WheelPalette ResolveWheelPalette()
    {
        string accent = InputSanitizer.SanitizeHexColor(WheelAccentColorHex, "#2574F5");

        return WheelStyle switch
        {
            WheelVisualStyle.IconStyle => new WheelPalette(
                BaseHex: "#182232",            // Solid dark slate-navy matching flat 2D vector icon
                SurfaceHex: "#212F45",
                AltSegmentHex: "#2B3B54",
                BevelHex: "#4E6280",
                SegmentAccentHex: "#CBD5E1",   // Matte light gray outer arc
                ActiveHighlightHex: accent,    // Unified Color Wheel accent (default cobalt blue #2574F5)
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#C7D3E3",
                DividerHex: "#101723",
                IsLight: false,
                AlternatingIconSegments: true),

            WheelVisualStyle.PrecisionTiles => new WheelPalette(
                BaseHex: "#141922",
                SurfaceHex: "#1D2431",
                AltSegmentHex: "#1D2431",
                BevelHex: "#55647B",
                SegmentAccentHex: "#C5D0DF",
                ActiveHighlightHex: accent,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B8C6DA",
                DividerHex: "#0B0F15",
                IsLight: false,
                AlternatingIconSegments: false),

            WheelVisualStyle.DaylightHighContrast => new WheelPalette(
                BaseHex: "#F1F5FA",
                SurfaceHex: "#FFFFFF",
                AltSegmentHex: "#E8EEF7",
                BevelHex: "#64748B",
                SegmentAccentHex: "#475569",
                ActiveHighlightHex: accent,
                TextPrimaryHex: "#0F172A",
                TextSecondaryHex: "#334155",
                DividerHex: "#CBD5E1",
                IsLight: true,
                AlternatingIconSegments: false),

            WheelVisualStyle.MinimalOpen => new WheelPalette(
                BaseHex: "#141922",
                SurfaceHex: "#1B222F",
                AltSegmentHex: "#1B222F",
                BevelHex: "#55647B",
                SegmentAccentHex: "#CBD5E1",
                ActiveHighlightHex: accent,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#C0CDE0",
                DividerHex: "#0C1016",
                IsLight: false,
                AlternatingIconSegments: false),

            _ => new WheelPalette( // ClassicSegmented (Default: clean dark segmented ring with outer arc accent & center info circle)
                BaseHex: "#161B23",
                SurfaceHex: "#202734",
                AltSegmentHex: "#202734",
                BevelHex: "#556276",
                SegmentAccentHex: "#C8D3E0",
                ActiveHighlightHex: accent,
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B8C6DA",
                DividerHex: "#0D1117",
                IsLight: false,
                AlternatingIconSegments: false)
        };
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
