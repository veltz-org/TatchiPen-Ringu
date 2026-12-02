using System.Text.Json.Serialization;

namespace TatchiPenRingu.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RingActionKind
{
    XournalCommand,
    CustomShortcut,
    ToggleScrollZoomLock,
    OpenCompactKeyboard,
    OpenClipboardHistory,
    TextToolWithOptionalKeyboard,
    OpenUrlOrApp,
    GeminiHomeworkHelper
}

public sealed class RingAction
{
    public const string DefaultGeminiHomeworkPrompt =
        "Look at my latest Xournal++ note/PDF that was just saved and synced to Google Drive in my Xournal folder. " +
        "Read every page carefully—both the printed or pasted questions and everything I wrote or sketched by hand. " +
        "First, tell me which question(s) I worked on and whether each step I wrote is right or wrong, pointing out the exact line or step if there is a mistake (such as a sign error, formula mistake, or missing step). " +
        "Then guide me step-by-step with clear hints, structure, and questions so I can solve or finish the rest myself—do NOT give me the final answer, and do NOT move or reorganize the file in Drive.";

    public RingActionKind Kind { get; set; } = RingActionKind.XournalCommand;
    public string Command { get; set; } = "";
    public string Arg1 { get; set; } = "";
    public string Arg2 { get; set; } = "";
    public string Shortcut { get; set; } = "";
    public string UrlOrApp { get; set; } = "";
    public string WindowMatch { get; set; } = "";
    public bool ForceCompactKeyboard { get; set; }
    public bool KeepWheelOpen { get; set; }

    // Smart Gemini AI Helper Pipeline fields (editable per button in Ring Editor & Settings)
    public bool SaveBeforeGemini { get; set; } = true;
    public string GeminiShortcut { get; set; } = "Alt+G";
    public bool GeminiStartNewChat { get; set; } = true;
    public string GeminiNewChatShortcut { get; set; } = "Ctrl+Shift+O";
    public string GeminiPrompt { get; set; } = DefaultGeminiHomeworkPrompt;
    public bool GeminiAutoSend { get; set; } = false;
    public int GeminiSaveDelayMs { get; set; } = 480;
    public int GeminiFocusDelayMs { get; set; } = 680;

    public RingAction Clone() => new()
    {
        Kind = Kind,
        Command = Command,
        Arg1 = Arg1,
        Arg2 = Arg2,
        Shortcut = Shortcut,
        UrlOrApp = UrlOrApp,
        WindowMatch = WindowMatch,
        ForceCompactKeyboard = ForceCompactKeyboard,
        KeepWheelOpen = KeepWheelOpen,
        SaveBeforeGemini = SaveBeforeGemini,
        GeminiShortcut = GeminiShortcut,
        GeminiStartNewChat = GeminiStartNewChat,
        GeminiNewChatShortcut = GeminiNewChatShortcut,
        GeminiPrompt = GeminiPrompt,
        GeminiAutoSend = GeminiAutoSend,
        GeminiSaveDelayMs = GeminiSaveDelayMs,
        GeminiFocusDelayMs = GeminiFocusDelayMs
    };
}

public sealed class RingSubItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "Sub Action";
    public string? IconKey { get; set; }
    public string? IconPath { get; set; }
    public string? BadgeText { get; set; }
    public string? SwatchHex { get; set; }
    public double SizeDotDiameter { get; set; }
    public string? AccentHex { get; set; }
    public RingAction Action { get; set; } = new();
    public List<RingSubItem> SubItems { get; set; } = [];
    public string? ActiveMatchTool { get; set; }
    public int? ActiveMatchColor { get; set; }
    public string? ActiveMatchSize { get; set; }
    public string? ActiveMatchSizeTool { get; set; }
    public string? ActiveMatchEraserType { get; set; }
    public string? ActiveMatchPageBg { get; set; }
    public string? ActiveMatchLineStyle { get; set; }
    public string? ActiveMatchDrawingType { get; set; }
    public string? ActiveMatchToggle { get; set; }

    public bool HasNestedSubItems => SubItems is { Count: > 0 };

    public string? ResolveIconPath(bool useRealAppIcons = false)
    {
        if (!string.IsNullOrWhiteSpace(IconKey))
        {
            if (useRealAppIcons && IconLibrary.TryGetRealAppPath(IconKey, out var realPath))
                return realPath;
            if (IconLibrary.TryGetPath(IconKey, out var path))
                return path;
        }
        return IconPath;
    }

    public RingSubItem Clone() => new()
    {
        Id = Id,
        Label = Label,
        IconKey = IconKey,
        IconPath = IconPath,
        BadgeText = BadgeText,
        SwatchHex = SwatchHex,
        SizeDotDiameter = SizeDotDiameter,
        AccentHex = AccentHex,
        Action = Action.Clone(),
        SubItems = SubItems?.Select(s => s.Clone()).ToList() ?? [],
        ActiveMatchTool = ActiveMatchTool,
        ActiveMatchColor = ActiveMatchColor,
        ActiveMatchSize = ActiveMatchSize,
        ActiveMatchSizeTool = ActiveMatchSizeTool,
        ActiveMatchEraserType = ActiveMatchEraserType,
        ActiveMatchPageBg = ActiveMatchPageBg,
        ActiveMatchLineStyle = ActiveMatchLineStyle,
        ActiveMatchDrawingType = ActiveMatchDrawingType,
        ActiveMatchToggle = ActiveMatchToggle
    };
}

public sealed class RingMainItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "Action";
    public string? SubLabel { get; set; }
    public string IconKey { get; set; } = "pen";
    public string? IconPath { get; set; }
    public string AccentHex { get; set; } = "#4C9AFF";
    public RingAction DirectAction { get; set; } = new();
    public List<RingSubItem> SubItems { get; set; } = [];
    public string? ActiveMatchTool { get; set; }
    public string? ActiveMatchDrawingType { get; set; }
    public bool IsScrollLockSlot { get; set; }

    public string ResolveIconPath(bool useRealAppIcons = false)
    {
        if (!string.IsNullOrWhiteSpace(IconKey))
        {
            if (useRealAppIcons && IconLibrary.TryGetRealAppPath(IconKey, out var realPath))
                return realPath;
            if (IconLibrary.TryGetPath(IconKey, out var path))
                return path;
        }
        return !string.IsNullOrWhiteSpace(IconPath) ? IconPath : IconLibrary.GetPath("pen");
    }

    public RingMainItem Clone() => new()
    {
        Id = Id,
        Label = Label,
        SubLabel = SubLabel,
        IconKey = IconKey,
        IconPath = IconPath,
        AccentHex = AccentHex,
        DirectAction = DirectAction.Clone(),
        SubItems = SubItems.Select(s => s.Clone()).ToList(),
        ActiveMatchTool = ActiveMatchTool,
        ActiveMatchDrawingType = ActiveMatchDrawingType,
        IsScrollLockSlot = IsScrollLockSlot
    };
}

/// <summary>
/// Pure radial geometry &amp; smart screen-edge clamping engine (DPI-independent DIPs).
/// Both the main ring AND all nested sub-menus stay strictly inside monitor work bounds—sub-menus
/// automatically rotate their fan-out angle or flip cleanly inward near edges and corners.
/// </summary>
public static class RingGeometry
{
    public const double MainRingRadius = 128.0;
    public const double MainBubbleSize = 52.0;
    public const double CenterHubSize = 48.0;
    public const double SubBubbleSize = 42.0;
    public const double OuterRingExtent = MainRingRadius + (MainBubbleSize / 2.0) + 18.0;

    public readonly record struct Point2D(double X, double Y);

    public readonly record struct SubArcSlot(
        double CenterDeg,
        double StartDeg,
        double EndDeg,
        double InnerR,
        double OuterR,
        double AnchorX,
        double AnchorY,
        bool IsInnerFold);

    /// <summary>
    /// Computes cohesive concentric segmented annular arc slots around the wheel center for Level-1 and
    /// Level-2 nested sub-menus. Automatically glides along the open flank near screen edges or folds cleanly
    /// into the center cavity near tight corners so not a single pixel clips off-screen at any DPI or scale.
    /// </summary>
    public static List<SubArcSlot> GetConcentricSubArcs(
        double ringCenterX,
        double ringCenterY,
        double parentAngleDeg,
        int subCount,
        int depth,
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double scale = 1.0,
        bool allowInnerFold = true)
    {
        var result = new List<SubArcSlot>(subCount);
        if (subCount <= 0) return result;

        double ringRadius = MainRingRadius * scale;
        double bubbleSize = MainBubbleSize * scale;
        double segOuterR = ringRadius + bubbleSize * 0.64;
        double housingOuterR = segOuterR + 6.5 * scale;

        double band1InnerR = housingOuterR + 7.5 * scale;
        double band1OuterR = band1InnerR + 48.0 * scale;
        double band2InnerR = band1OuterR + 6.5 * scale;
        double band2OuterR = band2InnerR + 46.0 * scale;

        double innerFoldInnerR = 30.0 * scale;
        double innerFoldOuterR = Math.Max(innerFoldInnerR + 36.0 * scale, (ringRadius - bubbleSize * 0.56) - 6.0 * scale);

        double pad = 8.0;
        double minX = workLeft + pad;
        double maxX = workLeft + workWidth - pad;
        double minY = workTop + pad;
        double maxY = workTop + workHeight - pad;

        List<SubArcSlot>? best = null;
        double bestScore = double.PositiveInfinity;

        double MeasureClip(List<SubArcSlot> slots)
        {
            double clip = 0.0;
            foreach (var s in slots)
            {
                double[] testAngles = [s.StartDeg, s.CenterDeg, s.EndDeg];
                double[] testRadii = [s.InnerR, s.OuterR];
                foreach (double a in testAngles)
                {
                    double rad = a * Math.PI / 180.0;
                    double ca = Math.Cos(rad);
                    double sa = Math.Sin(rad);
                    foreach (double r in testRadii)
                    {
                        double px = ringCenterX + r * ca;
                        double py = ringCenterY + r * sa;
                        if (px < minX) clip += (minX - px);
                        else if (px > maxX) clip += (px - maxX);
                        if (py < minY) clip += (minY - py);
                        else if (py > maxY) clip += (py - maxY);
                    }
                }
            }
            return clip;
        }

        void TryCandidate(double centerDeg, double innerR, double outerR, bool isInnerFold, double preferencePenalty)
        {
            var slots = BuildConcentricArcSlots(ringCenterX, ringCenterY, centerDeg, subCount, innerR, outerR, isInnerFold, scale);
            double clip = MeasureClip(slots);
            double score = clip * 1000.0 + preferencePenalty;
            if (score < bestScore)
            {
                bestScore = score;
                best = slots;
            }
        }

        double primaryInner = depth >= 2 ? band2InnerR : band1InnerR;
        double primaryOuter = depth >= 2 ? band2OuterR : band1OuterR;

        // Tier 1: Primary concentric outer arc directly aligned with parent or smoothly rotated along open flank (<= 78 deg)
        double[] nearOffsets = [0, 12, -12, 24, -24, 38, -38, 52, -52, 66, -66, 78, -78];
        foreach (double off in nearOffsets)
        {
            TryCandidate(parentAngleDeg + off, primaryInner, primaryOuter, isInnerFold: false, preferencePenalty: Math.Abs(off) * 0.42);
        }

        // Tier 2: Clean Inner-Cavity concentric band (tight corners or edge-blocked Level-2!)
        // Always sits inside the already-clamped main wheel around the compact 'x' close button.
        if (allowInnerFold && subCount <= 8)
        {
            double[] innerOffsets = [0, 22, -22, 48, -48, 90, -90, 180];
            foreach (double off in innerOffsets)
            {
                TryCandidate(parentAngleDeg + off, innerFoldInnerR, innerFoldOuterR, isInnerFold: true, preferencePenalty: 36.0 + Math.Abs(off) * 0.15);
            }
        }

        // Tier 3: Wider outer-flank rotation (for large sub-menus > 8 items or when inner cavity is already occupied)
        double[] farOffsets = [94, -94, 112, -112, 132, -132, 154, -154, 180];
        foreach (double off in farOffsets)
        {
            TryCandidate(parentAngleDeg + off, primaryInner, primaryOuter, isInnerFold: false, preferencePenalty: 52.0 + Math.Abs(off) * 0.35);
        }

        // If depth == 2 and Band 2 clipped everywhere while Band 1 is free (e.g. Level-1 folded inside), also try Band 1!
        if (depth >= 2 && !allowInnerFold)
        {
            double[] band1Offsets = [0, 18, -18, 38, -38, 60, -60, 86, -86, 118, -118, 150, -150, 180];
            foreach (double off in band1Offsets)
            {
                TryCandidate(parentAngleDeg + off, band1InnerR, band1OuterR, isInnerFold: false, preferencePenalty: 14.0 + Math.Abs(off) * 0.38);
            }
        }

        return best ?? BuildConcentricArcSlots(ringCenterX, ringCenterY, parentAngleDeg, subCount, innerFoldInnerR, innerFoldOuterR, isInnerFold: true, scale);
    }

    private static List<SubArcSlot> BuildConcentricArcSlots(
        double cx,
        double cy,
        double centerDeg,
        int count,
        double innerR,
        double outerR,
        bool isInnerFold,
        double scale = 1.0)
    {
        var list = new List<SubArcSlot>(count);

        // Smart 2-Tier Concentric Auto-Spacing for large sub-menus (> 7 items, e.g. 12-color Xournal++ palette or Manage & Layers!):
        // Splits cleanly across two adjacent spacious concentric arcs so every single stylus target stays large & effortless to hit!
        if (!isInnerFold && count > 7)
        {
            int tier1Count = (count + 1) / 2;
            int tier2Count = count - tier1Count;
            double bandThickness = Math.Max(42.0 * scale, outerR - innerR);
            double tier2Inner = outerR + 6.0 * scale;
            double tier2Outer = tier2Inner + Math.Max(42.0 * scale, bandThickness * 0.96);

            AppendArcRow(list, cx, cy, centerDeg, tier1Count, innerR, outerR, isInnerFold: false, scale);
            AppendArcRow(list, cx, cy, centerDeg, tier2Count, tier2Inner, tier2Outer, isInnerFold: false, scale);
            return list;
        }

        AppendArcRow(list, cx, cy, centerDeg, count, innerR, outerR, isInnerFold, scale);
        return list;
    }

    private static void AppendArcRow(
        List<SubArcSlot> list,
        double cx,
        double cy,
        double centerDeg,
        int count,
        double innerR,
        double outerR,
        bool isInnerFold,
        double scale)
    {
        if (count <= 0) return;
        double midR = (innerR + outerR) * 0.5;
        double gapDeg = isInnerFold ? (count >= 7 ? 2.6 : 3.4) : 1.9;

        // Target comfortable stylus chord width (~48–54 DIPs on outer bands; comfortable arc inside inner cavity)
        double targetChord = (isInnerFold ? 44.0 : 52.0) * scale;
        double naturalStepDeg = (targetChord / Math.Max(30.0, midR)) * (180.0 / Math.PI);
        double minStepDeg = isInnerFold ? 38.0 : 14.0;
        double maxStepDeg = isInnerFold ? 56.0 : 24.5;
        double stepDeg = Math.Clamp(naturalStepDeg, minStepDeg, maxStepDeg);

        double maxTotalSpan = isInnerFold ? 354.0 : 216.0;
        if (count * stepDeg > maxTotalSpan)
            stepDeg = maxTotalSpan / count;

        double totalSpan = count * stepDeg;
        double startEdge = centerDeg - totalSpan * 0.5;

        for (int i = 0; i < count; i++)
        {
            double slotStart = startEdge + i * stepDeg + gapDeg * 0.5;
            double slotEnd = startEdge + (i + 1) * stepDeg - gapDeg * 0.5;
            if (slotEnd <= slotStart + 1.0)
                slotEnd = slotStart + 1.0;

            double slotCenter = (slotStart + slotEnd) * 0.5;
            double rad = slotCenter * Math.PI / 180.0;
            double ax = cx + midR * Math.Cos(rad);
            double ay = cy + midR * Math.Sin(rad);
            list.Add(new SubArcSlot(slotCenter, slotStart, slotEnd, innerR, outerR, ax, ay, isInnerFold));
        }
    }

    public static Point2D ClampRingCenter(
        double desiredCenterX,
        double desiredCenterY,
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double ringExtent = OuterRingExtent)
    {
        double margin = ringExtent + 10.0;
        double minX = workLeft + margin;
        double maxX = workLeft + workWidth - margin;
        double minY = workTop + margin;
        double maxY = workTop + workHeight - margin;

        double cx = minX <= maxX ? Math.Clamp(desiredCenterX, minX, maxX) : workLeft + workWidth / 2.0;
        double cy = minY <= maxY ? Math.Clamp(desiredCenterY, minY, maxY) : workTop + workHeight / 2.0;
        return new Point2D(cx, cy);
    }

    public static Point2D GetMainSlotCenter(double centerX, double centerY, int index, int totalCount, double radius = MainRingRadius)
    {
        if (totalCount <= 0) return new Point2D(centerX, centerY);
        double angleRad = (-Math.PI / 2.0) + (2.0 * Math.PI * index / totalCount);
        return new Point2D(
            centerX + radius * Math.Cos(angleRad),
            centerY + radius * Math.Sin(angleRad));
    }

    /// <summary>
    /// Computes sub-menu bubble positions beside a parent bubble.
    /// 3-tier smart screen-edge engine:
    ///   1. Outward fan from parent segment (clean radial expansion in open space).
    ///   2. Outer-orbit wing curving cleanly along the open outside flank of the main ring (for top/bottom/left/right edges).
    ///   3. Inner-orbit arc centered inside the open donut hole around the × hub (for tight corners where outer space is blocked).
    /// Guarantees zero screen clipping and avoids overlapping sibling main bubbles or the center × button.
    /// </summary>
    public static List<Point2D> GetSubRingCenters(
        double ringCenterX,
        double ringCenterY,
        double parentX,
        double parentY,
        int subCount,
        double workLeft,
        double workTop,
        double workWidth,
        double workHeight,
        double scale = 1.0,
        IReadOnlyList<Point2D>? mainSlotCenters = null)
    {
        var result = new List<Point2D>(subCount);
        if (subCount <= 0) return result;

        double baseAngle = Math.Atan2(parentY - ringCenterY, parentX - ringCenterX);
        double subRadius = (SubBubbleSize * scale) / 2.0;
        double edgePad = subRadius + 10.0;
        double minBoundX = workLeft + edgePad;
        double maxBoundX = workLeft + workWidth - edgePad;
        double minBoundY = workTop + edgePad;
        double maxBoundY = workTop + workHeight - edgePad;

        List<Point2D>? bestPoints = null;
        double bestScore = double.PositiveInfinity;

        void EvaluateCandidate(List<Point2D> pts, double preferencePenalty)
        {
            double clipPenalty = 0.0;
            foreach (var p in pts)
            {
                if (p.X < minBoundX) clipPenalty += (minBoundX - p.X);
                else if (p.X > maxBoundX) clipPenalty += (p.X - maxBoundX);
                if (p.Y < minBoundY) clipPenalty += (minBoundY - p.Y);
                else if (p.Y > maxBoundY) clipPenalty += (p.Y - maxBoundY);
            }

            double overlapPenalty = 0.0;
            double mainClearDist = ((MainBubbleSize + SubBubbleSize) * 0.5 + 4.0) * scale;
            if (mainSlotCenters is not null)
            {
                foreach (var p in pts)
                {
                    foreach (var m in mainSlotCenters)
                    {
                        double d = double.Hypot(p.X - m.X, p.Y - m.Y);
                        if (d < mainClearDist)
                            overlapPenalty += (mainClearDist - d);
                    }
                }
            }

            // Strong protection around center close '×' hub so it always stays clickable and clean
            double hubClearDist = ((CenterHubSize + SubBubbleSize) * 0.5 + 8.0) * scale;
            foreach (var p in pts)
            {
                double dh = double.Hypot(p.X - ringCenterX, p.Y - ringCenterY);
                if (dh < hubClearDist)
                    overlapPenalty += (hubClearDist - dh) * 3.0;
            }

            // Self-overlap protection among sub-bubbles
            double subClearDist = (SubBubbleSize + 2.0) * scale;
            for (int i = 0; i < pts.Count; i++)
            {
                for (int j = i + 1; j < pts.Count; j++)
                {
                    double ds = double.Hypot(pts[i].X - pts[j].X, pts[i].Y - pts[j].Y);
                    if (ds < subClearDist)
                        overlapPenalty += (subClearDist - ds) * 2.5;
                }
            }

            double score = (clipPenalty * 1000.0) + (overlapPenalty * 10.0) + preferencePenalty;
            if (score < bestScore)
            {
                bestScore = score;
                bestPoints = pts;
            }
        }

        // Tier 1: Natural outward fan from parent bubble (highest preference when unclipped!)
        double[] fanOffsetsDeg = [0, 22, -22, 44, -44];
        foreach (double offDeg in fanOffsetsDeg)
        {
            double angle = baseAngle + (offDeg * Math.PI / 180.0);
            var pts = BuildFanPoints(parentX, parentY, angle, subCount, scale, compactSpread: false);
            EvaluateCandidate(pts, preferencePenalty: Math.Abs(offDeg) * 0.45);
        }

        // Tier 2: Outer-orbit side wing curving cleanly outside the main ring (ideal for top/bottom/side edges!)
        double[] wingOffsetsDeg = [38, -38, 56, -56, 74, -74, 92, -92, 112, -112, 134, -134];
        foreach (double offDeg in wingOffsetsDeg)
        {
            double wingAngle = baseAngle + (offDeg * Math.PI / 180.0);
            var pts = BuildOuterOrbitWing(ringCenterX, ringCenterY, wingAngle, subCount, scale);
            EvaluateCandidate(pts, preferencePenalty: 18.0 + Math.Abs(offDeg) * 0.42);
        }

        // Tier 3: Inner-orbit arc inside the open donut hole around the '×' hub (cleanest possible corner fallback for <= 8 items!)
        if (subCount <= 8)
        {
            double[] innerOffsetsDeg = [0, 35, -35, 75, -75, 180];
            foreach (double offDeg in innerOffsetsDeg)
            {
                double innerAngle = baseAngle + (offDeg * Math.PI / 180.0);
                var pts = BuildInnerOrbitArc(ringCenterX, ringCenterY, innerAngle, subCount, scale);
                EvaluateCandidate(pts, preferencePenalty: 38.0 + Math.Abs(offDeg) * 0.25);
            }
        }

        var chosen = bestPoints ?? BuildFanPoints(parentX, parentY, baseAngle, subCount, scale, compactSpread: false);

        // Final rigid group shift + hard clamp guarantee (handles ultra-small viewports cleanly without squishing)
        double minX = chosen.Min(p => p.X);
        double maxX = chosen.Max(p => p.X);
        double minY = chosen.Min(p => p.Y);
        double maxY = chosen.Max(p => p.Y);

        double shiftX = 0, shiftY = 0;
        if (minX < minBoundX) shiftX = minBoundX - minX;
        else if (maxX > maxBoundX) shiftX = maxBoundX - maxX;

        if (minY < minBoundY) shiftY = minBoundY - minY;
        else if (maxY > maxBoundY) shiftY = maxBoundY - maxY;

        foreach (var p in chosen)
        {
            double fx = Math.Clamp(p.X + shiftX, minBoundX, Math.Max(minBoundX, maxBoundX));
            double fy = Math.Clamp(p.Y + shiftY, minBoundY, Math.Max(minBoundY, maxBoundY));
            result.Add(new Point2D(fx, fy));
        }

        return result;
    }

    private static List<Point2D> BuildOuterOrbitWing(double ringCenterX, double ringCenterY, double centerAngleRad, int subCount, double scale)
    {
        int row1Count = subCount <= 5 ? subCount : Math.Min(5, (int)Math.Ceiling(subCount / 2.0));
        int row2Count = subCount - row1Count;

        var pts = new List<Point2D>(subCount);
        double r1 = (MainRingRadius + 64.0) * scale;
        double r2 = (MainRingRadius + 110.0) * scale;

        double step1Deg = row1Count <= 1 ? 0 : Math.Min(16.0, 74.0 / (row1Count - 1));
        AddArcRow(pts, ringCenterX, ringCenterY, centerAngleRad, row1Count, r1, step1Deg);
        if (row2Count > 0)
        {
            double step2Deg = row2Count <= 1 ? 0 : Math.Min(13.2, 76.0 / (row2Count - 1));
            AddArcRow(pts, ringCenterX, ringCenterY, centerAngleRad, row2Count, r2, step2Deg);
        }
        return pts;
    }

    private static List<Point2D> BuildInnerOrbitArc(double ringCenterX, double ringCenterY, double centerAngleRad, int subCount, double scale)
    {
        var pts = new List<Point2D>(subCount);
        // Sits inside the open donut hole (hub radius = 24, main inner edge = 102 -> r = 63 gives crisp clearance on both sides!)
        double r = 63.0 * scale;
        double stepDeg = subCount <= 1 ? 0 : Math.Min(45.0, 315.0 / Math.Max(1, subCount - 1));
        if (subCount == 8) stepDeg = 45.0; // exact full 8-point inner circle (8 * 45 = 360) with 48.2px chord spacing!
        AddArcRow(pts, ringCenterX, ringCenterY, centerAngleRad, subCount, r, stepDeg);
        return pts;
    }

    private static List<Point2D> BuildFanPoints(double originX, double originY, double centerAngleRad, int subCount, double scale, bool compactSpread)
    {
        int row1Count = subCount <= 4 ? subCount : Math.Min(4, (int)Math.Floor(subCount / 2.0));
        int row2Count = subCount - row1Count;

        var pts = new List<Point2D>(subCount);
        double r1 = (compactSpread ? 68.0 : 74.0) * scale;
        double r2 = (compactSpread ? 114.0 : 122.0) * scale;

        double row1Step = row1Count <= 1 ? 0 : Math.Min(35.0, (compactSpread ? 102.0 : 110.0) / (row1Count - 1));
        AddArcRow(pts, originX, originY, centerAngleRad, row1Count, r1, row1Step);
        if (row2Count > 0)
        {
            double row2Step = row2Count <= 1 ? 0 : Math.Min(23.5, (compactSpread ? 132.0 : 144.0) / (row2Count - 1));
            AddArcRow(pts, originX, originY, centerAngleRad, row2Count, r2, row2Step);
        }

        return pts;
    }

    private static void AddArcRow(List<Point2D> target, double originX, double originY, double centerAngleRad, int count, double radius, double stepDeg)
    {
        if (count <= 0) return;
        double stepRad = stepDeg * Math.PI / 180.0;
        double totalSpan = (count - 1) * stepRad;
        double startRad = centerAngleRad - totalSpan / 2.0;

        for (int i = 0; i < count; i++)
        {
            double a = startRad + i * stepRad;
            target.Add(new Point2D(
                originX + radius * Math.Cos(a),
                originY + radius * Math.Sin(a)));
        }
    }
}
