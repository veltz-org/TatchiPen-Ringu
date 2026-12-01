using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        Console.WriteLine("=== TatchiPen Ringu v1.5.0 Comprehensive Automated Test Suite ===");

        // Strictly Stylus-Only, Wheel Styles + Color Wheel, Nested Sub-Menus, Compact Keyboard & Security Tests
        Run("Stylus-Only: Strictly accepts PT_PEN & pen signature; rejects Mouse & Finger Touch", TestStrictlyStylusOnlyFiltering);
        Run("Wheel Style & Color Wheel: All 5 styles resolve & unified Color Wheel accent applies across ALL styles + HSV round-trip", TestWheelStylesAndColorWheel);
        Run("HID Pen Coords: Exact normalized digitizer-to-screen rotation mapping (0/90/180/270 deg)", TestHidDigitizerRotationMapping);
        Run("Security: InputSanitizer validates URLs/apps/Xournal commands & blocks injection/interpreters", TestSecuritySanitizationAndHardening);
        Run("Security: AutoUpdateService pins HTTPS GitHub hosts, supports private API assets & blocks Zip-Slip", TestAutoUpdaterSecurityAndZipSlip);
        Run("Security: InputHookService runs ZERO always-on keyboard hook when ring is closed", TestNoAlwaysOnKeyboardHook);
        Run("TouchKeyboard: Rejects Docked keyboard rects & enforces Floating Compact preferences", TestTouchKeyboardPreferences);

        // HID Raw Input First-Button, Top Cap & Configurable Stylus Trigger Tests
        Run("HID Trigger: First Barrel HoverShortPress opens ring cleanly in Xournal++", TestHidHoverShortPressOpensRing);
        Run("HID Trigger: Tip contact during First Barrel press cancels hover trigger (preserves right-click/writing)", TestHidTipContactCancelsHoverTrigger);
        Run("HID Trigger: Back/Eraser button stays untouched when First Barrel is configured", TestHidBackButtonUntouchedByFirstButton);
        Run("HID Trigger: HoverHold arms timer, fires on hold, cancels on early release or tip contact", TestHidHoverHoldTrigger);
        Run("HID Trigger: HoverDoubleTap opens ring on quick double hover press", TestHidHoverDoubleTapTrigger);
        Run("HID Trigger: BackEraserButton, TopCapButton, BothButtons & custom auto-detected FirstButtonHidUsage", TestHidButtonModesAndCustomUsage);
        Run("HID Trigger: Pressing trigger button while ring is open toggles it closed cleanly", TestHidToggleCloseWhenOpen);

        // Mouse & Legacy Double-Right-Click Trigger Tests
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

        // Physics, Smart Edge-Flipping Geometry, Gemini & Layout Tests
        Run("Physics: Spring settles smoothly at 60Hz/120Hz/240Hz without divergence", TestSpringPhysicsStability);
        Run("Physics: Magnetic pull clamps strictly & anchor hit-testing has ZERO offset", TestMagneticPullAndAnchorHitTesting);
        Run("Geometry: Main ring & smart edge-flipping sub-menus stay 100% inside screen at all edges/corners (100%-200% DPI)", TestGeometryClampingAndEdgeFlipAllDpis);
        Run("Layout: All 11 main items (including Gemini), icons & sub-items have valid SVG geometry & unique IDs", TestDefaultLayoutIntegrity);
        Run("RingEditor: Save, edit Gemini OpenUrlOrApp & sub-menus, reload, and reset defaults", TestRingLayoutStorePersistence);
        Run("PerApp: XournalOnly, AllowedAppsOnly, and Everywhere activation filtering", TestPerAppActivationRules);
        Run("Shortcuts: Custom shortcut parser validates chords and rejects invalid input", TestCustomShortcutParser);
        Run("XournalConfig: Timestamped backup, atomic XML update & idempotency", TestXournalConfigBackupAndAtomicWrite);
        Run("AutoUpdater: SemVer, GitHub JSON parse (ZIP + Setup.exe), SHA-256 & tamper rejection", TestAutoUpdaterLogic);
        Run("AutoUpdater: Live rollback script automatically restores backup on failed healthcheck", TestAutoUpdaterLiveRollback);
        Run("UI: ActionRingWindow (center + edge flips) & 5-tab dark MainWindow render cleanly", TestWpfWindowsInstantiateAndRender);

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
        Assert(dec.Kind == HidTriggerActionKind.OpenRing, $"Release within 420ms must open ring, got {dec.Kind}");

        // Non-target app must NOT open
        var s3 = MakeSnap(1600, inRange: true, b1: true);
        var s4 = MakeSnap(1690, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in s3, false, false).Kind == HidTriggerActionKind.None, "Non-target press ignored");
        Assert(eng.OnHidPenSnapshot(in s4, false, false).Kind == HidTriggerActionKind.None, "Non-target release ignored");
    }

    private static void TestHidTipContactCancelsHoverTrigger()
    {
        var eng = new StylusTriggerEngine();
        var s1 = MakeSnap(1000, inRange: true, b1: true);
        var s2 = MakeSnap(1050, inRange: true, tip: true, b1: true); // user touched screen for right-click / lasso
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

        // Early release cancels
        var r1 = MakeSnap(1100, inRange: true, b1: false);
        Assert(eng.OnHidPenSnapshot(in r1, true, false).Kind == HidTriggerActionKind.CancelHoldTimer, "Early release cancels hold");
        Assert(eng.OnHidHoldTimerElapsed(1250, true, false).Kind == HidTriggerActionKind.None, "Cancelled hold must not fire");

        // Clean hold fires on timer elapsed
        var p2 = MakeSnap(1500, inRange: true, b1: true);
        Assert(eng.OnHidPenSnapshot(in p2, true, false).Kind == HidTriggerActionKind.ArmHoldTimer, "Arm hold 2");
        Assert(eng.OnHidHoldTimerElapsed(1710, true, false).Kind == HidTriggerActionKind.OpenRing, "Hold timer opens ring");
        var r2 = MakeSnap(1800, inRange: true, b1: false);
        eng.OnHidPenSnapshot(in r2, true, false);

        // Tip touch cancels hold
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
        // BackEraserButton
        var backEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.BackEraserButton };
        var bDown = MakeSnap(1000, inRange: true, eraser: true);
        var bUp = MakeSnap(1100, inRange: true, eraser: false);
        backEng.OnHidPenSnapshot(in bDown, true, false);
        Assert(backEng.OnHidPenSnapshot(in bUp, true, false).Kind == HidTriggerActionKind.OpenRing, "BackEraserButton opens ring");

        // BothButtons
        var bothEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.BothButtons };
        var oneOnly = MakeSnap(1000, inRange: true, b1: true);
        var oneUp = MakeSnap(1100, inRange: true, b1: false);
        bothEng.OnHidPenSnapshot(in oneOnly, true, false);
        Assert(bothEng.OnHidPenSnapshot(in oneUp, true, false).Kind == HidTriggerActionKind.None, "Single button must not trigger BothButtons");
        var bothDown = MakeSnap(1500, inRange: true, b1: true, eraser: true);
        var bothUp = MakeSnap(1620, inRange: true, b1: false, eraser: false);
        bothEng.OnHidPenSnapshot(in bothDown, true, false);
        Assert(bothEng.OnHidPenSnapshot(in bothUp, true, false).Kind == HidTriggerActionKind.OpenRing, "BothButtons opens ring");

        // TopCapButton (tail / cap invert switch 0x3C)
        var topEng = new StylusTriggerEngine { TriggerButton = StylusTriggerButton.TopCapButton };
        var tDown = MakeSnap(1000, inRange: true, invert: true);
        var tUp = MakeSnap(1110, inRange: true, invert: false);
        topEng.OnHidPenSnapshot(in tDown, true, false);
        Assert(topEng.OnHidPenSnapshot(in tUp, true, false).Kind == HidTriggerActionKind.OpenRing, "TopCapButton opens ring");

        // Custom auto-detected HID usage (e.g. 0x5A SecondaryBarrelSwitch as First Button)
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

        // Quick tap after post-open debounce closes ring cleanly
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
                var mainCenters = new List<RingGeometry.Point2D>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    var p = RingGeometry.GetMainSlotCenter(c.X, c.Y, i, items.Count);
                    mainCenters.Add(p);
                    double halfMain = RingGeometry.MainBubbleSize / 2.0;
                    Assert(p.X - halfMain >= -0.5 && p.X + halfMain <= workW + 0.5, $"Main X clipped at {scale}");
                    Assert(p.Y - halfMain >= -0.5 && p.Y + halfMain <= workH + 0.5, $"Main Y clipped at {scale}");
                }

                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].SubItems.Count > 0)
                    {
                        var p = mainCenters[i];
                        var subs = RingGeometry.GetSubRingCenters(c.X, c.Y, p.X, p.Y, items[i].SubItems.Count, 0, 0, workW, workH, 1.0, mainCenters);
                        double halfSub = RingGeometry.SubBubbleSize / 2.0;
                        foreach (var sp in subs)
                        {
                            Assert(sp.X - halfSub >= -0.5 && sp.X + halfSub <= workW + 0.5, $"Sub X clipped at DPI={scale} probe=({tx},{ty}) item={items[i].Id}");
                            Assert(sp.Y - halfSub >= -0.5 && sp.Y + halfSub <= workH + 0.5, $"Sub Y clipped at DPI={scale} probe=({tx},{ty}) item={items[i].Id}");
                        }
                    }
                }
            }
        }

        // Verify v1.5.0 concentric Level-1 & Level-2 sub-arcs stay strictly inside work area across DPIs (100%-200%) & wheel scales (0.80x-1.35x)
        foreach (double ringScale in new[] { 0.80, 1.05, 1.35 })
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

    private static void TestDefaultLayoutIntegrity()
    {
        var items = DefaultRingLayout.CreateDefaultItems();
        Assert(items.Count == 11, $"Expected 11 main slots (including Gemini), got {items.Count}");

        var gemini = items.FirstOrDefault(i => i.Id == "gemini");
        Assert(gemini is not null, "Gemini slice must exist in default layout");
        Assert(gemini!.DirectAction.Kind == RingActionKind.OpenUrlOrApp, "Gemini must use OpenUrlOrApp action");
        Assert(gemini.DirectAction.UrlOrApp == "https://gemini.google.com", "Gemini URL mismatch");
        Assert(gemini.IconKey == "gemini", "Gemini icon key mismatch");

        foreach (var ic in IconLibrary.All)
        {
            Assert(Geometry.Parse(ic.PathData) is not null, $"Invalid icon library geometry: {ic.Key}");
        }

        var ids = new HashSet<string>();
        int nestedGroupCount = 0;
        foreach (var item in items)
        {
            Assert(ids.Add(item.Id), $"Duplicate main ID: {item.Id}");
            Assert(Geometry.Parse(item.ResolveIconPath()) is not null, $"Invalid main SVG path for {item.Id}");
            foreach (var sub in item.SubItems)
            {
                Assert(ids.Add(sub.Id), $"Duplicate sub ID: {sub.Id}");
                var sp = sub.ResolveIconPath();
                if (!string.IsNullOrEmpty(sp))
                    Assert(Geometry.Parse(sp) is not null, $"Invalid sub SVG path for {sub.Id}");
                if (sub.HasNestedSubItems)
                {
                    nestedGroupCount++;
                    foreach (var ns in sub.SubItems)
                    {
                        Assert(ids.Add(ns.Id), $"Duplicate nested sub ID: {ns.Id}");
                        var nsp = ns.ResolveIconPath();
                        if (!string.IsNullOrEmpty(nsp))
                            Assert(Geometry.Parse(nsp) is not null, $"Invalid nested sub SVG path for {ns.Id}");
                    }
                }
            }
        }
        Assert(nestedGroupCount >= 6, $"Expected >= 6 Level-2 nested sub-menu groups in compact default layout, got {nestedGroupCount}");
    }

    private static void TestRingLayoutStorePersistence()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ring_layout_test_{Guid.NewGuid():N}.json");
        try
        {
            var items = DefaultRingLayout.CreateDefaultItems();
            items[0].Label = "Custom Pen";
            var gemini = items.First(i => i.Id == "gemini");
            gemini.DirectAction.UrlOrApp = "https://gemini.google.com/app";
            gemini.DirectAction.WindowMatch = "Google Gemini";
            items[0].SubItems.Add(new RingSubItem
            {
                Id = "custom_sub_shortcut",
                Label = "Quick Save",
                IconKey = "bolt",
                Action = new RingAction { Kind = RingActionKind.CustomShortcut, Shortcut = "Ctrl+S" }
            });
            items[0].SubItems[0].SubItems.Add(new RingSubItem
            {
                Id = "custom_nested_item",
                Label = "Nested Purple",
                SwatchHex = "#8B5CF6",
                Action = new RingAction { Command = "pen_color", Arg1 = "0xff00ff" }
            });
            RingLayoutStore.Save(items, path);

            var reloaded = RingLayoutStore.Load(path);
            Assert(reloaded[0].Label == "Custom Pen", "Edited label must persist");
            var reloadedGemini = reloaded.First(i => i.Id == "gemini");
            Assert(reloadedGemini.DirectAction.UrlOrApp == "https://gemini.google.com/app" && reloadedGemini.DirectAction.WindowMatch == "Google Gemini", "Edited Gemini OpenUrlOrApp must persist");
            Assert(reloaded[0].SubItems.Any(s => s.Id == "custom_sub_shortcut" && s.Action.Shortcut == "Ctrl+S"), "Custom sub-menu item must persist");
            Assert(reloaded[0].SubItems[0].SubItems.Any(n => n.Id == "custom_nested_item" && n.Label == "Nested Purple"), "Level-2 nested sub-menu item must persist");

            var reset = RingLayoutStore.ResetToDefaults(path);
            Assert(reset[0].Label == "Pen" && reset.Count == 11, "Reset must restore all 11 defaults");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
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
        Assert(AutoUpdateService.IsNewerVersion("v1.1.0", "1.0.0"), "1.1.0 > 1.0.0");
        Assert(!AutoUpdateService.IsNewerVersion("1.1.0", "1.1.0"), "1.1.0 == 1.1.0");

        string sampleJson = """
            {
              "tag_name": "v1.5.0",
              "body": "Improvements",
              "html_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/tag/v1.5.0",
              "assets": [
                { "name": "TatchiPenRingu-v1.5.0-win-x64.zip", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/101", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v1.5.0/TatchiPenRingu-v1.5.0-win-x64.zip" },
                { "name": "TatchiPenRingu-Setup-v1.5.0.exe", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/102", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v1.5.0/TatchiPenRingu-Setup-v1.5.0.exe" },
                { "name": "checksums.sha256", "url": "https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/103", "browser_download_url": "https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v1.5.0/checksums.sha256" }
              ]
            }
            """;

        var parsed = AutoUpdateService.ParseGitHubReleaseJson(sampleJson, "1.4.0");
        Assert(parsed.Success && parsed.UpdateAvailable, "Should detect v1.5.0 update");
        Assert(parsed.DownloadUrl!.EndsWith(".zip"), "Should detect zip asset");
        Assert(parsed.InstallerUrl!.EndsWith("Setup-v1.5.0.exe"), "Should detect Setup.exe asset");
        Assert(parsed.ChecksumUrl!.EndsWith("checksums.sha256"), "Should detect checksum asset");

        // Private-repo authenticated mode must select GitHub API asset endpoints and preserve filenames
        var privParsed = AutoUpdateService.ParseGitHubReleaseJson(sampleJson, "1.4.0", preferApiAssetUrls: true);
        Assert(privParsed.DownloadUrl!.StartsWith("https://api.github.com/"), "Private mode should use API asset URL");
        Assert(privParsed.DownloadFileName == "TatchiPenRingu-v1.5.0-win-x64.zip", "Private mode should preserve zip filename");
        Assert(privParsed.InstallerFileName == "TatchiPenRingu-Setup-v1.5.0.exe", "Private mode should preserve setup filename");

        var tmpFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpFile, "tatchipen-ringu-payload");
            var sha = AutoUpdateService.ComputeSha256Hex(tmpFile);
            string manifest = $"{sha}  TatchiPenRingu-v1.3.0-win-x64.zip\n";
            Assert(AutoUpdateService.VerifyChecksumManifest(manifest, "TatchiPenRingu-v1.3.0-win-x64.zip", sha), "Valid SHA-256 passes");
            Assert(!AutoUpdateService.VerifyChecksumManifest(manifest, "TatchiPenRingu-v1.3.0-win-x64.zip", new string('0', 64)), "Tampered SHA-256 fails");
        }
        finally
        {
            File.Delete(tmpFile);
        }
    }

    private static void TestHidDigitizerRotationMapping()
    {
        // Verify Win32 RID_DEVICE_INFO matches exact 32-byte native union size (prevents ERROR_INSUFFICIENT_BUFFER)
        int ridSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.RID_DEVICE_INFO>();
        Assert(ridSize == 32, $"RID_DEVICE_INFO must be exactly 32 bytes, got {ridSize}");

        // Landscape 0 deg (1920x1200)
        var (x0, y0) = Win32.MapNormalizedDigitizerToScreen(0.5, 0.25, 0, 0, 1920, 1200, 0);
        Assert(Math.Abs(x0 - 960) <= 1 && Math.Abs(y0 - 300) <= 1, $"0 deg mismatch: ({x0},{y0})");

        // Portrait 90 deg CW (1200x1920): rx = 1 - ny, ry = nx
        var (x90, y90) = Win32.MapNormalizedDigitizerToScreen(0.2, 0.8, 0, 0, 1200, 1920, 90);
        Assert(Math.Abs(x90 - 240) <= 1 && Math.Abs(y90 - 384) <= 1, $"90 deg mismatch: ({x90},{y90})");

        // Inverted 180 deg (1920x1200)
        var (x180, y180) = Win32.MapNormalizedDigitizerToScreen(0.25, 0.25, 0, 0, 1920, 1200, 180);
        Assert(Math.Abs(x180 - 1440) <= 1 && Math.Abs(y180 - 900) <= 1, $"180 deg mismatch: ({x180},{y180})");

        // Portrait 270 deg CW / 90 deg CCW (1200x1920): rx = ny, ry = 1 - nx
        var (x270, y270) = Win32.MapNormalizedDigitizerToScreen(0.25, 0.5, 0, 0, 1200, 1920, 270);
        Assert(Math.Abs(x270 - 600) <= 1 && Math.Abs(y270 - 1440) <= 1, $"270 deg mismatch: ({x270},{y270})");
    }

    private static void TestSecuritySanitizationAndHardening()
    {
        Assert(InputSanitizer.TryValidateLaunchTarget("https://gemini.google.com", out _, out _), "Valid https Gemini URL passes");
        Assert(!InputSanitizer.TryValidateLaunchTarget("javascript:alert(1)", out _, out _), "javascript: must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget("file:///C:/Windows/win.ini", out _, out _), "file:// must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget("ms-msdt:/id PCWDiagnostic", out _, out _), "ms-msdt: must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget(@"C:\Windows\System32\cmd.exe", out _, out _), "cmd.exe must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", out _, out _), "powershell.exe must be blocked");
        Assert(!InputSanitizer.TryValidateLaunchTarget(@"C:\app.exe && calc.exe", out _, out _), "Shell metacharacters must be blocked");

        Assert(InputSanitizer.TryValidateXournalCommand("pen_color", "0xff0000", "", out _), "Valid Xournal command passes");
        Assert(!InputSanitizer.TryValidateXournalCommand("pen|evil", "", "", out _), "Pipe injection in cmd blocked");
        Assert(!InputSanitizer.TryValidateXournalCommand("pen_color", "0xff0000|undo", "", out _), "Pipe injection in arg blocked");
        Assert(!InputSanitizer.TryValidateXournalCommand("unknown_cmd", "", "", out _), "Unknown Xournal command blocked");

        Assert(InputSanitizer.IsSafeDeviceInstanceId(@"HID\VID_04F3&PID_2514&COL01\5&1234ABCD&0&0000"), "Valid touchscreen ID passes");
        Assert(!InputSanitizer.IsSafeDeviceInstanceId(@"HID\VID_04F3&PID_2514&COL04\5&1234ABCD&0&0003"), "Stylus COL04 ID must be rejected");
        Assert(!InputSanitizer.IsSafeDeviceInstanceId(@"HID\X & calc.exe"), "Injected device ID must be rejected");

        var unsafeLayout = DefaultRingLayout.CreateDefaultItems();
        unsafeLayout[0].DirectAction = new RingAction { Kind = RingActionKind.OpenUrlOrApp, UrlOrApp = "javascript:void(0)" };
        Assert(!RingLayoutStore.ValidateLayout(unsafeLayout, out _), "Layout validation must reject unsafe action");
    }

    private static void TestAutoUpdaterSecurityAndZipSlip()
    {
        Assert(InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://github.com/veltz-org/TatchiPen-Ringu/releases/download/v1.4.0/checksums.sha256", out _), "Trusted GitHub HTTPS passes");
        Assert(InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://api.github.com/repos/veltz-org/TatchiPen-Ringu/releases/assets/123", out _), "Trusted GitHub API HTTPS passes");
        Assert(!InputSanitizer.TryValidateTrustedGitHubHttpsUrl("http://github.com/veltz-org/TatchiPen-Ringu/releases/download/v1.4.0/checksums.sha256", out _), "Plain HTTP must be blocked");
        Assert(!InputSanitizer.TryValidateTrustedGitHubHttpsUrl("https://evil.example.com/TatchiPenRingu-v1.4.0-win-x64.zip", out _), "Untrusted host must be blocked");

        // Untrusted asset URLs in release JSON must be ignored
        string spoofedJson = """
            {
              "tag_name": "v9.9.9",
              "html_url": "https://evil.example.com/fake",
              "assets": [
                { "name": "TatchiPenRingu-v9.9.9-win-x64.zip", "browser_download_url": "https://evil.example.com/TatchiPenRingu-v9.9.9-win-x64.zip" },
                { "name": "checksums.sha256", "browser_download_url": "http://github.com/insecure.sha256" }
              ]
            }
            """;
        var spoofParsed = AutoUpdateService.ParseGitHubReleaseJson(spoofedJson, "1.2.0");
        Assert(spoofParsed.DownloadUrl is null && spoofParsed.ChecksumUrl is null, "Untrusted/HTTP asset URLs must be stripped");

        // Zip-Slip traversal protection test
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

    private static void TestNoAlwaysOnKeyboardHook()
    {
        var settings = new AppSettings();
        using var hook = new InputHookService(System.Windows.Threading.Dispatcher.CurrentDispatcher, settings);
        Assert(!hook.IsKeyboardHookActive, "Keyboard hook MUST NOT be installed while ring is closed");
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

    private static void TestWheelStylesAndColorWheel()
    {
        var s = new AppSettings();
        Assert(s.WheelStyle == WheelVisualStyle.ClassicSegmented, "Default wheel style must be ClassicSegmented");
        Assert(s.WheelAccentColorHex == "#2574F5", "Default Color Wheel accent must be cobalt blue #2574F5");

        // Changing Color Wheel accent MUST propagate automatically across ALL 5 Wheel Styles
        s.WheelAccentColorHex = "#10B981";
        foreach (WheelVisualStyle style in Enum.GetValues<WheelVisualStyle>())
        {
            s.WheelStyle = style;
            var p = s.ResolveWheelPalette();
            Assert(InputSanitizer.IsValidHexColor(p.BaseHex), $"Style {style} BaseHex must be valid");
            Assert(p.ActiveHighlightHex == "#10B981", $"Style {style} must inherit unified Color Wheel accent #10B981, got {p.ActiveHighlightHex}");
        }

        s.WheelStyle = WheelVisualStyle.IconStyle;
        Assert(s.ResolveWheelPalette().AlternatingIconSegments, "IconStyle must enable alternating icon segments");

        // HSV <-> RGB Color Wheel round-trip verification
        string[] testHexes = ["#2574F5", "#10B981", "#F59E0B", "#F43F5E", "#8B5CF6", "#CBD5E1"];
        foreach (var hex in testHexes)
        {
            var col = ActionRingWindow.ParseHex(hex, Colors.Blue);
            var (h, sat, val) = ColorWheelControl.RgbToHsv(col);
            var roundTrip = ColorWheelControl.HsvToRgb(h, sat, val);
            Assert(Math.Abs(col.R - roundTrip.R) <= 2 && Math.Abs(col.G - roundTrip.G) <= 2 && Math.Abs(col.B - roundTrip.B) <= 2,
                $"HSV round-trip mismatch for {hex}: got {ColorWheelControl.FormatHex(roundTrip)}");
        }
    }

    private static void TestTouchKeyboardPreferences()
    {
        // Idempotent compact floating preference check on current user HKCU
        TouchKeyboardService.EnsureCompactFloatingPreferences();
        bool secondChanged = TouchKeyboardService.EnsureCompactFloatingPreferences();
        Assert(!secondChanged, "Second call to EnsureCompactFloatingPreferences should be idempotent");
        Assert(TouchKeyboardService.AreCompactFloatingPreferencesSet(), "Compact floating prefs must verify true");

        // Compact floating rect (426x379) on portrait 1200w & landscape 1920w
        var compactRect = new Win32.RECT { Left = 443, Top = 562, Right = 869, Bottom = 941 };
        Assert(TouchKeyboardService.ClassifyKeyboardRect(compactRect, 1200) == TouchKeyboardVisualState.FloatingCompact, "426px on 1200w is FloatingCompact");
        Assert(TouchKeyboardService.ClassifyKeyboardRect(compactRect, 1920) == TouchKeyboardVisualState.FloatingCompact, "426px on 1920w is FloatingCompact");

        // Full-width docked keyboard rects MUST be detected as Docked and rejected!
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
            File.WriteAllText(Path.Combine(installDir, "TatchiPenRingu.exe"), "GOOD_VERSION_1_1_0");
            File.WriteAllText(Path.Combine(stagedDir, "TatchiPenRingu.exe"), "CORRUPT_BROKEN_BINARY");

            AutoUpdateService.WriteAtomicSwapWithRollbackScript(scriptPath, currentPid: 0, stagedDir, installDir, backupDir, relaunchAfterSwap: false);

            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            proc.WaitForExit(10_000);

            string restored = File.ReadAllText(Path.Combine(installDir, "TatchiPenRingu.exe"));
            Assert(restored == "GOOD_VERSION_1_1_0", $"Rollback failed! Expected GOOD_VERSION_1_1_0, got: {restored}");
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
        var hook = new InputHookService(System.Windows.Threading.Dispatcher.CurrentDispatcher, settings);
        var scrollLock = new ScrollZoomLockService(settings, hook, bridge);

        var snapDir = Environment.GetEnvironmentVariable("TATCHIPEN_RENDER_DIR");
        if (!string.IsNullOrWhiteSpace(snapDir))
            Directory.CreateDirectory(snapDir);

        // 0. Verify embedded multi-size app icon (.ico) & transparent PNG resources load cleanly
        using (var ico = TrayIconService.CreateRingIcon(scrollLocked: false, paused: false))
            Assert(ico.Width >= 16 && ico.Height >= 16, "Active tray icon must load from embedded multi-size ICO");
        using (var icoLocked = TrayIconService.CreateRingIcon(scrollLocked: true, paused: false))
            Assert(icoLocked.Width >= 16 && icoLocked.Height >= 16, "Locked tray icon must render cleanly");
        using (var icoStream = typeof(TrayIconService).Assembly.GetManifestResourceStream("TatchiPenRingu.Resources.TatchiPenRingu.ico"))
        {
            Assert(icoStream is not null, "Embedded TatchiPenRingu.ico resource must exist");
            using var br = new BinaryReader(icoStream!);
            ushort reserved = br.ReadUInt16();
            ushort type = br.ReadUInt16();
            ushort count = br.ReadUInt16();
            Assert(reserved == 0 && type == 1 && count >= 6, $"ICO must be valid multi-size icon (>=6 frames), got type={type} count={count}");
        }

        // 1. Instantiate responsive 6-page Left-Rail MainWindow & verify both standard (1140x790) and narrow (900x660) layouts
        var mainWin = new MainWindow(settings, items, hook, bridge, scrollLock, kb, updater);
        mainWin.Width = 1140;
        mainWin.Height = 790;
        if (!string.IsNullOrWhiteSpace(snapDir))
        {
            mainWin.ShowActivated = false;
            mainWin.Left = -32000;
            mainWin.Top = -32000;
            mainWin.Show();
            for (int t = 0; t < 6; t++)
            {
                mainWin.SelectTab(t);
                mainWin.UpdateLayout();
                RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, $"main_page_{t}.png"), 1140, 790);
            }

            // Narrow responsive test on Wheel Style + Color Wheel (Page 2) and Nested Ring Editor (Page 3)
            mainWin.Width = 900;
            mainWin.Height = 660;
            mainWin.SelectTab(2);
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "main_page_2_narrow.png"), 900, 660);
            mainWin.SelectTab(3);
            mainWin.UpdateLayout();
            RenderFrameworkElementToPng(mainWin, Path.Combine(snapDir, "main_page_3_narrow.png"), 900, 660);
        }
        else
        {
            for (int t = 0; t < 6; t++) mainWin.SelectTab(t);
        }
        mainWin.AllowClose();
        mainWin.Close();

        // 2. Render Classic Segmented (with Level-1 + Level-2 nested concentric sub-arcs), Icon Style, Daylight & Corner Fold
        var ringWin = new ActionRingWindow(settings, items);
        var state = new XournalState { Tool = "pen", PenColor = 0x2574f5, PenSize = "medium", PageBg = "lined", BridgeResponded = true };

        // Classic Segmented + Level-1 & Level-2 Nested Concentric Sub-Arcs (Pen -> Colors) + Single Center Label check
        settings.WheelStyle = WheelVisualStyle.ClassicSegmented;
        settings.WheelAccentColorHex = "#2574F5";
        ringWin.ShowAtScreenPoint(960, 560, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 0, nestedSubIndex: 0);
        ringWin.UpdateLayout();
        Assert(!ringWin.IsTooltipPillVisible, "Single hover label rule: TooltipPill MUST stay hidden when center info circle is active!");
        Assert(ringWin.CenterReadoutTitleText == "Black Pen", $"Expected center readout 'Black Pen', got '{ringWin.CenterReadoutTitleText}'");
        if (!string.IsNullOrWhiteSpace(snapDir))
            RenderRingCropToPng(ringWin, Path.Combine(snapDir, "wheel_classic_nested_pen.png"), ringWin.RingCenterX - 380, ringWin.RingCenterY - 380, 760, 760);

        // Icon Style matching flat 2D vector app icon + Color Wheel accent check (Emerald #10B981)
        settings.WheelStyle = WheelVisualStyle.IconStyle;
        settings.WheelAccentColorHex = "#10B981";
        ringWin.ShowAtScreenPoint(960, 560, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 2, nestedSubIndex: 3); // Rulers & Shapes -> Shapes
        ringWin.UpdateLayout();
        if (!string.IsNullOrWhiteSpace(snapDir))
            RenderRingCropToPng(ringWin, Path.Combine(snapDir, "wheel_icon_style_emerald.png"), ringWin.RingCenterX - 380, ringWin.RingCenterY - 380, 760, 760);

        // Daylight High-Contrast with Cobalt Blue
        settings.WheelStyle = WheelVisualStyle.DaylightHighContrast;
        settings.WheelAccentColorHex = "#2574F5";
        ringWin.ShowAtScreenPoint(960, 560, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 4, nestedSubIndex: 1); // Page & Paper -> Paper Style
        ringWin.UpdateLayout();
        if (!string.IsNullOrWhiteSpace(snapDir))
            RenderRingCropToPng(ringWin, Path.Combine(snapDir, "wheel_daylight_page.png"), ringWin.RingCenterX - 380, ringWin.RingCenterY - 380, 760, 760);

        // Top-right corner inward fold check (Classic Segmented)
        settings.WheelStyle = WheelVisualStyle.ClassicSegmented;
        settings.WheelAccentColorHex = "#2574F5";
        ringWin.ShowAtScreenPoint(1900, 30, state, scrollZoomLocked: false);
        ringWin.ForceOpenSubRingForPreview(parentIndex: 2); // Rulers & Shapes in tight top-right corner
        ringWin.UpdateLayout();
        if (!string.IsNullOrWhiteSpace(snapDir))
            RenderRingCropToPng(ringWin, Path.Combine(snapDir, "wheel_corner_tr.png"), Math.Max(0, ringWin.Width - 640), 0, 640, 560);

        ringWin.HideRing("test_done", immediate: true);
        ringWin.Close();
        hook.Dispose();
    }

    private static void RenderFrameworkElementToPng(FrameworkElement el, string outPath, int width, int height)
    {
        el.Measure(new Size(width, height));
        el.Arrange(new Rect(0, 0, width, height));
        el.UpdateLayout();

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(11, 14, 20)), null, new Rect(0, 0, width, height));
            var vb = new VisualBrush(el) { Stretch = Stretch.Uniform };
            dc.DrawRectangle(vb, null, new Rect(0, 0, width, height));
        }
        rtb.Render(dv);
        SavePng(rtb, outPath);
    }

    private static void RenderRingCropToPng(ActionRingWindow ringWin, string outPath, double vx, double vy, int w, int h)
    {
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            // Light lined-notebook backdrop so dark frosted glass contrast + edge boundaries are super easy to inspect
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 247, 250)), null, new Rect(0, 0, w, h));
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
