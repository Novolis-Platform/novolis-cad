namespace Novolis.Cad.Query;

/// <summary>A rectangular prism with a vertical pivot. Angles in radians, increasing in the X/Z plane.</summary>
public readonly record struct SwingBox(double X, double Z, double HalfX, double HalfZ,
    double Bottom, double Top, double PivotX, double PivotZ, double From, double To)
{
    internal double Radius => double.Hypot(System.Math.Abs(X - PivotX) + HalfX, System.Math.Abs(Z - PivotZ) + HalfZ);
    internal bool Valid => HalfX > 0 && HalfZ > 0 && Top > Bottom && To >= From &&
        double.IsFinite(Radius + System.Math.Abs(From) + System.Math.Abs(To) + System.Math.Abs(Top) + System.Math.Abs(Bottom));
}

public enum SweepState { Clear, Intersection, Unresolved }
public readonly record struct SweepResult(SweepState State, SwingBox First, SwingBox Second);

/// <summary>Cover the Cartesian product of two independent angle intervals. No sampling fallback.</summary>
public static class PlanarSweep
{
    private readonly record struct Pose(double X, double Z, double C, double S, double Width, double Depth)
    {
        public double Support(double u, double v) =>
            Width * System.Math.Abs(C * u + S * v) + Depth * System.Math.Abs(C * v - S * u);
    }

    private static Pose AtMiddle(SwingBox b)
    {
        var (s, c) = System.Math.SinCos((b.From + b.To) / 2);
        double x = b.X - b.PivotX, z = b.Z - b.PivotZ;
        return new(b.PivotX + x * c - z * s, b.PivotZ + x * s + z * c, c, s, b.HalfX, b.HalfZ);
    }

    private static double Separation(Pose a, Pose b)
    {
        double Gap(double u, double v) => System.Math.Abs((b.X - a.X) * u + (b.Z - a.Z) * v)
            - a.Support(u, v) - b.Support(u, v);
        return System.Math.Max(System.Math.Max(Gap(a.C, a.S), Gap(-a.S, a.C)), System.Math.Max(Gap(b.C, b.S), Gap(-b.S, b.C)));
    }

    public static SweepResult Check(SwingBox first, SwingBox second, int budget = 100000)
    {
        if (!first.Valid || !second.Valid) return new(SweepState.Unresolved, first, second);
        if (first.Top <= second.Bottom || second.Top <= first.Bottom)
            return new(SweepState.Clear, first, second);
        var todo = new Stack<(SwingBox, SwingBox)>();
        todo.Push((first, second));
        while (todo.TryPop(out var pair))
        {
            var (a, b) = pair;
            var gap = Separation(AtMiddle(a), AtMiddle(b));
            // Maximum displacement from the midpoint is bounded by the arc length.
            double da = a.Radius * (a.To - a.From) / 2, db = b.Radius * (b.To - b.From) / 2;
            var guard = 1e-12 * (1 + System.Math.Abs(a.X) + System.Math.Abs(a.Z) + System.Math.Abs(b.X) + System.Math.Abs(b.Z)
                + a.Radius * (1 + System.Math.Abs(a.From) + System.Math.Abs(a.To))
                + b.Radius * (1 + System.Math.Abs(b.From) + System.Math.Abs(b.To)));
            if (gap > da + db + guard) continue;
            if (gap < -guard) return new(SweepState.Intersection, a, b);
            if (--budget <= 0 || da + db <= guard || !double.IsFinite(gap + da + db))
                return new(SweepState.Unresolved, a, b);
            if (da >= db)
            {
                double mid = (a.From + a.To) / 2;
                todo.Push((a with { To = mid }, b));
                todo.Push((a with { From = mid }, b));
            }
            else
            {
                double mid = (b.From + b.To) / 2;
                todo.Push((a, b with { To = mid }));
                todo.Push((a, b with { From = mid }));
            }
        }
        return new(SweepState.Clear, first, second);
    }
}