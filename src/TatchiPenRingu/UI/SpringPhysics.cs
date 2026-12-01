using TatchiPenRingu.Models;

namespace TatchiPenRingu.UI;

/// <summary>
/// Allocation-free 1D damped harmonic oscillator for crisp 60fps/120fps+ elastic UI motion.
/// </summary>
public struct Spring1D
{
    public double Value;
    public double Velocity;

    public Spring1D(double initialValue)
    {
        Value = initialValue;
        Velocity = 0.0;
    }

    public void Step(double target, double stiffness, double damping, double dt)
    {
        // 2-substep semi-implicit Euler stays rock-solid across 60Hz, 120Hz, 144Hz, and 240Hz displays
        double subDt = Math.Clamp(dt, 0.001, 0.033) * 0.5;
        for (int i = 0; i < 2; i++)
        {
            double accel = stiffness * (target - Value) - damping * Velocity;
            Velocity += accel * subDt;
            Value += Velocity * subDt;
        }
    }

    public bool IsSettled(double target, double posEps = 0.002, double velEps = 0.015)
        => Math.Abs(target - Value) < posEps && Math.Abs(Velocity) < velEps;

    public void Snap(double value)
    {
        Value = value;
        Velocity = 0.0;
    }
}

/// <summary>
/// Pure mathematical forgiving hit-testing against immutable logical coordinates so visual
/// magnetic pull and hover scaling NEVER introduce hit-test offset, flicker, or double-highlights.
/// Features clean center dead-zone + zero-gap sector matching across main ring and concentric sub-arcs.
/// </summary>
public static class RingHitTester
{
    public enum HitKind { None, CenterClose, MainBubble, SubBubble, NestedSubBubble }

    public readonly record struct HitResult(HitKind Kind, int Index);

    /// <summary>
    /// Forgiving radial sector + annular wedge hit-test with clean center dead-zone.
    /// Always returns at most ONE strictly deterministic target.
    /// </summary>
    public static HitResult HitTestRadial(
        double pointerX,
        double pointerY,
        double centerX,
        double centerY,
        double centerCloseRadius,
        double mainInnerRadius,
        double mainOuterRadius,
        int mainCount,
        IReadOnlyList<RingGeometry.SubArcSlot> subSlots,
        IReadOnlyList<RingGeometry.SubArcSlot> nestedSlots,
        double radialPad = 8.0,
        double anglePadDeg = 2.0)
    {
        double dx = pointerX - centerX;
        double dy = pointerY - centerY;
        double r = double.Hypot(dx, dy);
        double deg = Math.Atan2(dy, dx) * (180.0 / Math.PI);

        // Priority 1: Center close '×' hub is ALWAYS protected when pointer is strictly inside it!
        if (r <= centerCloseRadius)
            return new HitResult(HitKind.CenterClose, -1);

        // Priority 2: Open Level-2 nested sub-menu (exact forgiving annular wedge, never overlapping center close!)
        int nestedHit = HitTestSubSlots(r, deg, nestedSlots, centerCloseRadius, radialPad, anglePadDeg);
        if (nestedHit >= 0) return new HitResult(HitKind.NestedSubBubble, nestedHit);

        // Priority 3: Open Level-1 sub-menu (exact forgiving annular wedge, never overlapping center close!)
        int subHit = HitTestSubSlots(r, deg, subSlots, centerCloseRadius, radialPad, anglePadDeg);
        if (subHit >= 0) return new HitResult(HitKind.SubBubble, subHit);

        // Clean Dead-Zone between center close hub and main ring inner boundary -> None (zero accidental triggers!)
        if (r < mainInnerRadius || r > mainOuterRadius || mainCount <= 0)
            return new HitResult(HitKind.None, -1);

        // Priority 4: Zero-gap 360° angular sector matching across the main ring band
        double sliceDeg = 360.0 / mainCount;
        double offsetFromTop = NormalizeDeg360(deg - (-90.0 - sliceDeg * 0.5));
        int mainIdx = (int)Math.Floor(offsetFromTop / sliceDeg) % mainCount;
        if (mainIdx < 0) mainIdx += mainCount;
        return new HitResult(HitKind.MainBubble, mainIdx);
    }

    private static int HitTestSubSlots(
        double r,
        double deg,
        IReadOnlyList<RingGeometry.SubArcSlot> slots,
        double centerCloseRadius,
        double radialPad,
        double anglePadDeg)
    {
        if (slots.Count == 0) return -1;

        int bestIdx = -1;
        double bestScore = double.PositiveInfinity;

        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            double effectiveInner = s.IsInnerFold
                ? Math.Max(centerCloseRadius + 3.0, s.InnerR - 2.0)
                : s.InnerR - radialPad;
            double effectiveOuter = s.OuterR + (s.IsInnerFold ? 4.0 : radialPad);

            if (r < effectiveInner || r > effectiveOuter)
                continue;

            double halfSweep = (s.EndDeg - s.StartDeg) * 0.5 + anglePadDeg;
            double angErr = Math.Abs(ShortestAngleDiffDeg(deg, s.CenterDeg));
            if (angErr <= halfSweep)
            {
                // For 2-tier concentric arcs, prefer the band whose mid-radius is closest to r!
                double midR = (s.InnerR + s.OuterR) * 0.5;
                double score = angErr + Math.Abs(r - midR) * 0.25;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
        }
        return bestIdx;
    }

    public static double NormalizeDeg360(double deg)
    {
        double m = deg % 360.0;
        return m < 0 ? m + 360.0 : m;
    }

    public static double ShortestAngleDiffDeg(double aDeg, double bDeg)
    {
        double diff = (aDeg - bDeg + 540.0) % 360.0 - 180.0;
        return diff < -180.0 ? diff + 360.0 : diff;
    }

    /// <summary>
    /// Classic circular anchor hit-tester (kept for backward compatibility &amp; unit tests).
    /// </summary>
    public static HitResult HitTest(
        double pointerX,
        double pointerY,
        double centerX,
        double centerY,
        double centerHitRadius,
        IReadOnlyList<(double X, double Y)> mainAnchors,
        double mainHitRadius,
        IReadOnlyList<(double X, double Y)> subAnchors,
        double subHitRadius,
        IReadOnlyList<(double X, double Y)>? nestedSubAnchors = null,
        double nestedSubHitRadius = 0.0)
    {
        if (nestedSubAnchors is { Count: > 0 } && nestedSubHitRadius > 0)
        {
            int bestNested = -1;
            double bestNestedDistSq = nestedSubHitRadius * nestedSubHitRadius;
            for (int i = 0; i < nestedSubAnchors.Count; i++)
            {
                double dx = pointerX - nestedSubAnchors[i].X;
                double dy = pointerY - nestedSubAnchors[i].Y;
                double dSq = dx * dx + dy * dy;
                if (dSq <= bestNestedDistSq)
                {
                    bestNestedDistSq = dSq;
                    bestNested = i;
                }
            }
            if (bestNested >= 0) return new HitResult(HitKind.NestedSubBubble, bestNested);
        }

        int bestSub = -1;
        double bestSubDistSq = subHitRadius * subHitRadius;
        for (int i = 0; i < subAnchors.Count; i++)
        {
            double dx = pointerX - subAnchors[i].X;
            double dy = pointerY - subAnchors[i].Y;
            double dSq = dx * dx + dy * dy;
            if (dSq <= bestSubDistSq)
            {
                bestSubDistSq = dSq;
                bestSub = i;
            }
        }
        if (bestSub >= 0) return new HitResult(HitKind.SubBubble, bestSub);

        double cdx = pointerX - centerX;
        double cdy = pointerY - centerY;
        if ((cdx * cdx + cdy * cdy) <= centerHitRadius * centerHitRadius)
            return new HitResult(HitKind.CenterClose, -1);

        int bestMain = -1;
        double bestMainDistSq = mainHitRadius * mainHitRadius;
        for (int i = 0; i < mainAnchors.Count; i++)
        {
            double dx = pointerX - mainAnchors[i].X;
            double dy = pointerY - mainAnchors[i].Y;
            double dSq = dx * dx + dy * dy;
            if (dSq <= bestMainDistSq)
            {
                bestMainDistSq = dSq;
                bestMain = i;
            }
        }
        if (bestMain >= 0) return new HitResult(HitKind.MainBubble, bestMain);

        return new HitResult(HitKind.None, -1);
    }

    public static (double OffsetX, double OffsetY) ComputeMagneticPull(
        double pointerX,
        double pointerY,
        double anchorX,
        double anchorY,
        double strength,
        double maxPullDip)
    {
        if (strength <= 0.001 || maxPullDip <= 0.001) return (0.0, 0.0);

        double dx = (pointerX - anchorX) * 0.20 * strength;
        double dy = (pointerY - anchorY) * 0.20 * strength;
        double mag = double.Hypot(dx, dy);
        if (mag > maxPullDip && mag > 1e-6)
        {
            double k = maxPullDip / mag;
            dx *= k;
            dy *= k;
        }
        return (dx, dy);
    }
}
