using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Right-handed sketch plane. Local X follows <see cref="U"/>, local Y follows <see cref="V"/>.</summary>
public readonly record struct CadSketchFrame(Vector3 Origin, Vector3 U, Vector3 V, Vector3 Normal)
{
    public static CadSketchFrame FromSketch(CadEntity sketch)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        var origin = sketch.Center is { Length: >= 3 }
            ? CadVec.To(sketch.Center)
            : sketch.PlanePoint is { Length: >= 3 }
                ? CadVec.To(sketch.PlanePoint)
                : Vector3.Zero;
        var normal = sketch.Normal is { Length: >= 3 }
            ? CadVec.To(sketch.Normal)
            : Vector3.UnitY;
        if (normal.LengthSquared() < 1e-12f)
            normal = Vector3.UnitY;
        normal = Vector3.Normalize(normal);

        var u = sketch.Axis is { Length: >= 3 } ? CadVec.To(sketch.Axis) : Vector3.Zero;
        u -= normal * Vector3.Dot(u, normal);
        if (u.LengthSquared() < 1e-12f)
            u = MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, normal));
        else
            u = Vector3.Normalize(u);

        var v = Vector3.Normalize(Vector3.Cross(normal, u));
        return new CadSketchFrame(origin, u, v, normal);
    }

    public static CadSketchFrame Ground(float elevation = 0f) =>
        new(new Vector3(0f, elevation, 0f), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);

    public static CadSketchFrame Front(float station = 0f) =>
        new(new Vector3(0f, 0f, station), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

    public static CadSketchFrame Right(float station = 0f) =>
        new(new Vector3(station, 0f, 0f), Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX);

    /// <summary>
    /// Picks a principal plane from coplanar points. Ground when Y is constant,
    /// Front when Z is constant, Right when X is constant.
    /// </summary>
    public static CadSketchFrame FromPoints(IReadOnlyList<Vector3> points, float fallbackElevation = 0f)
    {
        if (points.Count == 0)
            return Ground(fallbackElevation);

        var min = points[0];
        var max = points[0];
        for (var i = 1; i < points.Count; i++)
        {
            min = Vector3.Min(min, points[i]);
            max = Vector3.Max(max, points[i]);
        }

        var span = max - min;
        var origin = (min + max) * 0.5f;
        const float tol = 1e-4f;
        if (span.Y <= tol)
            return new CadSketchFrame(new Vector3(0f, origin.Y, 0f), Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        if (span.Z <= tol)
            return new CadSketchFrame(new Vector3(0f, 0f, origin.Z), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
        if (span.X <= tol)
            return new CadSketchFrame(new Vector3(origin.X, 0f, 0f), Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX);
        return FromArbitraryPoints(points, origin, fallbackElevation);
    }

    private static CadSketchFrame FromArbitraryPoints(
        IReadOnlyList<Vector3> points,
        Vector3 origin,
        float fallbackElevation)
    {
        for (var i = 0; i < points.Count - 2; i++)
        {
            var a = points[i];
            for (var j = i + 1; j < points.Count - 1; j++)
            {
                var b = points[j];
                var ab = b - a;
                if (ab.LengthSquared() < 1e-10f)
                    continue;
                for (var k = j + 1; k < points.Count; k++)
                {
                    var normal = Vector3.Cross(ab, points[k] - a);
                    if (normal.LengthSquared() < 1e-10f)
                        continue;
                    normal = Vector3.Normalize(normal);
                    var u = Vector3.Normalize(ab);
                    var v = Vector3.Normalize(Vector3.Cross(normal, u));
                    return new CadSketchFrame(origin, u, v, normal);
                }
            }
        }

        return Ground(fallbackElevation);
    }

    public Vector3 ToWorld(float x, float y) => Origin + U * x + V * y;

    public void ToLocal(Vector3 world, out float x, out float y)
    {
        var d = world - Origin;
        x = Vector3.Dot(d, U);
        y = Vector3.Dot(d, V);
    }
}
