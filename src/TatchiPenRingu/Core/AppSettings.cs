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
    FirstBarrelButton,   // Front/lower barrel button (default: HID 0x44 BarrelSwitch, or auto-detected usage)
    BackEraserButton,    // Back/upper eraser button (HID 0x45 Eraser / 0x3C Invert / 0x5A SecondaryBarrel)
    BothButtons,         // Both barrel buttons pressed together
    AnyBarrelButton      // Either primary (0x44) or secondary (0x5A) barrel button
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StylusTriggerGesture
{
    HoverShortPress,     // Default: short press & release while hovering (Tip=0); tip contact cancels so writing & barrel-click stay untouched
    HoverHold,           // Press & hold while hovering for HoldTriggerMs
    HoverDoubleTap,      // Quickly double-tap the barrel button while hovering
    DoubleRightClick     // Legacy deserialization alias (auto-migrated to HoverShortPress for strictly stylus-only operation)
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WheelThemePreset
{
    IconStyle,            // Signature default: matte deep charcoal, brushed-silver segment accents, electric-blue active highlights
    ObsidianGraphite,     // Ultra-high-contrast pitch graphite, crisp titanium silver, luminous sky blue
    NordicSlate,          // Refined cool slate, satin platinum accents, cobalt indigo highlights
    HighContrastDaylight, // Accessible light porcelain dial, charcoal ink, deep cobalt highlights for bright environments
    Custom                // User-defined base, segment accent, and active highlight colors
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WheelSegmentStyle
{
    SegmentedArcs,  // Signature machined segmented radial arcs with brushed-silver outer ticks (Icon Style)
    SquircleTiles,  // Rounded squircle pads resting along a precision chassis ring
    MinimalOpen     // Clean open radial medallions without an outer chassis band
}

public readonly record struct WheelPalette(
    string BaseHex,
    string SurfaceHex,
    string BevelHex,
    string SegmentAccentHex,
    string ActiveHighlightHex,
    string TextPrimaryHex,
    string TextSecondaryHex,
    string DividerHex,
    bool IsLight);

public sealed class AppSettings
{
    // Startup & Strictly Stylus-Only Triggers
    public bool StartWithWindows { get; set; } = true;
    public bool TriggersEnabled { get; set; } = true;
    public StylusTriggerButton TriggerButton { get; set; } = StylusTriggerButton.FirstBarrelButton;
    public StylusTriggerGesture TriggerGesture { get; set; } = StylusTriggerGesture.HoverShortPress;
    public ushort FirstButtonHidUsage { get; set; } = 0x44; // Default MPP 2.0 BarrelSwitch (auto-calibratable via Live Tester)
    public bool EnableFallbackHotkey { get; set; } = true; // Ctrl+Alt+Space keyboard accessibility shortcut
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
    public int SubRingHoverDelayMs { get; set; } = 90;

    // Wheel Visual Customizations (Icon Style default)
    public WheelThemePreset WheelTheme { get; set; } = WheelThemePreset.IconStyle;
    public WheelSegmentStyle SegmentStyle { get; set; } = WheelSegmentStyle.SegmentedArcs;
    public string WheelBaseHex { get; set; } = "#161B23";
    public string WheelSegmentAccentHex { get; set; } = "#C8D3E0";
    public string WheelActiveHighlightHex { get; set; } = "#1E90FF";
    public string ThemeAccentHex { get; set; } = "#1E90FF";
    public double RingScale { get; set; } = 1.05;
    public double RingOpacity { get; set; } = 0.97;
    public bool ShowTooltips { get; set; } = true;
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
        return WheelTheme switch
        {
            WheelThemePreset.ObsidianGraphite => new WheelPalette(
                BaseHex: "#0D1017",
                SurfaceHex: "#161C27",
                BevelHex: "#4B596E",
                SegmentAccentHex: "#E2E8F0",
                ActiveHighlightHex: "#38BDF8",
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#CBD5E1",
                DividerHex: "#080B10",
                IsLight: false),

            WheelThemePreset.NordicSlate => new WheelPalette(
                BaseHex: "#1D2533",
                SurfaceHex: "#273144",
                BevelHex: "#64748B",
                SegmentAccentHex: "#DCE4EF",
                ActiveHighlightHex: "#60A5FA",
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#CBD5E1",
                DividerHex: "#131924",
                IsLight: false),

            WheelThemePreset.HighContrastDaylight => new WheelPalette(
                BaseHex: "#F2F5FA",
                SurfaceHex: "#FFFFFF",
                BevelHex: "#64748B",
                SegmentAccentHex: "#334155",
                ActiveHighlightHex: "#005FCC",
                TextPrimaryHex: "#0F172A",
                TextSecondaryHex: "#334155",
                DividerHex: "#CBD5E1",
                IsLight: true),

            WheelThemePreset.Custom => BuildCustomPalette(),

            _ => new WheelPalette( // IconStyle (matches app icon: matte deep charcoal + brushed silver + electric blue)
                BaseHex: "#161B23",
                SurfaceHex: "#1F2632",
                BevelHex: "#556173",
                SegmentAccentHex: "#C8D3E0",
                ActiveHighlightHex: "#1E90FF",
                TextPrimaryHex: "#F8FAFC",
                TextSecondaryHex: "#B6C4D8",
                DividerHex: "#0C1016",
                IsLight: false)
        };
    }

    private WheelPalette BuildCustomPalette()
    {
        string baseHex = InputSanitizer.SanitizeHexColor(WheelBaseHex, "#161B23");
        string segHex = InputSanitizer.SanitizeHexColor(WheelSegmentAccentHex, "#C8D3E0");
        string actHex = InputSanitizer.SanitizeHexColor(WheelActiveHighlightHex, "#1E90FF");

        bool isLight = EstimateLuminance(baseHex) > 0.52;
        return new WheelPalette(
            BaseHex: baseHex,
            SurfaceHex: AdjustBrightness(baseHex, isLight ? 10 : 14),
            BevelHex: segHex,
            SegmentAccentHex: segHex,
            ActiveHighlightHex: actHex,
            TextPrimaryHex: isLight ? "#0F172A" : "#F8FAFC",
            TextSecondaryHex: isLight ? "#334155" : "#B8C6DA",
            DividerHex: isLight ? "#CBD5E1" : "#0B0E14",
            IsLight: isLight);
    }

    public static void ApplyPresetColorsToFields(AppSettings settings, WheelThemePreset preset)
    {
        settings.WheelTheme = preset;
        if (preset == WheelThemePreset.Custom) return;
        var p = settings.ResolveWheelPalette();
        settings.WheelBaseHex = p.BaseHex;
        settings.WheelSegmentAccentHex = p.SegmentAccentHex;
        settings.WheelActiveHighlightHex = p.ActiveHighlightHex;
        settings.ThemeAccentHex = p.ActiveHighlightHex;
    }

    private static double EstimateLuminance(string hex)
    {
        try
        {
            var h = hex.TrimStart('#');
            if (h.Length == 8) h = h[2..];
            int r = Convert.ToInt32(h[..2], 16);
            int g = Convert.ToInt32(h[2..4], 16);
            int b = Convert.ToInt32(h[4..6], 16);
            return (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
        }
        catch { return 0.1; }
    }

    private static string AdjustBrightness(string hex, int delta)
    {
        try
        {
            var h = hex.TrimStart('#');
            if (h.Length == 8) h = h[2..];
            int r = Math.Clamp(Convert.ToInt32(h[..2], 16) + delta, 0, 255);
            int g = Math.Clamp(Convert.ToInt32(h[2..4], 16) + delta, 0, 255);
            int b = Math.Clamp(Convert.ToInt32(h[4..6], 16) + delta, 0, 255);
            return $"#{r:X2}{g:X2}{b:X2}";
        }
        catch { return "#1F2632"; }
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
            if (loaded.TriggerGesture == StylusTriggerGesture.DoubleRightClick)
                loaded.TriggerGesture = StylusTriggerGesture.HoverShortPress;
            loaded.WheelBaseHex = InputSanitizer.SanitizeHexColor(loaded.WheelBaseHex, "#161B23");
            loaded.WheelSegmentAccentHex = InputSanitizer.SanitizeHexColor(loaded.WheelSegmentAccentHex, "#C8D3E0");
            loaded.WheelActiveHighlightHex = InputSanitizer.SanitizeHexColor(loaded.WheelActiveHighlightHex, "#1E90FF");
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
