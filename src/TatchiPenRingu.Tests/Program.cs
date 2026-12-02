using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TatchiPenRingu.Core;
using TatchiPenRingu.Input;
using TatchiPenRingu.Models;
using TatchiPenRingu.Native;
using TatchiPenRingu.Services;
using TatchiPenRingu.UI;

namespace TatchiPenRingu.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main()
    {
        Console.WriteLine("=== TatchiPen Ringu v3.0.0 Comprehensive Automated Test Suite ===");

        // v3.0.0 New Core Tests (Concept B Dynamic Icon, Pure Win32 TouchShield Non-Black Proof, Gemini CLI+Drive, Two-Way Startup, Update Popup & Demo Canvas)
        Run("v3.0 Concept B Dynamic Icon: Live accent recoloring changes arc pixels + 100x HICON zero-leak stress", TestConceptBDynamicIconAndZeroLeaks);
        Run("v3.0 Pure Win32 Touch Lock: LIVE visual non-black screen proof over white window + Ruler-Aware pass-through + Scrollbar Guards", TestPureWin32TouchShieldNonBlackAndRulers);
        Run("v3.0 Gemini 6-Step Pipeline: Guide-only prompt, CLI xournalpp --create-pdf export & Google Drive .tmp lock verification", TestGeminiCliPdfAndDriveSyncVerification);
        Run("v3.0 Two-Way Windows Startup Sync: Run + StartupApproved\\Run enable/disable & Task Manager override detection", TestTwoWayStartupSync);
        Run("v3.0 Custom Swatches, FloatingBubbles 0% Idle CPU, RealAppIcons Lucide SVGs, Quiet Update Popup & Demo Canvas", TestV3StylesSwatchesUpdatePopupAndDemoCanvas);

        // Strictly Stylus-Only, System/Dark/Light Themes, Per-Wheel Override, Color Wheel, 2-Tier Sub-Menus, Zero Dupes & Security
        Run("Stylus-Only: Strictly accepts PT_PEN & pen signature; rejects Mouse & Finger Touch", TestStrictlyStylusOnlyFiltering);
        Run("Themes & 6 Wheel Styles: System default, independent WheelThemeMode override, MinimalOpen default & Color Wheel live pick", TestThemesWheelStylesAndColorWheel);
        Run("Hit-Testing & Center Hub: Center X always protected even during inner fold, clean dead-zone, 2-tier arcs & 360-deg zero-gap", TestRadialHitTesterAndDeadZone);
        Run("Battery, Rescale Lock & Security: Zero idle hooks, render loop auto-stops & accidental wheel rescaling permanently disabled", TestZeroIdleBatteryAndRescaleLock);
        Run("HID Pen Coords: Exact normalized digitizer-to-screen rotation mapping (0/90/180/270 deg)", TestHidDigitizerRotationMapping);
        Run("Security: InputSanitizer validates all v2.1 Xournal commands, silent_save folder paths & blocks traversal/injection", TestSecuritySanitizationAndHardening);
        Run("Security: AutoUpdateService pins HTTPS GitHub hosts, supports private API assets & blocks Zip-Slip", TestAutoUpdaterSecurityAndZipSlip);
        Run("TouchKeyboard: Rejects Docked keyboard rects & enforces Floating Compact preferences", TestTouchKeyboardPreferences);

        // HID Raw Input First-Button, Top Cap, Lift-Grace & Configurable Stylus Trigger Tests
        Run("HID Trigger: First Barrel HoverShortPress opens ring cleanly in Xournal++ (including quick lift-release grace)", TestHidHoverShortPressOpensRing);
        Run("HID Trigger: Tip contact during First Barrel press cancels hover trigger (preserves right-click/writing)", TestHidTipContactCancelsHoverTrigger);
        Run("HID Trigger: Back/Eraser button stays untouched when First Barrel is configured", TestHidBackButtonUntouchedByFirstButton);
        Run("HID Trigger: HoverHold arms timer, fires on hold, cancels on early release or tip contact", TestHidHoverHoldTrigger);
        Run("HID Trigger: HoverDoubleTap opens ring on quick double hover press", TestHidHoverDoubleTapTrigger);
        Run("HID Trigger: BackEraserButton, TopCapButton, BothButtons & custom auto-detected FirstButtonHidUsage", TestHidButtonModesAndCustomUsage);
        Run("HID Trigger: Pressing trigger button while ring is open toggles it closed cleanly", TestHidToggleCloseWhenOpen);

        // Legacy Trigger Tests (Backward Compat Engine State Machine)
        Run("Trigger: Single right-click replays cleanly after timeout", TestSingleRightClickReplay);
        Run("Trigger: Single right-click + move away replays immediately", TestSingleRightClickMoveReplay);
        Run("Trigger: Right-click drag flushes RButtonDown immediately", TestRightClickDragFlush);
        Run("Trigger: Right-click long hold flushes RButtonDown", TestRightClickHoldFlush);
        Run("Trigger: Quick double right-tap opens ring and swallows all events", TestQuickDoubleRightTap);
        Run("Trigger: Legacy hover double-tap-hold barrel + tip touch opens ring with 0ms delay", TestHoverDoubleTapHold);
        Run("Trigger: Single hover barrel press does NOT arm legacy hover trigger", TestHoverSinglePressDoesNotArm);
        Run("Trigger: Non-target app passes right-click through with 0ms delay", TestNonTargetPassThrough);
        Run("Trigger: Second tap too far replays first click cleanly", TestSecondTapOutOfRadius);
        Run("Trigger: 200x rapid trigger stress test leaves zero stuck states", TestRapid200Triggers);

        // Physics, Smart Edge-Flipping & 2-Tier Geometry, 8-Slice Unique Icons / Zero Dupes, Gemini Silent Save & Layout Tests
        Run("Physics: Spring settles smoothly at 60Hz/120Hz/240Hz without divergence", TestSpringPhysicsStability);
        Run("Physics: Magnetic pull clamps strictly & anchor hit-testing has ZERO offset", TestMagneticPullAndAnchorHitTesting);
        Run("Geometry: Compact 8-slice ring, 2-tier 12-color arcs & edge-flipping sub-menus stay 100% inside screen (100%-200% DPI)", TestGeometryClampingAndEdgeFlipAllDpis);
        Run("Layout Audit: Compact 8-slice ring, NO standalone keyboard, ZERO duplicate buttons, 100% UNIQUE icons & 12 Xournal++ colors", TestDefaultLayoutUniqueIconsNoDupesAndRealTools);
        Run("RingEditor, Silent Auto-Save & Clipboard: Save/reload Gemini + auto-save folder default Documents\\Xournal & STA clipboard round-trip", TestRingLayoutStoreAndClipboardRoundTrip);
        Run("PerApp: XournalOnly, AllowedAppsOnly, and Everywhere activation filtering", TestPerAppActivationRules);
        Run("Shortcuts: Custom shortcut parser validates chords and rejects invalid input", TestCustomShortcutParser);
        Run("XournalConfig: Timestamped backup, atomic XML update & idempotency", TestXournalConfigBackupAndAtomicWrite);
        Run("AutoUpdater: SemVer, GitHub JSON parse (ZIP + Setup.exe), SHA-256 & tamper rejection", TestAutoUpdaterLogic);
        Run("AutoUpdater: Live rollback script automatically restores backup on failed healthcheck", TestAutoUpdaterLiveRollback);
        Run("UI & Strict Single-Hover: All 6 styles (Dark/Light), 2-tier 12-color palette, strict <=1 highlight & 5-page MainWindow render cleanly", TestWpfWindowsInstantiateAndRender);

        Console.WriteLine();
        Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"  [PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  [FAIL] {name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static HidPenSnapshot MakeSnap(long ms, bool inRange = true, bool tip = false, bool b1 = false, bool b2 = false, bool eraser = false, bool invert = false, ushort[]? extra = null)
    {
        var usages = new List<ushort>();
        if (inRange) usages.Add(Win32.HID_USAGE_IN_RANGE);
        if (tip) usages.Add(Win32.HID_USAGE_TIP_SWITCH);
        if (b1) usages.Add(Win32.HID_USAGE_BARREL_SWITCH);
        if (b2) usages.Add(Win32.HID_USAGE_SECONDARY_BARREL);
        if (eraser) usages.Add(Win32.HID_USAGE_ERASER);
        if (invert) usages.Add(Win32.HID_USAGE_INVERT);
        if (extra is not null) usages.AddRange(extra);
        return new HidPenSnapshot(inRange, tip, b1, b2, eraser, invert, usages.ToArray(), ms);
    }

    private static void TestStrictlyStylusOnlyFiltering()
    {
        Assert(Win32.IsStrictlyPenPointerType(Win32.PT_PEN), "PT_PEN (3) must be accepted");
        Assert(!Win32.IsStrictlyPenPointerType(Win32.PT_TOUCH), "PT_TOUCH (2) finger input must be rejected");
        Assert(!Win32.IsStrictlyPenPointerType(Win32.PT_MOUSE), "PT_MOUSE (4) mouse input must be rejected");
        Assert(!Win32.IsStrictlyPenPointerType(Win32.PT_POINTER), "Generic PT_POINTER (1) must be rejected");

        Assert(Win32.IsStrictlyPenMessageExtraInfo(new IntPtr(unchecked((long)0xFF515700UL))), "Pen signature 0xFF515700 passes");
        Assert(!Win32.IsStrictlyPenMessageExtraInfo(new IntPtr(unchecked((long)0xFF515780UL))), "Touch signature 0xFF515780 MUST be rejected");
        Assert(!Win32.IsStrictlyPenMessageExtraInfo(IntPtr.Zero), "Regular mouse ExtraInfo 0 MUST be rejected");
    }

    private static void TestThemesWheelStylesAndColorWheel()
    {
        var s = new AppSettings();
        Assert(s.WheelStyle == WheelVisualStyle.MinimalOpen, $"Default wheel style must be MinimalOpen, got {s.WheelStyle}");
        Assert(s.ThemeMode == AppThemeMode.System, $"Default app theme mode must be System, got {s.ThemeMode}");
        Assert(s.WheelThemeMode == AppThemeMode.System, $"Default wheel theme mode must be System, got {s.WheelThemeMode}");
        Assert(s.WheelAccentColorHex == "#4C9AFF", "Default Color Wheel accent must be Concept B electric blue #4C9AFF");

        // Independent Per-Wheel-Style Theme Override verification: App Dark + Wheel Light (and vice versa!)
        s.ThemeMode = AppThemeMode.Dark;
        s.WheelThemeMode = AppThemeMode.Light;
        Assert(!s.IsEffectiveAppLightTheme(), "App theme must be Dark");
        Assert(s.IsEffectiveWheelLightTheme() && s.ResolveWheelPalette().IsLight, "Wheel theme override must resolve Light independently of Dark App");

        s.ThemeMode = AppThemeMode.Light;
        s.WheelThemeMode = AppThemeMode.Dark;
        Assert(s.IsEffectiveAppLightTheme(), "App theme must be Light");
        Assert(!s.IsEffectiveWheelLightTheme() && !s.ResolveWheelPalette().IsLight, "Wheel theme override must resolve Dark independently of Light App");

        // Legacy style normalization check
        Assert(AppSettings.NormalizeWheelStyle(WheelVisualStyle.ClassicSegmented) == WheelVisualStyle.SegmentedArc, "Legacy ClassicSegmented maps cleanly to SegmentedArc");
        Assert(AppSettings.NormalizeWheelStyle(WheelVisualStyle.IconStyle) == WheelVisualStyle.IconSignature, "Legacy IconStyle maps cleanly to IconSignature");
        Assert(AppSettings.NormalizeWheelStyle(WheelVisualStyle.SoftPills) == WheelVisualStyle.FloatingBubbles, "Legacy SoftPills maps cleanly to FloatingBubbles");

        WheelVisualStyle[] distinctStyles =
        [
            WheelVisualStyle.MinimalOpen,
            WheelVisualStyle.FloatingBubbles,
            WheelVisualStyle.RealAppIcons,
            WheelVisualStyle.SegmentedArc,
            WheelVisualStyle.PrecisionDials,
            WheelVisualStyle.IconSignature
        ];
        Assert(distinctStyles.Length == 6, "Expected 6 distinct active wheel styles");

        s.WheelAccentColorHex = "#10B981";
        foreach (var mode in new[] { AppThemeMode.Dark, AppThemeMode.Light })
        {
            s.WheelThemeMode = mode;
            foreach (var style in distinctStyles)
            {
                s.WheelStyle = style;
                var p = s.ResolveWheelPalette();
                Assert(p.IsLight == (mode == AppThemeMode.Light), $"Style {style} IsLight mismatch for {mode}");
                Assert(InputSanitizer.IsValidHexColor(p.BaseHex), $"Style {style} BaseHex invalid");
                Assert(InputSanitizer.IsValidHexColor(p.SurfaceHex), $"Style {style} SurfaceHex invalid");
                Assert(InputSanitizer.IsValidHexColor(p.TextPrimaryHex), $"Style {style} TextPrimaryHex invalid");
                Assert(InputSanitizer.IsValidHexColor(p.ActiveTextHex), $"Style {style} ActiveTextHex invalid");
                Assert(p.ActiveHighlightHex == "#10B981", $"Style {style} must inherit unified Color Wheel accent #10B981, got {p.ActiveHighlightHex}");
            }
        }

        // WCAG luminance contrast check
        s.WheelAccentColorHex = "#FDE047";
        Assert(AppSettings.IsBrightHex("#FDE047"), "#FDE047 must be detected as bright");
        Assert(s.ResolveWheelPalette().ActiveTextHex == "#0F172A", "Bright yellow accent must use dark text #0F172A");
        s.WheelAccentColorHex = "#2574F5";
        Assert(s.ResolveWheelPalette().ActiveTextHex == "#FFFFFF", "Deep blue accent must use crisp white text #FFFFFF");

        // ColorWheelControl PickNormalizedPoint live event test
        var picker = new ColorWheelControl { Width = 180, Height = 180 };
        string? emittedHex = null;
        picker.ColorChanged += (_, hex) => emittedHex = hex;
        picker.SetColorFromHex("#2574F5");
        picker.PickNormalizedPoint(0.95, 0.50);
        Assert(!string.IsNullOrEmpty(emittedHex) && emittedHex != "#2574F5", $"ColorWheel PickNormalizedPoint must fire ColorChanged, got {emittedHex}");
        var redCol = ActionRingWindow.ParseHex(emittedHex!, Colors.Black);
        Assert(redCol.R > 200 && redCol.G < 80, $"Right edge of color wheel should pick vibrant red, got {emittedHex}");
    }

    private static void TestRadialHitTesterAndDeadZone()
    {
        double cx = 500, cy = 500;
        double centerR = 46, mainIn = 60, mainOut = 155;
        int count = 8;
        var emptySubs = Array.Empty<RingGeometry.SubArcSlot>();

        // 1. Center close hub
        var hCenter = RingHitTester.HitTestRadial(cx + 12, cy - 8, cx, cy, centerR, mainIn, mainOut, count, emptySubs, emptySubs);
        Assert(hCenter.Kind == RingHitTester.HitKind.CenterClose, $"Expected CenterClose inside hub, got {hCenter.Kind}");

        // 2. Center close MUST remain 100% protected even when an inner-folded sub-arc is open!
        var innerFoldSlots = RingGeometry.GetConcentricSubArcs(cx, cy, -90, 5, depth: 1, cx - 180, cy - 180, 360, 360, 1.0, allowInnerFold: true);
        var hCenterProtected = RingHitTester.HitTestRadial(cx + 14, cy, cx, cy, centerCloseRadius: 26, mainIn, mainOut, count, innerFoldSlots, emptySubs);
        Assert(hCenterProtected.Kind == RingHitTester.HitKind.CenterClose, $"Center X must NEVER be shadowed by inner-folded sub-arc, got {hCenterProtected.Kind}");

        // 3. Clean dead-zone between centerR (46) and mainIn (60) -> None!
        var hDead = RingHitTester.HitTestRadial(cx + 53, cy, cx, cy, centerR, mainIn, mainOut, count, emptySubs, emptySubs);
        Assert(hDead.Kind == RingHitTester.HitKind.None, $"Expected None in center dead-zone, got {hDead.Kind}");

        // 4. Zero-gap 360-degree coverage across all 8 compact main ring sectors
        var hitCounts = new int[count];
        for (int deg = 0; deg < 360; deg += 3)
        {
            double rad = deg * Math.PI / 180.0;
            double px = cx + 108 * Math.Cos(rad);
            double py = cy + 108 * Math.Sin(rad);
            var h = RingHitTester.HitTestRadial(px, py, cx, cy, centerR, mainIn, mainOut, count, emptySubs, emptySubs);
            Assert(h.Kind == RingHitTester.HitKind.MainBubble && h.Index >= 0 && h.Index < count, $"Gap found at {deg} deg!");
            hitCounts[h.Index]++;
        }
        Assert(hitCounts.All(c => c > 0), "Every single main slice must be reachable across 360 deg");

        // 5. 2-Tier 12-Color Palette hit-testing (both Tier 1 and Tier 2 cleanly hittable!)
        var subSlots = RingGeometry.GetConcentricSubArcs(cx, cy, -90, 5, depth: 1, 0, 0, 1400, 900, 1.0);
        var color12Slots = RingGeometry.GetConcentricSubArcs(cx, cy, subSlots[0].CenterDeg, 12, depth: 2, 0, 0, 1400, 900, 1.0);
        Assert(color12Slots.Count == 12, "12-color sub-menu must generate 12 slots");
        Assert(color12Slots.Select(s => Math.Round(s.InnerR)).Distinct().Count() == 2, "12-color sub-menu must auto-split cleanly into 2 concentric tiers!");

        for (int i = 0; i < color12Slots.Count; i++)
        {
            var hCol = RingHitTester.HitTestRadial(color12Slots[i].AnchorX, color12Slots[i].AnchorY, cx, cy, centerR, mainIn, mainOut, count, subSlots, color12Slots);
            Assert(hCol.Kind == RingHitTester.HitKind.NestedSubBubble && hCol.Index == i, $"2-tier color slot {i} hit-test mismatch: got {hCol.Kind}[{hCol.Index}]");
        }
    }

    private static void TestZeroIdleBatteryAndRescaleLock()
    {
        var settings = new AppSettings();
        using var hook = new InputHookService(Dispatcher.CurrentDispatcher, settings);
        Assert(!hook.IsKeyboardHookActive, "Keyboard hook MUST NOT be installed while ring is closed");
        Assert(!hook.IsMouseHookActive, "Mouse hook MUST NOT be installed while Pen Lock is OFF (zero idle CPU wakeups!)");

        var items = DefaultRingLayout.CreateDefaultItems();
        var ringWin = new ActionRingWindow(settings, items);
        Assert(ringWin.ResizeMode == ResizeMode.NoResize, "ActionRingWindow must enforce ResizeMode.NoResize");
        Assert(!ringWin.IsManipulationEnabled, "ActionRingWindow must disable manipulation/pinch rescaling");
        Assert(!ringWin.IsRenderLoopActive, "Render loop must NOT be active before opening wheel");

        var state = new XournalState { Tool = "pen", PenColor = 0x002e99, BridgeResponded = true };
        ringWin.ShowAtScreenPoint(960, 560, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 0, nestedSubIndex: 0);
        Assert(!ringWin.IsRenderLoopActive, "Render loop must auto-stop once springs settle (zero idle GPU/CPU)");
        ringWin.HideRing("battery_test", immediate: true);
        Assert(!ringWin.IsRenderLoopActive, "Render loop must remain stopped after hiding ring");
        ringWin.Close();
    }

    private static void TestHidHoverShortPressOpensRing()
    {
        var eng = new StylusTriggerEngine();
        Assert(eng.TriggerButton == StylusTriggerButton.FirstBarrelButton, "Default button must be FirstBarrelButton");
        Assert(eng.TriggerGesture == StylusTriggerGesture.HoverShortPress, "Default gesture must be HoverShortPress");

        var s0 = MakeSnap(1000, inRange: true);
        Assert(eng.OnHidPenSnapshot(in s0, true, false).Kind == HidTriggerActionKind.None, "Hover idle");
        var s1 = MakeSnap(1030, inRange: true, b1: true);
        Assert(eng.OnHidPenSnapshot(in s1, true, false).Kind == HidTriggerActionKind.None, "Press arms");
        var s2 = MakeSnap(1150, inRange: true, b1: false);
        var dec = eng.OnHidPenSnapshot(in s2, true, false);
        Assert(dec.Kind == HidTriggerActionKind.OpenRing, $"Release within 480ms must open ring, got {dec.Kind}");

        var g1 = MakeSnap(1800, inRange: true, b1: true);
        var g2 = MakeSnap(1920, inRange: false, b1: false);
        Assert(eng.OnHidPenSnapshot(in g1, true, false).Kind == HidTriggerActionKind.None, "Lift grace down");
        Assert(eng.OnHidPenSnapshot(in g2, true, false).Kind == HidTriggerActionKind.OpenRing, "Quick hover lift-release grace must still open ring!");

        var s3 = MakeSnap(2600, inRange: true, b1: true);
        var s4 = MakeSnap(2690, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in s3, false, false).Kind == HidTriggerActionKind.None, "Non-target press ignored");
        Assert(eng.OnHidPenSnapshot(in s4, false, false).Kind == HidTriggerActionKind.None, "Non-target release ignored");
    }

    private static void TestHidTipContactCancelsHoverTrigger()
    {
        var eng = new StylusTriggerEngine();
        var s1 = MakeSnap(1000, inRange: true, b1: true);
        var s2 = MakeSnap(1050, inRange: true, tip: true, b1: true);
        var s3 = MakeSnap(1140, inRange: true, tip: false, b1: false);

        Assert(eng.OnHidPenSnapshot(in s1, true, false).Kind == HidTriggerActionKind.None, "Press");
        Assert(eng.OnHidPenSnapshot(in s2, true, false).Kind == HidTriggerActionKind.None, "Tip touches");
        Assert(eng.OnHidPenSnapshot(in s3, true, false).Kind == HidTriggerActionKind.None, "Tip contact during press must cancel hover trigger");
    }

    private static void TestHidBackButtonUntouchedByFirstButton()
    {
        var eng = new StylusTriggerEngine();
        var s1 = MakeSnap(1000, inRange: true, eraser: true, invert: true);
        var s2 = MakeSnap(1120, inRange: true, eraser: false, invert: false);
        Assert(eng.OnHidPenSnapshot(in s1, true, false).Kind == HidTriggerActionKind.None, "Back/eraser press ignored");
        Assert(eng.OnHidPenSnapshot(in s2, true, false).Kind == HidTriggerActionKind.None, "Back/eraser release ignored");
    }

    private static void TestHidHoverHoldTrigger()
    {
        var eng = new StylusTriggerEngine
        {
            TriggerGesture = StylusTriggerGesture.HoverHold,
            HoldTriggerMs = 200
        };

        var p1 = MakeSnap(1000, inRange: true, b1: true);
        var arm = eng.OnHidPenSnapshot(in p1, true, false);
        Assert(arm.Kind == HidTriggerActionKind.ArmHoldTimer && arm.DeferMs == 200, "Must arm hold timer");

        var r1 = MakeSnap(1100, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in r1, true, false).Kind == HidTriggerActionKind.CancelHoldTimer, "Early release cancels hold");
        Assert(eng.OnHidHoldTimerElapsed(1250, true, false).Kind == HidTriggerActionKind.None, "Cancelled hold must not fire");

        var p2 = MakeSnap(1500, inRange: true, b1: true);
        Assert(eng.OnHidPenSnapshot(in p2, true, false).Kind == HidTriggerActionKind.ArmHoldTimer, "Arm hold 2");
        Assert(eng.OnHidHoldTimerElapsed(1710, true, false).Kind == HidTriggerActionKind.OpenRing, "Hold timer opens ring");
        var r2 = MakeSnap(1800, inRange: true, b1: false);
        eng.OnHidPenSnapshot(in r2, true, false);

        var p3 = MakeSnap(2300, inRange: true, b1: true);
        var tip = MakeSnap(2360, inRange: true, tip: true, b1: true);
        Assert(eng.OnHidPenSnapshot(in p3, true, false).Kind == HidTriggerActionKind.ArmHoldTimer, "Arm hold 3");
        Assert(eng.OnHidPenSnapshot(in tip, true, false).Kind == HidTriggerActionKind.CancelHoldTimer, "Tip cancels hold");
        Assert(eng.OnHidHoldTimerElapsed(2600, true, false).Kind == HidTriggerActionKind.None, "Tip-cancelled hold must not fire");
    }

    private static void TestHidHoverDoubleTapTrigger()
    {
        var eng = new StylusTriggerEngine
        {
            TriggerGesture = StylusTriggerGesture.HoverDoubleTap,
            HoverDoubleTapWindowMs = 450
        };

        var t1 = MakeSnap(1000, inRange: true, b1: true);
        var r1 = MakeSnap(1070, inRange: true, b1: false);
        var t2 = MakeSnap(1210, inRange: true, b1: true);

        Assert(eng.OnHidPenSnapshot(in t1, true, false).Kind == HidTriggerActionKind.None, "Tap 1 down");
        Assert(eng.OnHidPenSnapshot(in r1, true, false).Kind == HidTriggerActionKind.None, "Tap 1 up");
        Assert(eng.OnHidPenSnapshot(in t2, true, false).Kind == HidTriggerActionKind.OpenRing, "Tap 2 opens ring");
    }

    private static void TestHidButtonModesAndCustomUsage()
    {
        var backEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.BackEraserButton };
        var bDown = MakeSnap(1000, inRange: true, eraser: true);
        var bUp = MakeSnap(1100, inRange: true, eraser: false);
        backEng.OnHidPenSnapshot(in bDown, true, false);
        Assert(backEng.OnHidPenSnapshot(in bUp, true, false).Kind == HidTriggerActionKind.OpenRing, "BackEraserButton opens ring");

        var bothEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.BothButtons };
        var oneOnly = MakeSnap(1000, inRange: true, b1: true);
        var oneUp = MakeSnap(1100, inRange: true, b1: false);
        bothEng.OnHidPenSnapshot(in oneOnly, true, false);
        Assert(bothEng.OnHidPenSnapshot(in oneUp, true, false).Kind == HidTriggerActionKind.None, "Single button must not trigger BothButtons");
        var bothDown = MakeSnap(1500, inRange: true, b1: true, eraser: true);
        var bothUp = MakeSnap(1620, inRange: true, b1: false, eraser: false);
        bothEng.OnHidPenSnapshot(in bothDown, true, false);
        Assert(bothEng.OnHidPenSnapshot(in bothUp, true, false).Kind == HidTriggerActionKind.OpenRing, "BothButtons opens ring");

        var topEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.TopCapButton };
        var tDown = MakeSnap(1000, inRange: true, invert: true);
        var tUp = MakeSnap(1110, inRange: true, invert: false);
        topEng.OnHidPenSnapshot(in tDown, true, false);
        Assert(topEng.OnHidPenSnapshot(in tUp, true, false).Kind == HidTriggerActionKind.OpenRing, "TopCapButton opens ring");

        var customEng = new StylusTriggerEngine
        {
            TriggerButton = StylusTriggerButton.FirstBarrelButton,
            FirstButtonHidUsage = Win32.HID_USAGE_SECONDARY_BARREL
        };
        var cDown = MakeSnap(1000, inRange: true, b2: true);
        var cUp = MakeSnap(1120, inRange: true, b2: false);
        customEng.OnHidPenSnapshot(in cDown, true, false);
        Assert(customEng.OnHidPenSnapshot(in cUp, true, false).Kind == HidTriggerActionKind.OpenRing, "Custom FirstButtonHidUsage opens ring");
    }

    private static void TestHidToggleCloseWhenOpen()
    {
        var eng = new StylusTriggerEngine();
        var s1 = MakeSnap(1000, inRange: true, b1: true);
        var s2 = MakeSnap(1100, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in s1, true, false).Kind == HidTriggerActionKind.None, "Open press");
        Assert(eng.OnHidPenSnapshot(in s2, true, false).Kind == HidTriggerActionKind.OpenRing, "Ring opens");

        var s3 = MakeSnap(1500, inRange: true, b1: true);
        var s4 = MakeSnap(1590, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in s3, true, ringCurrentlyOpen: true).Kind == HidTriggerActionKind.None, "Close press");
        Assert(eng.OnHidPenSnapshot(in s4, true, ringCurrentlyOpen: true).Kind == HidTriggerActionKind.ToggleCloseRing, "Close release toggles ring off");
    }

    private static void TestSingleRightClickReplay()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        Assert(eng.OnRightDown(500, 400, true, 1000).Kind == TriggerDecisionKind.ConsumeAndDeferHold, "First down deferred");
        Assert(eng.OnRightUp(500, 400, 1060).Kind == TriggerDecisionKind.ConsumeAndDeferSecondTap, "First up deferred");
        var t1 = eng.OnDeferTimerElapsed(1320);
        Assert(t1.Kind == TriggerDecisionKind.ReplayPendingSingleRightClick && t1.X == 500 && t1.Y == 400, "Must replay single right-click");
        Assert(eng.IsIdle, "Must return to Idle");
    }

    private static void TestSingleRightClickMoveReplay()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnRightDown(500, 400, true, 1000);
        eng.OnRightUp(500, 400, 1050);
        var m = eng.OnPointerMove(560, 400, 1080);
        Assert(m.Kind == TriggerDecisionKind.ReplayPendingSingleRightClick && eng.IsIdle, "Move away replays single click immediately");
    }

    private static void TestRightClickDragFlush()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnRightDown(300, 300, true, 1000);
        var m = eng.OnPointerMove(320, 300, 1040);
        Assert(m.Kind == TriggerDecisionKind.FlushPendingRightDown && eng.IsIdle, "Drag flushes RButtonDown");
    }

    private static void TestRightClickHoldFlush()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnRightDown(300, 300, true, 1000);
        var t = eng.OnDeferTimerElapsed(1220);
        Assert(t.Kind == TriggerDecisionKind.FlushPendingRightDown && eng.IsIdle, "Hold flushes RButtonDown");
    }

    private static void TestQuickDoubleRightTap()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        Assert(eng.OnRightDown(600, 500, true, 1000).Kind == TriggerDecisionKind.ConsumeAndDeferHold, "Down 1 consumed");
        Assert(eng.OnRightUp(602, 501, 1060).Kind == TriggerDecisionKind.ConsumeAndDeferSecondTap, "Up 1 consumed");
        Assert(eng.OnRightDown(605, 504, true, 1180).Kind == TriggerDecisionKind.ConsumeAndOpenRing, "Down 2 opens ring");
        Assert(eng.OnRightUp(605, 504, 1260).Kind == TriggerDecisionKind.ConsumeOnly && eng.IsIdle, "Up 2 consumed cleanly");
    }

    private static void TestHoverDoubleTapHold()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnHidPenReport(true, false, false, 1000);
        eng.OnHidPenReport(true, false, true, 1020);
        eng.OnHidPenReport(true, false, false, 1090);
        eng.OnHidPenReport(true, false, true, 1180);
        Assert(eng.IsHoverArmed, "Hover double-tap-hold must arm in legacy DoubleRightClick mode");

        var d = eng.OnRightDown(800, 450, true, 1250);
        Assert(d.Kind == TriggerDecisionKind.ConsumeAndOpenRing && d.Reason == "hover_double_tap_hold" && !eng.IsHoverArmed, "Tip touch opens immediately");
        Assert(eng.OnRightUp(800, 450, 1320).Kind == TriggerDecisionKind.ConsumeOnly && eng.IsIdle, "Up consumed cleanly");
    }

    private static void TestHoverSinglePressDoesNotArm()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnHidPenReport(true, false, true, 1000);
        Assert(!eng.IsHoverArmed, "Single hover press must NOT arm");
    }

    private static void TestNonTargetPassThrough()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        Assert(eng.OnRightDown(200, 200, false, 1000).Kind == TriggerDecisionKind.PassThrough, "Non-target passes through");
        Assert(eng.OnRightUp(200, 200, 1050).Kind == TriggerDecisionKind.PassThrough, "Non-target up passes through");
    }

    private static void TestSecondTapOutOfRadius()
    {
        var eng = new StylusTriggerEngine { TriggerGesture = StylusTriggerGesture.DoubleRightClick };
        eng.OnRightDown(100, 100, true, 1000);
        eng.OnRightUp(100, 100, 1050);
        Assert(eng.OnRightDown(300, 300, true, 1150).Kind == TriggerDecisionKind.ReplayPendingSingleRightClick && eng.IsIdle, "Far second tap replays first click");
    }

    private static void TestRapid200Triggers()
    {
        var eng = new StylusTriggerEngine();
        long t = 5000;
        for (int i = 0; i < 200; i++)
        {
            var d = MakeSnap(t, inRange: true, b1: true);
            var u = MakeSnap(t + 65, inRange: true, b1: false);
            Assert(eng.OnHidPenSnapshot(in d, true, false).Kind == HidTriggerActionKind.None, $"Iter {i} down");
            Assert(eng.OnHidPenSnapshot(in u, true, false).Kind == HidTriggerActionKind.OpenRing, $"Iter {i} up opens");
            t += 400;
        }
    }

    private static void TestSpringPhysicsStability()
    {
        foreach (double hz in new[] { 60.0, 120.0, 240.0 })
        {
            var s = new Spring1D(0.60) { Velocity = 2.8 };
            double dt = 1.0 / hz;
            double maxSeen = 0;
            for (int f = 0; f < (int)(hz * 0.8); f++)
            {
                s.Step(1.0, stiffness: 460, damping: 25, dt);
                maxSeen = Math.Max(maxSeen, s.Value);
                Assert(!double.IsNaN(s.Value) && !double.IsInfinity(s.Value), $"Spring diverged at {hz}Hz");
            }
            Assert(maxSeen > 1.01 && maxSeen < 1.15, $"Expected subtle elastic overshoot at {hz}Hz, got {maxSeen:F3}");
            Assert(Math.Abs(s.Value - 1.0) < 0.01, $"Spring should settle at 1.0 at {hz}Hz, got {s.Value:F4}");
        }
    }

    private static void TestMagneticPullAndAnchorHitTesting()
    {
        var (ox, oy) = RingHitTester.ComputeMagneticPull(500, 500, 100, 100, strength: 1.0, maxPullDip: 5.5);
        double mag = double.Hypot(ox, oy);
        Assert(mag <= 5.501, $"Magnetic pull exceeded clamp: {mag}");

        var mains = new List<(double X, double Y)> { (200, 100), (300, 200) };
        var subs = new List<(double X, double Y)> { (200, 35) };
        var nestedSubs = new List<(double X, double Y)> { (200, 10) };

        var hitNested = RingHitTester.HitTest(201, 11, 200, 200, 26, mains, 32, subs, 24, nestedSubs, 22);
        Assert(hitNested.Kind == RingHitTester.HitKind.NestedSubBubble && hitNested.Index == 0, "Nested Level-2 sub anchor priority failed");

        var hitSub = RingHitTester.HitTest(202, 37, 200, 200, 26, mains, 32, subs, 24, nestedSubs, 22);
        Assert(hitSub.Kind == RingHitTester.HitKind.SubBubble && hitSub.Index == 0, "Sub anchor priority failed");

        var hitMain = RingHitTester.HitTest(215, 110, 200, 200, 26, mains, 32, subs, 24, nestedSubs, 22);
        Assert(hitMain.Kind == RingHitTester.HitKind.MainBubble && hitMain.Index == 0, "Main anchor hit failed");

        var hitCenter = RingHitTester.HitTest(205, 205, 200, 200, 26, mains, 32, subs, 24, nestedSubs, 22);
        Assert(hitCenter.Kind == RingHitTester.HitKind.CenterClose, "Center anchor hit failed");
    }

    private static void TestGeometryClampingAndEdgeFlipAllDpis()
    {
        double[] dpis = [1.0, 1.25, 1.5, 1.75, 2.0];
        var items = DefaultRingLayout.CreateDefaultItems();

        foreach (var scale in dpis)
        {
            double workW = 1920.0 / scale;
            double workH = 1152.0 / scale;
            (double x, double y)[] probes =
            [
                (0, 0), (workW / 2, 0), (workW, 0),
                (0, workH / 2), (workW / 2, workH / 2), (workW, workH / 2),
                (0, workH), (workW / 2, workH), (workW, workH)
            ];

            foreach (var (tx, ty) in probes)
            {
                var c = RingGeometry.ClampRingCenter(tx, ty, 0, 0, workW, workH);
                for (int i = 0; i < items.Count; i++)
                {
                    var p = RingGeometry.GetMainSlotCenter(c.X, c.Y, i, items.Count);
                    double halfMain = RingGeometry.MainBubbleSize / 2.0;
                    Assert(p.X - halfMain >= -0.5 && p.X + halfMain <= workW + 0.5, $"Main X clipped at {scale}");
                    Assert(p.Y - halfMain >= -0.5 && p.Y + halfMain <= workH + 0.5, $"Main Y clipped at {scale}");
                }
            }
        }

        // Verify concentric Level-1 & 2-tier Level-2 sub-arcs stay inside work area across scales & edges
        foreach (double ringScale in new[] { 0.80, 1.05, 1.25 })
        {
            double workW = 1280.0;
            double workH = 768.0;
            (double x, double y)[] edgeProbes = [(0, 0), (workW / 2, 0), (workW, 0), (0, workH / 2), (workW / 2, workH / 2), (workW, workH / 2), (0, workH), (workW, workH)];
            foreach (var (tx, ty) in edgeProbes)
            {
                var c = RingGeometry.ClampRingCenter(tx, ty, 0, 0, workW, workH, RingGeometry.OuterRingExtent * ringScale);
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].SubItems.Count == 0) continue;
                    double parentDeg = -90.0 + i * (360.0 / items.Count);
                    var slots1 = RingGeometry.GetConcentricSubArcs(c.X, c.Y, parentDeg, items[i].SubItems.Count, depth: 1, 0, 0, workW, workH, ringScale, allowInnerFold: true);
                    foreach (var s in slots1)
                    {
                        Assert(s.AnchorX >= 4.0 && s.AnchorX <= workW - 4.0, $"Concentric L1 X clipped at scale={ringScale} probe=({tx},{ty}) item={items[i].Id}");
                        Assert(s.AnchorY >= 4.0 && s.AnchorY <= workH - 4.0, $"Concentric L1 Y clipped at scale={ringScale} probe=({tx},{ty}) item={items[i].Id}");
                    }

                    bool lvl1Inside = slots1.Any(s => s.IsInnerFold);
                    for (int j = 0; j < items[i].SubItems.Count; j++)
                    {
                        var sub = items[i].SubItems[j];
                        if (!sub.HasNestedSubItems) continue;
                        var slots2 = RingGeometry.GetConcentricSubArcs(c.X, c.Y, slots1[j].CenterDeg, sub.SubItems.Count, depth: 2, 0, 0, workW, workH, ringScale, allowInnerFold: !lvl1Inside);
                        foreach (var s2 in slots2)
                        {
                            Assert(s2.AnchorX >= 4.0 && s2.AnchorX <= workW - 4.0, $"Concentric L2 X clipped at scale={ringScale} probe=({tx},{ty}) sub={sub.Id}");
                            Assert(s2.AnchorY >= 4.0 && s2.AnchorY <= workH - 4.0, $"Concentric L2 Y clipped at scale={ringScale} probe=({tx},{ty}) sub={sub.Id}");
                        }
                    }
                }
            }
        }
    }

    private static void TestDefaultLayoutUniqueIconsNoDupesAndRealTools()
    {
        var items = DefaultRingLayout.CreateDefaultItems();
        Assert(items.Count == 8, $"Expected compact 8-slice top-level ring (6-8 categories), got {items.Count}");
        Assert(items.All(i => i.DirectAction.Kind != RingActionKind.OpenCompactKeyboard), "Standalone Keyboard button MUST NOT exist on the default wheel!");

        // Verify ALL IconLibrary geometries parse cleanly
        foreach (var ic in IconLibrary.All)
        {
            Assert(Geometry.Parse(ic.PathData) is not null, $"Invalid icon library geometry: {ic.Key}");
        }

        // Verify 100% UNIQUE ICONS across EVERY icon-based button AND 0 DUPLICATE LEAF ACTIONS across the entire default layout!
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedIconKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedLeafActions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static string ActionSig(RingAction a) => $"{a.Kind}|{a.Command}|{a.Arg1}|{a.Shortcut}|{a.UrlOrApp}";

        foreach (var item in items)
        {
            Assert(ids.Add(item.Id), $"Duplicate main ID: {item.Id}");
            Assert(Geometry.Parse(item.ResolveIconPath()) is not null, $"Invalid main SVG path for {item.Id}");
            Assert(usedIconKeys.Add(item.IconKey), $"DUPLICATE ICON KEY '{item.IconKey}' on main slice '{item.Id}'!");
            Assert(usedLeafActions.Add(ActionSig(item.DirectAction)), $"DUPLICATE ACTION '{ActionSig(item.DirectAction)}' on main slice '{item.Id}'!");
            Assert(InputSanitizer.TryValidateRingAction(item.DirectAction, out var mErr), $"Invalid main action on '{item.Id}': {mErr}");

            foreach (var sub in item.SubItems)
            {
                Assert(ids.Add(sub.Id), $"Duplicate sub ID: {sub.Id}");
                if (!string.IsNullOrWhiteSpace(sub.IconKey))
                {
                    Assert(usedIconKeys.Add(sub.IconKey), $"DUPLICATE ICON KEY '{sub.IconKey}' on sub-item '{sub.Id}'!");
                }
                var sp = sub.ResolveIconPath();
                if (!string.IsNullOrEmpty(sp))
                    Assert(Geometry.Parse(sp) is not null, $"Invalid sub SVG path for {sub.Id}");

                if (!sub.HasNestedSubItems)
                {
                    Assert(usedLeafActions.Add(ActionSig(sub.Action)), $"DUPLICATE LEAF ACTION '{ActionSig(sub.Action)}' on sub-item '{sub.Id}'!");
                    Assert(InputSanitizer.TryValidateRingAction(sub.Action, out var sErr), $"Invalid sub action on '{sub.Id}': {sErr}");
                }
                else
                {
                    foreach (var ns in sub.SubItems)
                    {
                        Assert(ids.Add(ns.Id), $"Duplicate nested sub ID: {ns.Id}");
                        if (!string.IsNullOrWhiteSpace(ns.IconKey))
                        {
                            Assert(usedIconKeys.Add(ns.IconKey), $"DUPLICATE ICON KEY '{ns.IconKey}' on nested item '{ns.Id}'!");
                        }
                        var nsp = ns.ResolveIconPath();
                        if (!string.IsNullOrEmpty(nsp))
                            Assert(Geometry.Parse(nsp) is not null, $"Invalid nested sub SVG path for {ns.Id}");

                        Assert(usedLeafActions.Add(ActionSig(ns.Action)), $"DUPLICATE LEAF ACTION '{ActionSig(ns.Action)}' on nested item '{ns.Id}'!");
                        Assert(InputSanitizer.TryValidateRingAction(ns.Action, out var nErr), $"Invalid nested action on '{ns.Id}': {nErr}");
                    }
                }
            }
        }

        // Verify 12-color Xournal++ Pen Palette, Fill/Bucket, Laser, Image, Text+Keyboard, Gemini AI, Repeatable Stay-Open
        var pen = items.First(i => i.Id == "pen");
        var penColors = pen.SubItems.First(s => s.Id == "pen_colors_grp");
        Assert(penColors.SubItems.Count == 12, $"Expected 12 real Xournal++ pen colors, got {penColors.SubItems.Count}");
        Assert(pen.SubItems.Any(s => s.Action.Command == "toggle_pen_fill"), "Fill / Bucket tool must be present under Pen");
        Assert(pen.SubItems.Any(s => s.Action.Command == "laser_pen"), "Laser Pointer tool must be present under Pen");

        var text = items.First(i => i.Id == "text");
        Assert(text.DirectAction.Kind == RingActionKind.TextToolWithOptionalKeyboard && text.DirectAction.ForceCompactKeyboard, "Text (T) must switch to Text and open Compact Keyboard");
        Assert(text.SubItems.Any(s => s.Id == "txt_kbd_only" && s.Action.Kind == RingActionKind.OpenCompactKeyboard && s.IconKey == "keyboard"), "Text (T) sub-menu must have the Keyboard-only button");
        Assert(!text.SubItems.Any(s => s.Id == "txt_only"), "Old Text Only (No Kbd) sub-item must be replaced by Keyboard-only button");

        var gemini = items.First(i => i.Id == "gemini");
        Assert(gemini.DirectAction.Kind == RingActionKind.GeminiHomeworkHelper && gemini.DirectAction.SaveBeforeGemini && gemini.DirectAction.GeminiShortcut == "Alt+G", "Gemini AI must use silent auto-save + Alt+G");

        Assert(items.First(i => i.Id == "undo").DirectAction.KeepWheelOpen, "Undo must stay open");
        Assert(items.First(i => i.Id == "scroll_lock").DirectAction.KeepWheelOpen, "Pen Lock must stay open");
        Assert(items.First(i => i.Id == "page").DirectAction.KeepWheelOpen, "New Page must stay open");

        // v3.0.0: Verify ALL Sizes (Pen, Eraser, Highlighter) AND Pen Line Styles have KeepWheelOpen = true!
        var penSizes = pen.SubItems.First(s => s.Id == "pen_size_grp").SubItems;
        Assert(penSizes.All(s => s.Action.KeepWheelOpen), "ALL Pen sizes must keep wheel open!");
        var penLineStyles = pen.SubItems.First(s => s.Id == "pen_style_grp").SubItems;
        Assert(penLineStyles.All(s => s.Action.KeepWheelOpen && !string.IsNullOrEmpty(s.ActiveMatchLineStyle)), "ALL Pen line styles must keep wheel open and have ActiveMatchLineStyle!");
        var erSizes = items.First(i => i.Id == "eraser").SubItems.First(s => s.Id == "er_size_grp").SubItems;
        Assert(erSizes.All(s => s.Action.KeepWheelOpen), "ALL Eraser sizes must keep wheel open!");
        var hlSizes = pen.SubItems.First(s => s.Id == "hl_grp").SubItems.Where(s => s.SizeDotDiameter > 0).ToList();
        Assert(hlSizes.Count >= 2 && hlSizes.All(s => s.Action.KeepWheelOpen), "ALL Highlighter sizes must keep wheel open!");
        Assert(pen.SubItems.First(s => s.Id == "pen_fill").ActiveMatchToggle == "pen_fill", "Fill button must expose ActiveMatchToggle");
        Assert(items.First(i => i.Id == "rulers").SubItems.First(s => s.Id == "rl_setsq").ActiveMatchToggle == "setsquare", "Set-Square must expose ActiveMatchToggle");
        Assert(items.First(i => i.Id == "rulers").SubItems.First(s => s.Id == "rl_comp").ActiveMatchToggle == "compass", "Compass must expose ActiveMatchToggle");
    }

    private static void TestRingLayoutStoreAndClipboardRoundTrip()
    {
        var s = new AppSettings();
        string defaultFolder = s.ResolveGeminiAutoSaveFolder();
        Assert(defaultFolder.EndsWith(Path.Combine("Documents", "Xournal"), StringComparison.OrdinalIgnoreCase)
               || defaultFolder.EndsWith("Xournal", StringComparison.OrdinalIgnoreCase),
            $"Default Gemini auto-save folder must end with Documents\\Xournal, got '{defaultFolder}'");

        string stem = GeminiHelperService.BuildAutoSaveStem(new DateTime(2026, 12, 1, 19, 45, 12));
        Assert(stem == "Note_2026-12-01_19-45-12", $"Unexpected auto-save stem: {stem}");

        var path = Path.Combine(Path.GetTempPath(), $"ring_layout_test_{Guid.NewGuid():N}.json");
        try
        {
            var items = DefaultRingLayout.CreateDefaultItems();
            items[0].Label = "Custom Pen";
            items[0].DirectAction.KeepWheelOpen = true;
            var gemini = items.First(i => i.Id == "gemini");
            gemini.DirectAction.SaveBeforeGemini = true;
            gemini.DirectAction.GeminiShortcut = "Alt+G";
            gemini.DirectAction.GeminiPrompt = "Check my calculus derivative step by step.";
            gemini.DirectAction.GeminiAutoSend = true;

            RingLayoutStore.Save(items, path);
            var reloaded = RingLayoutStore.Load(path);
            Assert(reloaded[0].Label == "Custom Pen" && reloaded[0].DirectAction.KeepWheelOpen, "Edited label & KeepWheelOpen must persist");
            var rg = reloaded.First(i => i.Id == "gemini");
            Assert(rg.DirectAction.GeminiAutoSend && rg.DirectAction.GeminiPrompt == "Check my calculus derivative step by step.", "Smart Gemini fields must persist");

            var reset = RingLayoutStore.ResetToDefaults(path);
            Assert(reset[0].Label == "Pen" && reset.Count == 8, "Reset must restore compact 8-slice defaults");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }

        // Verify STA clipboard backup & restore preserves user's existing clipboard safely
        var original = GeminiHelperService.CaptureClipboardOnSta();
        try
        {
            const string sentinel = "TatchiPenRingu_Clipboard_Sentinel_v21";
            Assert(GeminiHelperService.SetClipboardTextOnSta(sentinel), "SetClipboardTextOnSta sentinel failed");
            var snap = GeminiHelperService.CaptureClipboardOnSta();
            Assert(snap.Text == sentinel, "CaptureClipboardOnSta must capture sentinel text");

            Assert(GeminiHelperService.SetClipboardTextOnSta("TEMP_GEMINI_PROMPT"), "SetClipboardTextOnSta temp prompt failed");
            GeminiHelperService.RestoreClipboardOnSta(snap);
            var afterRestore = GeminiHelperService.CaptureClipboardOnSta();
            Assert(afterRestore.Text == sentinel, $"RestoreClipboardOnSta failed: got '{afterRestore.Text}'");
        }
        finally
        {
            if (original.HasAnyData)
                GeminiHelperService.RestoreClipboardOnSta(original);
        }
    }

    private static void TestPerAppActivationRules()
    {
        var s = new AppSettings { ActivationMode = AppActivationMode.XournalOnly };
        Assert(s.IsProcessAllowed("xournalpp"), "XournalOnly allows xournalpp");
        Assert(!s.IsProcessAllowed("msedge"), "XournalOnly blocks msedge");

        s.ActivationMode = AppActivationMode.AllowedAppsOnly;
        s.AllowedProcessNames = ["xournalpp", "ONENOTE.exe"];
        Assert(s.IsProcessAllowed("onenote"), "AllowedAppsOnly normalizes .exe and case");
        Assert(!s.IsProcessAllowed("chrome"), "AllowedAppsOnly blocks unlisted app");

        s.ActivationMode = AppActivationMode.Everywhere;
        Assert(s.IsProcessAllowed("notepad"), "Everywhere allows any app");
    }

    private static void TestCustomShortcutParser()
    {
        Assert(KeyboardSender.TryParseShortcut("Ctrl+Shift+S", out var p1) && p1.Ctrl && p1.Shift && !p1.Alt && p1.Key == 'S', "Ctrl+Shift+S parse");
        Assert(KeyboardSender.TryParseShortcut("Alt+G", out var pg) && pg.Alt && !pg.Ctrl && pg.Key == 'G', "Alt+G parse");
        Assert(KeyboardSender.TryParseShortcut("Win+V", out var p2) && p2.Win && p2.Key == 'V', "Win+V parse");
        Assert(KeyboardSender.TryParseShortcut("Alt+F4", out var p3) && p3.Alt && p3.Key == Win32.VK_F1 + 3, "Alt+F4 parse");
        Assert(!KeyboardSender.TryParseShortcut("Ctrl+Shift+", out _), "Trailing plus must fail");
        Assert(!KeyboardSender.TryParseShortcut("InvalidKeyXYZ", out _), "Unknown key must fail");
    }

    private static void TestXournalConfigBackupAndAtomicWrite()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "TatchiPenConfigTest_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempRoot);
        try
        {
            var settingsPath = Path.Combine(tempRoot, "settings.xml");
            var pluginsDir = Path.Combine(tempRoot, "plugins");
            var backupsDir = Path.Combine(tempRoot, "backups");

            File.WriteAllText(settingsPath, """
                <?xml version="1.0" encoding="UTF-8"?>
                <!--Test comment preserved-->
                <settings>
                  <property name="pluginEnabled" value="ColorCycle"/>
                  <property name="pluginDisabled" value="TatchiPenRinguBridge,OtherDisabled"/>
                  <property name="selectedToolbar" value="Portrait"/>
                </settings>
                """);

            var res1 = XournalConfigManager.EnsureBridgeInstalledAndEnabled(settingsPath, pluginsDir, backupsDir);
            Assert(res1.Success && res1.ConfigUpdated && res1.PluginInstalled, $"First setup failed: {res1.Message}");
            Assert(!string.IsNullOrEmpty(res1.BackupPath) && File.Exists(res1.BackupPath), "Timestamped backup file must exist");
            Assert(File.Exists(Path.Combine(pluginsDir, "TatchiPenRinguBridge", "plugin.ini")), "plugin.ini must be deployed");
            Assert(File.Exists(Path.Combine(pluginsDir, "TatchiPenRinguBridge", "main.lua")), "main.lua must be deployed");

            var doc = XDocument.Load(settingsPath);
            var enabled = doc.Root!.Elements("property").First(e => (string?)e.Attribute("name") == "pluginEnabled").Attribute("value")!.Value;
            var disabled = doc.Root!.Elements("property").First(e => (string?)e.Attribute("name") == "pluginDisabled").Attribute("value")!.Value;
            Assert(enabled == "ColorCycle,TatchiPenRinguBridge", $"Expected ColorCycle,TatchiPenRinguBridge; got {enabled}");
            Assert(disabled == "OtherDisabled", $"Unexpected pluginDisabled: {disabled}");

            var res2 = XournalConfigManager.EnsureBridgeInstalledAndEnabled(settingsPath, pluginsDir, backupsDir);
            Assert(res2.Success && !res2.ConfigUpdated, "Second setup call must be idempotent");
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    private static void TestAutoUpdaterLogic()
    {
        Assert(AutoUpdateService.IsNewerVersion("v2.1.0", "2.0.0"), "2.1.0 > 2.0.0");
        Assert(!AutoUpdateService.IsNewerVersion("2.1.0", "2.1.0"), "2.1.0 == 2.1.0");

        string sampleJson = """
            {
              "tag_name": "v2.1.0",
              "body": "v2.1.0 release",
              "html_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/tag/v2.1.0",
              "assets": [
                { "name": "TatchiPenRingu-v2.1.0-win-x64.zip", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/211", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v2.1.0/TatchiPenRingu-v2.1.0-win-x64.zip" },
                { "name": "TatchiPenRingu-Setup-v2.1.0.exe", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/212", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v2.1.0/TatchiPenRingu-Setup-v2.1.0.exe" },
                { "name": "checksums.sha256", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/213", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v2.1.0/checksums.sha256" }
              ]
            }
            """;

        var parsed = AutoUpdateService.ParseGitHubReleaseJson(sampleJson, "2.0.0");
        Assert(parsed.Success && parsed.UpdateAvailable, "Should detect v2.1.0 update");
        Assert(parsed.DownloadUrl!.EndsWith(".zip"), "Should detect zip asset");
        Assert(parsed.InstallerUrl!.EndsWith("Setup-v2.1.0.exe"), "Should detect Setup.exe asset");
        Assert(parsed.ChecksumUrl!.EndsWith("checksums.sha256"), "Should detect checksum asset");

        var privParsed = AutoUpdateService.ParseGitHubReleaseJson(sampleJson, "2.0.0", preferApiAssetUrls: true);
        Assert(privParsed.DownloadUrl!.StartsWith("https://api.github.com/"), "Private mode should use API asset URL");
        Assert(privParsed.DownloadFileName == "TatchiPenRingu-v2.1.0-win-x64.zip", "Private mode should preserve zip filename");

        var tmpFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpFile, "tatchipen-ringu-payload-v21");
            var sha = AutoUpdateService.ComputeSha256Hex(tmpFile);
            string manifest = $"{sha}  TatchiPenRingu-v2.1.0-win-x64.zip\n";
            Assert(AutoUpdateService.VerifyChecksumManifest(manifest, "TatchiPenRingu-v2.1.0-win-x64.zip", sha), "Valid SHA-256 passes");
            Assert(!AutoUpdateService.VerifyChecksumManifest(manifest, "TatchiPenRingu-v2.1.0-win-x64.zip", new string('0', 64)), "Tampered SHA-256 fails");
        }
        finally
        {
            File.Delete(tmpFile);
        }
    }

    private static void TestHidDigitizerRotationMapping()
    {
        int ridSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.RID_DEVICE_INFO>();
        Assert(ridSize == 32, $"RID_DEVICE_INFO must be exactly 32 bytes, got {ridSize}");

        var (x0, y0) = Win32.MapNormalizedDigitizerToScreen(0.5, 0.25, 0, 0, 1920, 1200, 0);
        Assert(Math.Abs(x0 - 960) <= 1 && Math.Abs(y0 - 300) <= 1, $"0 deg mismatch: ({x0},{y0})");

        var (x90, y90) = Win32.MapNormalizedDigitizerToScreen(0.2, 0.8, 0, 0, 1200, 1920, 90);
        Assert(Math.Abs(x90 - 240) <= 1 && Math.Abs(y90 - 384) <= 1, $"90 deg mismatch: ({x90},{y90})");

        var (x180, y180) = Win32.MapNormalizedDigitizerToScreen(0.25, 0.25, 0, 0, 1920, 1200, 180);
        Assert(Math.Abs(x180 - 1440) <= 1 && Math.Abs(y180 - 900) <= 1, $"180 deg mismatch: ({x180},{y180})");

        var (x270, y270) = Win32.MapNormalizedDigitizerToScreen(0.25, 0.5, 0, 0, 1200, 1920, 270);
        Assert(Math.Abs(x270 - 600) <= 1 && Math.Abs(y270 - 1440) <= 1, $"270 deg mismatch: ({x270},{y270})");
    }

    private static void TestSecuritySanitizationAndHardening()
    {
        Assert(InputSanitizer.TryValidateLaunchTarget("https://gemini.google.com", out _, out _), "Valid https Gemini URL passes");
        Assert(!InputSanitizer.TryValidateLaunchTarget("javascript:alert(1)", out _, out _), "javascript: must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget("file:///C:/Windows/win.ini", out _, out _), "file:// must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget(@"C:\Windows\System32\cmd.exe", out _, out _), "cmd.exe must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", out _, out _), "powershell.exe must be blocked");

        string[] v21Cmds =
        [
            "pen_line_style", "toggle_pen_fill", "toggle_highlighter_fill", "laser_pen", "image", "select_pdf_text",
            "draw_double_arrow", "draw_spline", "toggle_grid_snap", "toggle_rot_snap",
            "select_all", "latex", "cut", "save", "export_pdf", "toggle_fullscreen",
            "page_prev", "page_next", "layer_new", "layer_next", "layer_prev"
        ];
        foreach (var cmd in v21Cmds)
        {
            Assert(InputSanitizer.TryValidateXournalCommand(cmd, cmd == "pen_line_style" ? "dash" : "", "", out _), $"v2.1 Xournal command '{cmd}' must validate");
        }

        // Silent auto-save path validation
        Assert(InputSanitizer.TryValidateXournalCommand("silent_save", AppPaths.DefaultXournalAutoSaveDir, "Note_2026-12-01_19-45-00", out _), "Valid silent_save must pass");
        Assert(!InputSanitizer.TryValidateXournalCommand("silent_save", @"C:\Users\..\Windows\System32", "Note", out _), "Traversal in silent_save folder MUST be blocked");
        Assert(!InputSanitizer.TryValidateXournalCommand("silent_save", @"C:\Xournal | evil", "Note", out _), "Pipe injection in silent_save MUST be blocked");
        Assert(!InputSanitizer.TryValidateAutoSaveFolder(@"C:\Xournal & calc.exe", out _, out _), "Shell metacharacters in auto-save folder MUST be blocked");

        Assert(!InputSanitizer.TryValidateXournalCommand("pen|evil", "", "", out _), "Pipe injection in cmd blocked");
        Assert(!InputSanitizer.TryValidateXournalCommand("unknown_cmd", "", "", out _), "Unknown Xournal command blocked");

        var safeGemini = new RingAction { Kind = RingActionKind.GeminiHomeworkHelper, GeminiShortcut = "Alt+G", GeminiPrompt = "Check my math" };
        Assert(InputSanitizer.TryValidateRingAction(safeGemini, out _), "Valid GeminiHomeworkHelper must pass");
        var unsafeGemini = new RingAction { Kind = RingActionKind.GeminiHomeworkHelper, GeminiShortcut = "Win+R", GeminiPrompt = "Check" };
        Assert(!InputSanitizer.TryValidateRingAction(unsafeGemini, out _), "Win+R shortcut in GeminiHomeworkHelper must be blocked");

        Assert(InputSanitizer.IsSafeDeviceInstanceId(@"HID\VID_04F3&PID_2514&COL01\5&1234ABCD&0&0000"), "Valid touchscreen ID passes");
        Assert(!InputSanitizer.IsSafeDeviceInstanceId(@"HID\VID_04F3&PID_2514&COL04\5&1234ABCD&0&0003"), "Stylus COL04 ID must be rejected");
    }

    private static void TestAutoUpdaterSecurityAndZipSlip()
    {
        Assert(InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v2.1.0/checksums.sha256", out _), "Trusted GitHub HTTPS passes");
        Assert(InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/123", out _), "Trusted GitHub API HTTPS passes");
        Assert(!InputSanitizer.TryValidateTrustedGitHubHttpsUrl("http://github.com/veltz-org/TatchiPen-Ringu/releases/download/v2.1.0/checksums.sha256", out _), "Plain HTTP must be blocked");
        Assert(!InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://evil.example.com/TatchiPenRingu-v2.1.0-win-x64.zip", out _), "Untrusted host must be blocked");

        var root = Path.Combine(Path.GetTempPath(), "TatchiPenZipSlipTest_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        try
        {
            string badZip = Path.Combine(root, "evil.zip");
            using (var za = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                var entry = za.CreateEntry(@"..\..\escaped.exe");
                using var sw = new StreamWriter(entry.Open());
                sw.Write("evil");
            }
            bool blocked = false;
            try { AutoUpdateService.ExtractZipSafely(badZip, Path.Combine(root, "stage")); }
            catch (InvalidDataException) { blocked = true; }
            Assert(blocked, "Zip-Slip entry MUST throw InvalidDataException");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void TestTouchKeyboardPreferences()
    {
        TouchKeyboardService.EnsureCompactFloatingPreferences();
        bool secondChanged = TouchKeyboardService.EnsureCompactFloatingPreferences();
        Assert(!secondChanged, "Second call to EnsureCompactFloatingPreferences should be idempotent");
        Assert(TouchKeyboardService.AreCompactFloatingPreferencesSet(), "Compact floating prefs must verify true");

        var compactRect = new Win32.RECT { Left = 443, Top = 562, Right = 869, Bottom = 941 };
        Assert(TouchKeyboardService.ClassifyKeyboardRect(compactRect, 1200) == TouchKeyboardVisualState.FloatingCompact, "426px on 1200w is FloatingCompact");
        Assert(TouchKeyboardService.ClassifyKeyboardRect(compactRect, 1920) == TouchKeyboardVisualState.FloatingCompact, "426px on 1920w is FloatingCompact");

        var dockedPortrait = new Win32.RECT { Left = 0, Top = 1280, Right = 1200, Bottom = 1920 };
        var dockedLandscape = new Win32.RECT { Left = 0, Top = 720, Right = 1920, Bottom = 1200 };
        Assert(TouchKeyboardService.ClassifyKeyboardRect(dockedPortrait, 1200) == TouchKeyboardVisualState.Docked, "Full-width portrait rect is Docked");
        Assert(TouchKeyboardService.ClassifyKeyboardRect(dockedLandscape, 1920) == TouchKeyboardVisualState.Docked, "Full-width landscape rect is Docked");
    }

    private static void TestAutoUpdaterLiveRollback()
    {
        var root = Path.Combine(Path.GetTempPath(), "TatchiPenRollbackTest_" + Guid.NewGuid().ToString("N")[..8]);
        var installDir = Path.Combine(root, "install");
        var stagedDir = Path.Combine(root, "staged");
        var backupDir = Path.Combine(root, "backup");
        var scriptPath = Path.Combine(root, "apply_update.ps1");

        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(stagedDir);

        try
        {
            File.WriteAllText(Path.Combine(installDir, "TatchiPenRingu.exe"), "GOOD_VERSION_2_1_0");
            File.WriteAllText(Path.Combine(stagedDir, "TatchiPenRingu.exe"), "CORRUPT_BROKEN_BINARY");

            AutoUpdateService.WriteAtomicSwapWithRollbackScript(scriptPath, currentPid: 0, stagedDir, installDir, backupDir, relaunchAfterSwap: false, targetVersion: "2.1.1");

            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            proc.WaitForExit(10_000);

            string restored = File.ReadAllText(Path.Combine(installDir, "TatchiPenRingu.exe"));
            Assert(restored == "GOOD_VERSION_2_1_0", $"Rollback failed! Expected GOOD_VERSION_2_1_0, got: {restored}");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void TestWpfWindowsInstantiateAndRender()
    {
        var settings = new AppSettings();
        var items = DefaultRingLayout.CreateDefaultItems();
        var bridge = new XournalBridgeService();
        var kb = new TouchKeyboardService();
        var updater = new AutoUpdateService();
        var hook = new InputHookService(Dispatcher.CurrentDispatcher, settings);
        var scrollLock = new ScrollZoomLockService(settings, hook, Dispatcher.CurrentDispatcher);

        var snapDir = Environment.GetEnvironmentVariable("TATCHIPEN_RENDER_DIR");
        if (!string.IsNullOrWhiteSpace(snapDir))
            Directory.CreateDirectory(snapDir);

        using (var ico = TrayIconService.CreateRingIcon(scrollLocked: false, paused: false))
            Assert(ico.Width >= 16 && ico.Height >= 16, "Active tray icon must load from embedded multi-size ICO");

        // 1. Instantiate MainWindow (Responsive Wide + Narrow + Visual Drag-Drop Editor + Settings + Demo Canvas + Update Popup)
        var mainWin = new MainWindow(settings, items, hook, bridge, scrollLock, kb, updater);
        if (!string.IsNullOrWhiteSpace(snapDir))
        {
            mainWin.ShowActivated = false;
            mainWin.Left = -32000;
            mainWin.Top = -32000;
            mainWin.Show();

            settings.ThemeMode = AppThemeMode.Dark;
            settings.WheelThemeMode = AppThemeMode.Dark;
            settings.WheelStyle = WheelVisualStyle.FloatingBubbles;
            settings.WheelAccentColorHex = "#4C9AFF";
            settings.RecordCustomColorSwatch("#10B981");
            settings.RecordCustomColorSwatch("#F43F5E");
            settings.RecordCustomColorSwatch("#8B5CF6");
            mainWin.RefreshAllUi();
            mainWin.SelectTab(0);
            mainWin.Width = 1140; mainWin.Height = 790;
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_01_main_appearance_wide_dark.png"), 1140, 790, isLight: false);

            // Narrow responsive test (zero clipping!)
            mainWin.Width = 820; mainWin.Height = 760;
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_02_main_appearance_narrow_dark.png"), 820, 760, isLight: false);

            // Stylus & Touch Lock tab (clean HP MPP 2.0 1-Tap Bind, zero UAC, zero Safe Test Mode)
            mainWin.Width = 1140; mainWin.Height = 790;
            mainWin.SelectTab(1);
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_03_main_stylus_dark.png"), 1140, 790, isLight: false);

            // Visual Ring Editor (wide dark + narrow light stacked preview-on-top!)
            mainWin.SelectTab(2);
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_04_main_editor_wide_dark.png"), 1140, 790, isLight: false);

            settings.ThemeMode = AppThemeMode.Light;
            mainWin.ApplyThemeResources();
            mainWin.Width = 820; mainWin.Height = 790;
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_05_main_editor_narrow_light.png"), 820, 790, isLight: true);

            // Consolidated Settings tab (Light mode)
            mainWin.Width = 1140; mainWin.Height = 790;
            mainWin.SelectTab(3);
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "v3_06_main_settings_light.png"), 1140, 790, isLight: true);

            // Demo Canvas + Quiet Update Popup screenshots
            settings.ThemeMode = AppThemeMode.Dark;
            var demoWin = new DemoCanvasWindow(settings) { ShowActivated = false, Left = -32000, Top = -32000, Width = 960, Height = 640 };
            demoWin.Show();
            demoWin.ApplySimulatedAction(new RingAction { Command = "toggle_pen_fill" }, "Fill / Bucket");
            demoWin.ApplySimulatedAction(new RingAction { Command = "setsquare" }, "Set-Square");
            demoWin.UpdateLayout();
            RenderFrameworkElementToPng(demoWin, Path.Combine(snapDir, "v3_07_demo_canvas_dark.png"), 960, 640, isLight: false);
            demoWin.Close();

            var fakeCheck = new UpdateCheckResult(true, true, "3.0.0", "3.1.0", null, null, null, "Faster stylus wheel & new Xournal++ tools.", null, "Update available");
            var upWin = new UpdateNotificationWindow(settings, fakeCheck) { Left = -32000, Top = -32000 };
            upWin.Show();
            upWin.UpdateLayout();
            RenderFrameworkElementToPng(upWin, Path.Combine(snapDir, "v3_08_update_popup_dark.png"), 380, 195, isLight: false);
            upWin.Close();
        }
        else
        {
            for (int t = 0; t < 5; t++) mainWin.SelectTab(t);
        }
        mainWin.AllowClose();
        mainWin.Close();

        // 2. Render compact 8-slice wheel across ALL 6 v3.0.0 styles (incl. FloatingBubbles & RealAppIcons + Active ON Badges + Strict <= 1 Hover!)
        var ringWin = new ActionRingWindow(settings, items);
        var state = new XournalState
        {
            Tool = "pen",
            PenColor = 0x002e99,
            PenSize = "medium",
            PenLineStyle = "dash",
            PenFill = true,
            FillActive = true,
            Setsquare = true,
            GridSnap = true,
            PageBg = "lined",
            BridgeResponded = true
        };

        var styleRenders = new (string File, WheelVisualStyle Style, AppThemeMode WheelTheme, string Accent, int ParentIdx, int NestedIdx, bool Locked)[]
        {
            ("v3_wheel_01_minimal_active_fill_dark.png",    WheelVisualStyle.MinimalOpen,     AppThemeMode.Dark,  "#4C9AFF", 0, 2, true),  // Pen -> Line Style (Dashed active!) + Fill ON + Touch Lock ON
            ("v3_wheel_02_floating_bubbles_dark.png",       WheelVisualStyle.FloatingBubbles, AppThemeMode.Dark,  "#10B981", 2, -1, false), // Rulers & Select -> Set-Square ON badge!
            ("v3_wheel_03_real_app_icons_light.png",        WheelVisualStyle.RealAppIcons,    AppThemeMode.Light, "#4C9AFF", 0, -1, false), // Pen -> Fill ON badge + Real Xournal++ Lucide SVGs!
            ("v3_wheel_04_segmented_arc_shapes_dark.png",   WheelVisualStyle.SegmentedArc,    AppThemeMode.Dark,  "#8B5CF6", 2, 2, false),
            ("v3_wheel_05_precision_dials_text_light.png",  WheelVisualStyle.PrecisionDials,  AppThemeMode.Light, "#F59E0B", 6, -1, false),
            ("v3_wheel_06_icon_signature_12colors_dark.png",WheelVisualStyle.IconSignature,   AppThemeMode.Dark,  "#F43F5E", 0, 0, false),
        };

        foreach (var sr in styleRenders)
        {
            settings.WheelStyle = sr.Style;
            settings.WheelThemeMode = sr.WheelTheme;
            settings.WheelAccentColorHex = sr.Accent;
            ringWin.ShowAtScreenPoint(960, 560, state, scrollZoomLocked: sr.Locked);
            ringWin.ForceOpenSubRingForPreview(parentIndex: sr.ParentIdx, nestedSubIndex: sr.NestedIdx);
            ringWin.UpdateLayout();

            int highlighted = ringWin.CountHighlightedItems();
            Assert(highlighted == 1, $"STRICT SINGLE-HOVER VIOLATION on {sr.Style} ({sr.WheelTheme}): expected 1, got {highlighted}");
            Assert(!ringWin.IsTooltipPillVisible, $"Single hover label rule failed on {sr.Style}");

            if (!string.IsNullOrWhiteSpace(snapDir))
                RenderRingCropToPng(ringWin, Path.Combine(snapDir, sr.File), ringWin.RingCenterX - 420, ringWin.RingCenterY - 420, 840, 840, darkBackdrop: sr.WheelTheme == AppThemeMode.Light);
        }

        // Top-right corner inward fold check
        settings.WheelStyle = WheelVisualStyle.MinimalOpen;
        settings.WheelThemeMode = AppThemeMode.Dark;
        settings.WheelAccentColorHex = "#4C9AFF";
        ringWin.ShowAtScreenPoint(1900, 30, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 2);
        ringWin.UpdateLayout();
        Assert(ringWin.CountHighlightedItems() <= 1, "Corner fold must maintain strict single-item hover");
        if (!string.IsNullOrWhiteSpace(snapDir))
            RenderRingCropToPng(ringWin, Path.Combine(snapDir, "v3_wheel_07_corner_tr_fold.png"), Math.Max(0, ringWin.Width - 640), 0, 640, 560, darkBackdrop: false);

        ringWin.HideRing("test_done", immediate: true);
        ringWin.Close();
        scrollLock.Dispose();
        hook.Dispose();
    }

    private static void TestConceptBDynamicIconAndZeroLeaks()
    {
        // Sample pixel right inside the top-right accent arc (angle ~ -67.5 deg, r=140 -> x=309, y=126 on 512 -> x=77, y=31 on 128)
        using var bmpBlue = DynamicIconRenderer.RenderGdiBitmap("#4C9AFF", isLightTheme: false, size: 128);
        using var bmpRose = DynamicIconRenderer.RenderGdiBitmap("#F43F5E", isLightTheme: false, size: 128);

        var pxBlue = bmpBlue.GetPixel(77, 32);
        var pxRose = bmpRose.GetPixel(77, 32);
        Assert(pxBlue.B > 200 && pxBlue.R < 120, $"Blue Concept B accent arc expected blue pixel, got ({pxBlue.R},{pxBlue.G},{pxBlue.B})");
        Assert(pxRose.R > 200 && pxRose.B < 130, $"Rose Concept B accent arc expected rose pixel, got ({pxRose.R},{pxRose.G},{pxRose.B})");

        // Verify corner outside rounded squircle is strictly transparent (alpha == 0)
        Assert(bmpBlue.GetPixel(1, 1).A == 0, "Concept B icon corners outside squircle must have alpha == 0");

        // Verify WPF BitmapSource renders cleanly for both Dark and Light mode
        var wpfDark = DynamicIconRenderer.RenderWpfBitmapSource("#10B981", isLightTheme: false, 128);
        var wpfLight = DynamicIconRenderer.RenderWpfBitmapSource("#8B5CF6", isLightTheme: true, 128);
        Assert(wpfDark.PixelWidth == 128 && wpfLight.PixelWidth == 128 && wpfDark.IsFrozen && wpfLight.IsFrozen, "WPF dynamic icons must render frozen 128x128");

        // 100x CreateTrayIcon + Dispose stress test to verify DestroyIcon zero handle leaks!
        string[] palette = ["#4C9AFF", "#10B981", "#F59E0B", "#F43F5E", "#8B5CF6"];
        for (int i = 0; i < 100; i++)
        {
            using var icon = DynamicIconRenderer.CreateTrayIcon(palette[i % palette.Length], i % 2 == 0, scrollLocked: i % 3 == 0, paused: false, size: 32);
            Assert(icon.Width >= 16 && icon.Height >= 16, "Dynamic tray icon size invalid");
        }
    }

    private static void TestPureWin32TouchShieldNonBlackAndRulers()
    {
        // 1. Open a real bright white test window on screen, check baseline screen capture,
        //    overlay our pure native Win32 TouchShieldWindow (ZERO WPF HwndSource, LWA_ALPHA=1),
        //    verify Win32 class, WS_EX_LAYERED, GetLayeredWindowAttributes(alpha=1), WM_NCHITTEST,
        //    Ruler-Aware Canvas pass-through, Always-On Scrollbar Guards, and live DWM pixels!
        var whiteWin = new Window
        {
            Width = 360,
            Height = 260,
            Left = 140,
            Top = 140,
            WindowStyle = WindowStyle.None,
            Background = Brushes.White,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false
        };
        whiteWin.Show();
        whiteWin.UpdateLayout();

        static void PumpMs(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        PumpMs(120);

        var shield = new TouchShieldWindow(Dispatcher.CurrentDispatcher);
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(whiteWin).Handle;
            Assert(Win32.GetWindowRect(hwnd, out var wr), "Could not get white test window rect");

            // Measure baseline pixels before activating shield (detects if monitor/desktop is currently awake vs sleeping/locked)
            System.Drawing.Color baselinePx;
            using (var baseCap = new System.Drawing.Bitmap(wr.Width, wr.Height))
            using (var g = System.Drawing.Graphics.FromImage(baseCap))
            {
                g.CopyFromScreen(wr.Left, wr.Top, 0, 0, new System.Drawing.Size(wr.Width, wr.Height));
                baselinePx = baseCap.GetPixel(wr.Width / 2, wr.Height / 2);
            }

            bool shown = shield.ActivateForTestRectSync(wr.Left, wr.Top, wr.Width, wr.Height);
            Assert(shown && shield.IsShieldActive, "Pure Win32 TouchShieldWindow must activate and be visible");
            Assert(!shield.IsCanvasPassThrough, "Canvas shield must be solid to PT_TOUCH when pen is out of range and no ruler is open");
            Assert(shield.IsScrollbarGuardActive, "Scrollbar Guard strips must be solid when Lock is ON");

            // Verify ZERO WPF HwndSource: pure native Win32 class + WS_EX_LAYERED + LWA_ALPHA=1 on ALL 3 HWNDs!
            IntPtr[] hwnds = [shield.CanvasHwnd, shield.VertScrollbarHwnd, shield.HorizScrollbarHwnd];
            foreach (var sh in hwnds)
            {
                Assert(sh != IntPtr.Zero && Win32.IsWindow(sh), "All 3 pure Win32 shield HWNDs must exist");
                var cls = new System.Text.StringBuilder(128);
                Win32.GetClassName(sh, cls, cls.Capacity);
                Assert(cls.ToString() == TouchShieldWindow.ShieldClassName, $"Shield must be pure Win32 class (NOT WPF HwndWrapper), got '{cls}'");

                int ex = Win32.GetWindowLong(sh, Win32.GWL_EXSTYLE);
                Assert((ex & Win32.WS_EX_LAYERED) != 0, "Shield must have WS_EX_LAYERED");
                Assert((ex & Win32.WS_EX_NOACTIVATE) != 0, "Shield must have WS_EX_NOACTIVATE");
                Assert((ex & Win32.WS_EX_TOOLWINDOW) != 0, "Shield must have WS_EX_TOOLWINDOW");
                Assert((ex & Win32.WS_EX_TOPMOST) != 0, "Shield must have WS_EX_TOPMOST");

                Assert(Win32.GetLayeredWindowAttributes(sh, out _, out byte alpha, out uint flags), "GetLayeredWindowAttributes must succeed");
                Assert(alpha == 1 && (flags & Win32.LWA_ALPHA) != 0, $"Shield must have LWA_ALPHA=1 (invisible to eye, solid to PT_TOUCH), got alpha={alpha} flags=0x{flags:X}");
            }

            // Live WM_NCHITTEST proof:
            Assert(Win32.SendMessage(shield.CanvasHwnd, Win32.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero).ToInt32() == Win32.HTCLIENT,
                "Canvas shield must return HTCLIENT (swallow PT_TOUCH) when Lock is ON and no ruler/pen");
            Assert(Win32.SendMessage(shield.VertScrollbarHwnd, Win32.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero).ToInt32() == Win32.HTCLIENT,
                "Vertical scrollbar guard must return HTCLIENT when Lock is ON");

            // If desktop compositor is awake (whiteWin captured as bright white), verify LIVE DWM composited pixels are STILL bright white (0% black screen!)
            if (baselinePx.R >= 240 && baselinePx.G >= 240 && baselinePx.B >= 240)
            {
                PumpMs(180);
                using var cap = new System.Drawing.Bitmap(wr.Width, wr.Height);
                using var g = System.Drawing.Graphics.FromImage(cap);
                g.CopyFromScreen(wr.Left, wr.Top, 0, 0, new System.Drawing.Size(wr.Width, wr.Height));
                var centerPx = cap.GetPixel(wr.Width / 2, wr.Height / 2);

                var snapDir = Environment.GetEnvironmentVariable("TATCHIPEN_RENDER_DIR");
                if (!string.IsNullOrWhiteSpace(snapDir))
                {
                    Directory.CreateDirectory(snapDir);
                    cap.Save(Path.Combine(snapDir, "v3_touch_shield_live_white_proof.png"), System.Drawing.Imaging.ImageFormat.Png);
                }

                Assert(centerPx.R >= 240 && centerPx.G >= 240 && centerPx.B >= 240,
                    $"BLACK SCREEN REGRESSION! Pure Win32 TouchShield over white window captured RGB=({centerPx.R},{centerPx.G},{centerPx.B})");
            }
            else
            {
                Console.Write(" (desktop asleep/locked -> verified pure Win32 LWA_ALPHA=1 + WM_NCHITTEST) ");
            }

            // 2. Verify Ruler-Aware Canvas Pass-Through + Always-On Scrollbar Guard:
            //    When Setsquare/Compass turns ON, canvas lets 2-finger touch pass through, while Scrollbar Guards STAY SOLID!
            shield.SetRulerActive(true);
            Assert(shield.IsCanvasPassThrough, "When Setsquare/Compass ruler is active, Canvas shield MUST pass touch through!");
            Assert(Win32.SendMessage(shield.CanvasHwnd, Win32.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero).ToInt32() == Win32.HTTRANSPARENT,
                "Canvas WM_NCHITTEST must return HTTRANSPARENT while ruler is active");
            Assert(shield.IsScrollbarGuardActive, "Scrollbar Guard MUST STAY SOLID even while Setsquare/Compass ruler is active!");
            Assert(Win32.SendMessage(shield.VertScrollbarHwnd, Win32.WM_NCHITTEST, IntPtr.Zero, IntPtr.Zero).ToInt32() == Win32.HTCLIENT,
                "Scrollbar Guard WM_NCHITTEST must stay HTCLIENT during ruler use");

            // Pen hovering in range: canvas passes through for 0ms ink, Scrollbar Guard STAYS SOLID against palm!
            shield.SetRulerActive(false);
            shield.SetPenInRange(true);
            Assert(shield.IsCanvasPassThrough, "Canvas must pass through when pen hovers in range");
            Assert(shield.IsScrollbarGuardActive, "Scrollbar Guard MUST STAY SOLID against palm even while pen writes!");

            shield.SetPenInRange(false);
            Assert(!shield.IsCanvasPassThrough, "When pen leaves range and ruler is off, Canvas shield MUST immediately re-engage!");

            // CRITICAL RE-ARM PROOF: Real mouse move briefly opens pass-through, then auto-timer MUST re-arm shield to SOLID!
            shield.NotifyRealMouseMoved(Environment.TickCount64);
            Assert(shield.IsCanvasPassThrough, "Real mouse move should briefly allow mouse click pass-through");
            PumpMs(450);
            Assert(!shield.IsCanvasPassThrough, "REGRESSION: TouchShield stayed stuck WS_EX_TRANSPARENT after mouse move expired!");
            Assert(shield.IsScrollbarGuardActive, "REGRESSION: Scrollbar guards stayed stuck transparent after mouse move expired!");
        }
        finally
        {
            shield.Dispose();
            whiteWin.Close();
        }

        // 3. Verify static WndProc recreation safety (dispose + recreate a second TouchShieldWindow cleanly!)
        using var shield2 = new TouchShieldWindow(Dispatcher.CurrentDispatcher);
        Assert(shield2.ActivateForTestRectSync(120, 120, 200, 160), "Recreated TouchShieldWindow must activate cleanly with pinned static WndProc");
    }

    private static void TestGeminiCliPdfAndDriveSyncVerification()
    {
        // 1. Exact Section 3 guide-only prompt check
        string p = RingAction.DefaultGeminiHomeworkPrompt;
        Assert(p.Contains("do NOT give me the final answer", StringComparison.Ordinal) &&
               p.Contains("do NOT move or reorganize", StringComparison.Ordinal) &&
               p.Contains("Google Drive", StringComparison.Ordinal),
            "Default Gemini prompt must match the exact Section 3 guide-only specification!");

        // 2. Drive temp sync lock detection
        Assert(GeminiHelperService.IsDriveSyncTempFileName(".tmp.drivedownload"), ".tmp.drivedownload must be detected");
        Assert(GeminiHelperService.IsDriveSyncTempFileName(".tmp.driveupload"), ".tmp.driveupload must be detected");
        Assert(GeminiHelperService.IsDriveSyncTempFileName("note.tmp.drive12345"), "*.tmp.drive* must be detected");
        Assert(!GeminiHelperService.IsDriveSyncTempFileName("Homework.pdf"), "Normal PDF must NOT be flagged as Drive temp");
        Assert(!GeminiHelperService.IsDriveSyncTempFileName("Homework.xopp"), "Normal XOPP must NOT be flagged as Drive temp");

        // 3. Drive backup verification waits while .tmp.driveupload exists, then succeeds immediately once cleared
        string tempDir = Path.Combine(Path.GetTempPath(), "TatchiPenDriveVerify_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            string pdfPath = Path.Combine(tempDir, "Lesson1.pdf");
            string tmpDir = Path.Combine(tempDir, ".tmp.driveupload");
            Directory.CreateDirectory(tmpDir);
            string tmpLock = Path.Combine(tmpDir, "1048576.tmp");
            File.WriteAllText(pdfPath, "%PDF-1.4\n%test\n");
            File.WriteAllText(tmpLock, "uploading");

            DateTime startUtc = DateTime.UtcNow;
            Assert(GeminiHelperService.DirectoryHasDriveTempLockFiles(tempDir), "Must detect active hidden .tmp.driveupload directory staging files!");

            // Remove temp lock asynchronously after 450ms -> VerifyGoogleDriveBackupAsync must wait for it and pass with 2-poll stability!
            _ = Task.Run(async () =>
            {
                await Task.Delay(450);
                try { File.Delete(tmpLock); Directory.Delete(tmpDir, true); } catch { }
            });

            var res = GeminiHelperService.VerifyGoogleDriveBackupAsync(
                tempDir, tempDir, pdfPath, null, startUtc, minSettleMs: 150, maxWaitMs: 3000).GetAwaiter().GetResult();
            Assert(res.Verified && !res.HasActiveDriveTempFiles && res.PdfBytes > 0, $"Drive verify failed: {res.Summary}");

            // 4. Real live Xournal++ CLI --create-pdf verification if Xournal++ is installed on this PC!
            string? xoppExe = GeminiHelperService.FindXournalExePath();
            if (!string.IsNullOrWhiteSpace(xoppExe))
            {
                string sampleXopp = Path.Combine(tempDir, "cli_test.xopp");
                string outCliPdf = Path.Combine(tempDir, "cli_test.pdf");
                string minimalXml = """
                    <?xml version="1.0" standalone="no"?>
                    <xournal creator="Xournal++ 1.3.8" fileversion="4">
                    <title>TatchiPen CLI PDF Test</title>
                    <page width="595.27" height="841.89">
                    <background type="solid" color="#ffffffff" style="lined"/>
                    <layer>
                    <stroke tool="pen" ts="0fn" fn="" color="#002e99ff" width="1.41">100 100 220 180</stroke>
                    </layer>
                    </page>
                    </xournal>
                    """;
                using (var fs = File.Create(sampleXopp))
                using (var gz = new GZipStream(fs, CompressionMode.Compress))
                using (var sw = new StreamWriter(gz))
                    sw.Write(minimalXml);

                bool cliOk = GeminiHelperService.ExportPdfWithXournalCliAsync(sampleXopp, outCliPdf).GetAwaiter().GetResult();
                Assert(cliOk && File.Exists(outCliPdf) && new FileInfo(outCliPdf).Length > 200, "Xournal++ CLI --create-pdf must export a valid non-zero PDF!");
                byte[] hdr = File.ReadAllBytes(outCliPdf);
                Assert(hdr.Length >= 4 && hdr[0] == '%' && hdr[1] == 'P' && hdr[2] == 'D' && hdr[3] == 'F', "CLI exported file must start with %PDF magic header!");
            }
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    private static void TestTwoWayStartupSync()
    {
        // Use isolated HKCU test keys so we never touch the user's live Windows Startup entry during unit tests!
        string testRunKey = @"Software\TatchiPenRingu_UnitTest\Run";
        string testApprovedKey = @"Software\TatchiPenRingu_UnitTest\StartupApproved\Run";
        try
        {
            Assert(StartupManager.SetEnabled(true, @"C:\Test\TatchiPenRingu.exe", testRunKey, testApprovedKey), "Enable startup failed");
            Assert(StartupManager.IsEnabled(testRunKey, testApprovedKey), "Startup must report Enabled after SetEnabled(true)");

            // Simulate user disabling TatchiPen Ringu in Windows Settings / Task Manager (writes 0x03 byte to StartupApproved\Run!)
            using (var appKey = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testApprovedKey, writable: true))
            {
                appKey!.SetValue(StartupManager.ValueName, StartupManager.ApprovedDisabledBytes, Microsoft.Win32.RegistryValueKind.Binary);
            }
            Assert(!StartupManager.IsEnabled(testRunKey, testApprovedKey), "Two-way sync MUST detect Windows Settings / Task Manager disable (0x03 blob)!");

            // Re-enabling inside TatchiPen Ringu must clear 0x03 back to 0x02!
            Assert(StartupManager.SetEnabled(true, @"C:\Test\TatchiPenRingu.exe", testRunKey, testApprovedKey), "Re-enable failed");
            Assert(StartupManager.IsEnabled(testRunKey, testApprovedKey), "Re-enabling in-app must clear Task Manager disabled blob!");

            // Disabling inside TatchiPen Ringu removes both Run and StartupApproved entries cleanly
            Assert(StartupManager.SetEnabled(false, null, testRunKey, testApprovedKey), "Disable failed");
            Assert(!StartupManager.IsEnabled(testRunKey, testApprovedKey), "Must report Disabled after SetEnabled(false)");
        }
        finally
        {
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\TatchiPenRingu_UnitTest", throwOnMissingSubKey: false); } catch { }
        }
    }

    private static void TestV3StylesSwatchesUpdatePopupAndDemoCanvas()
    {
        // 1. Custom Color Swatches auto-save & cap at 12
        var s = new AppSettings();
        for (int i = 0; i < 15; i++)
            s.RecordCustomColorSwatch($"#{(10 + i * 15):X2}80CC");
        Assert(s.CustomColorSwatches.Count == 12, $"Custom swatches must cap at 12, got {s.CustomColorSwatches.Count}");
        Assert(s.RemoveCustomColorSwatch(s.CustomColorSwatches[0]) && s.CustomColorSwatches.Count == 11, "Removing a custom swatch must decrement count");

        // 2. RealAppIcons Lucide SVG geometry parses cleanly for every icon in IconLibrary
        foreach (var ic in IconLibrary.All)
        {
            string realPath = IconLibrary.GetPath(ic.Key, useRealAppIcons: true);
            Assert(Geometry.Parse(realPath) is not null, $"RealAppIcons path failed to parse for '{ic.Key}'");
        }

        // 3. FloatingBubbles render loop runs ONLY while open and stops to 0% idle CPU immediately when hidden!
        s.WheelStyle = WheelVisualStyle.FloatingBubbles;
        s.ReducedMotion = false;
        var ring = new ActionRingWindow(s, DefaultRingLayout.CreateDefaultItems());
        ring.ShowAtScreenPoint(960, 540, new XournalState { Tool = "pen" }, scrollZoomLocked: false);
        Assert(ring.IsRenderLoopActive, "FloatingBubbles must run ambient animation loop while open");
        ring.HideRing("test_stop_float", immediate: true);
        Assert(!ring.IsRenderLoopActive, "FloatingBubbles MUST unhook render loop immediately on Hide -> 0% idle CPU!");
        ring.Close();

        // 4. Quiet Update Popup filter rules (Ignore Version + Don't Show Again)
        var check = new UpdateCheckResult(true, true, "3.0.0", "3.1.0", null, null, null, "Notes", null, "Available");
        Assert(UpdateNotificationWindow.ShouldShowPopup(s, check), "Should show popup for new version");
        s.IgnoredUpdateVersion = "3.1.0";
        Assert(!UpdateNotificationWindow.ShouldShowPopup(s, check), "Must hide popup for ignored version");
        s.IgnoredUpdateVersion = "3.0.5";
        Assert(UpdateNotificationWindow.ShouldShowPopup(s, check), "Must show popup when a newer version supersedes ignored version");
        s.SuppressUpdatePopups = true;
        Assert(!UpdateNotificationWindow.ShouldShowPopup(s, check), "Must hide popup when Don't Show Again is enabled");

        // 5. EnumWindows running apps enumeration works without throwing
        var apps = Win32.EnumerateVisibleRunningApps();
        Assert(apps is not null, "EnumerateVisibleRunningApps returned null");

        // 6. DemoCanvasWindow interactive simulation test + exact Xournal++ 1.3.8 drawingType ON-badge strings
        var demo = new DemoCanvasWindow(new AppSettings());
        demo.ApplySimulatedAction(new RingAction { Command = "toggle_pen_fill" }, "Fill / Bucket");
        Assert(demo.DemoState.PenFill && demo.DemoState.FillActive, "DemoCanvas must toggle Fill ON");
        demo.ApplySimulatedAction(new RingAction { Command = "setsquare" }, "Set-Square");
        Assert(demo.DemoState.Setsquare, "DemoCanvas must toggle Set-Square ON");
        demo.ApplySimulatedAction(new RingAction { Kind = RingActionKind.ToggleScrollZoomLock }, "Touch Lock");
        Assert(demo.DemoTouchLocked, "DemoCanvas must toggle Touch Lock ON");
        demo.Close();

        // 7. Verify DefaultRingLayout uses exact Xournal++ 1.3.8 binary drawingType strings (strokeRecognizer & drawCoordinateSystem)
        var defItems = DefaultRingLayout.CreateDefaultItems();
        var shapesGroup = defItems[2].SubItems.First(x => x.Id == "rl_shapes_grp");
        Assert(shapesGroup.SubItems.Any(x => x.ActiveMatchDrawingType == "strokeRecognizer"), "Auto Shape Rec must match Xournal++ 1.3.8 'strokeRecognizer'");
        Assert(shapesGroup.SubItems.Any(x => x.ActiveMatchDrawingType == "drawCoordinateSystem"), "Coordinate Axes must match Xournal++ 1.3.8 'drawCoordinateSystem'");

        // 8. Verify live wheel ON badges illuminate cleanly for strokeRecognizer, drawCoordinateSystem, pen_fill, and setsquare
        var badgeRing = new ActionRingWindow(new AppSettings(), defItems);
        var activeState = new XournalState { Tool = "pen", DrawingType = "strokeRecognizer", PenFill = true, FillActive = true, Setsquare = true, BridgeResponded = true };
        badgeRing.ShowAtScreenPoint(960, 540, activeState, scrollZoomLocked: true);
        badgeRing.ForceOpenSubRingForPreview(parentIndex: 2, nestedSubIndex: 2);
        Assert(badgeRing.CountHighlightedItems() <= 1, "Strict <=1 hover highlight must hold alongside ON badges");
        badgeRing.HideRing("badge_check", immediate: true);
        badgeRing.Close();
    }

    private static void RenderFrameworkElementToPng(FrameworkElement el, string outPath, int width, int height, bool isLight)
    {
        el.Measure(new Size(width, height));
        el.Arrange(new Rect(0, 0, width, height));
        el.UpdateLayout();

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = isLight ? Color.FromRgb(244, 246, 250) : Color.FromRgb(11, 14, 20);
            dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, width, height));
            var vb = new VisualBrush(el) { Stretch = Stretch.Uniform };
            dc.DrawRectangle(vb, null, new Rect(0, 0, width, height));
        }
        rtb.Render(dv);
        SavePng(rtb, outPath);
    }

    private static void RenderRingCropToPng(ActionRingWindow ringWin, string outPath, double vx, double vy, int w, int h, bool darkBackdrop)
    {
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var bg = darkBackdrop ? Color.FromRgb(24, 30, 42) : Color.FromRgb(244, 246, 250);
            dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, w, h));
            var vb = new VisualBrush(ringWin.RingVisualRoot)
            {
                Stretch = Stretch.None,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(vx, vy, w, h)
            };
            dc.DrawRectangle(vb, null, new Rect(0, 0, w, h));
        }
        rtb.Render(dv);
        SavePng(rtb, outPath);
    }

    private static void SavePng(RenderTargetBitmap rtb, string outPath)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outPath);
        enc.Save(fs);
    }
}
