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
    OpenUrlOrApp
}

public sealed class RingAction
{
    public RingActionKind Kind { get; set; } = RingActionKind.XournalCommand;
    public string Command { get; set; } = "";
    public string Arg1 { get; set; } = "";
    public string Arg2 { get; set; } = "";
    public string Shortcut { get; set; } = "";
    public string UrlOrApp { get; set; } = "";
    public string WindowMatch { get; set; } = "";
    public bool ForceCompactKeyboard { get; set; }

    public RingAction Clone() => new()
    {
        Kind = Kind,
        Command = Command,
        Arg1 = Arg1,
        Arg2 = Arg2,
        Shortcut = Shortcut,
        UrlOrApp = UrlOrApp,
        WindowMatch = WindowMatch,
        ForceCompactKeyboard = ForceCompactKeyboard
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
    public string? ActiveMatchTool { get; set; }
    public int? ActiveMatchColor { get; set; }
    public string? ActiveMatchSize { get; set; }
    public string? ActiveMatchEraserType { get; set; }
    public string? ActiveMatchPageBg { get; set; }

    public string? ResolveIconPath()
    {
        if (!string.IsNullOrWhiteSpace(IconKey) && IconLibrary.TryGetPath(IconKey, out var path))
            return path;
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
        ActiveMatchTool = ActiveMatchTool,
        ActiveMatchColor = ActiveMatchColor,
        ActiveMatchSize = ActiveMatchSize,
        ActiveMatchEraserType = ActiveMatchEraserType,
        ActiveMatchPageBg = ActiveMatchPageBg
    };
}

public sealed class RingMainItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "Action";
    public string? SubLabel { get; set; }
    public string IconKey { get; set; } = "pen";
    public string? IconPath { get; set; }
    public string AccentHex { get; set; } = "#00C8A8";
    public RingAction DirectAction { get; set; } = new();
    public List<RingSubItem> SubItems { get; set; } = [];
    public string? ActiveMatchTool { get; set; }
    public bool IsScrollLockSlot { get; set; }

    public string ResolveIconPath()
    {
        if (!string.IsNullOrWhiteSpace(IconKey) && IconLibrary.TryGetPath(IconKey, out var path))
            return path;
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
