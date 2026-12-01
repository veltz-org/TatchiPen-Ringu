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

    public bool IsSettled(double target, double posEps = 0.002, double velEps = 0.01)
        => Math.Abs(target - Value) < posEps && Math.Abs(Velocity) < velEps;

    public void Snap(double value)
    {
        Value = value;
        Velocity = 0.0;
    }
}

/// <summary>
/// Pure mathematical hit-testing against immutable logical anchor coordinates so visual
/// magnetic pull and hover scaling NEVER introduce hit-test offset or oscillation.
/// </summary>
public static class RingHitTester
{
    public enum HitKind { None, CenterClose, MainBubble, SubBubble, NestedSubBubble }

    public readonly record struct HitResult(HitKind Kind, int Index);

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
        // Priority 1: Open Level-2 nested sub-menu anchors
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

        // Priority 2: Open Level-1 sub-ring anchors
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

        // Priority 3: Center close hub
        double cdx = pointerX - centerX;
        double cdy = pointerY - centerY;
        if ((cdx * cdx + cdy * cdy) <= centerHitRadius * centerHitRadius)
            return new HitResult(HitKind.CenterClose, -1);

        // Priority 4: Main ring anchors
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

        double dx = (pointerX - anchorX) * 0.22 * strength;
        double dy = (pointerY - anchorY) * 0.22 * strength;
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
