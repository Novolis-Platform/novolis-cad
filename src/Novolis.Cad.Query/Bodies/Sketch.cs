using System.Numerics;

namespace Novolis.Cad.Query.Bodies;

/// <summary>A 2D profile placed on a face and extruded into a <see cref="Body"/>.</summary>
public abstract class Sketch
{
    private protected Sketch()
    {
    }

    /// <summary>Rectangle centered on the sketch origin. Width follows face-right, height follows face-up.</summary>
    public static Sketch Rect(float width, float height)
    {
        if (width <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Rect size must be positive.");
        return new RectSketch(width, height);
    }

    /// <summary>Circle centered on the sketch origin. <paramref name="diameter"/> is the full diameter.</summary>
    public static Sketch Circle(float diameter)
    {
        if (diameter <= 0f)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Circle diameter must be positive.");
        return new CircleSketch(diameter);
    }

    /// <summary>Convex polygon in face-local coordinates. A concave outline throws.</summary>
    public static Sketch Polygon(params Vector2[] points) => Polygon((IReadOnlyList<Vector2>)points);

    /// <summary>Convex polygon in face-local coordinates. A concave outline throws.</summary>
    public static Sketch Polygon(IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 3)
            throw new ArgumentException("Polygon needs at least three points.", nameof(points));
        var ring = points.ToList();
        if (SignedArea(ring) < 0f)
            ring.Reverse();
        if (!IsConvex(ring))
            throw new ArgumentException("Polygon outline must be convex.", nameof(points));
        return new ProfileSketch(ring, "Polygon");
    }

    /// <summary>Stadium profile. <paramref name="length"/> is the overall length along face-right.</summary>
    public static Sketch Slot(float length, float diameter)
    {
        if (diameter <= 0f || length < diameter)
            throw new ArgumentOutOfRangeException(nameof(length), "Slot length must be at least the diameter.");
        return new ProfileSketch(SlotPoints(length, diameter), "Slot");
    }

    /// <summary>Ellipse centered on the sketch origin. Width follows face-right, height follows face-up.</summary>
    public static Sketch Ellipse(float width, float height)
    {
        if (width <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Ellipse size must be positive.");
        const int slices = 48;
        var points = new Vector2[slices];
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            points[i] = new Vector2(MathF.Cos(a) * width * 0.5f, MathF.Sin(a) * height * 0.5f);
        }

        return new ProfileSketch(points, "Ellipse");
    }

    internal abstract Body Compile(FaceRef face, FacePoint at, float amount, bool through, string? name);

    private sealed class RectSketch(float width, float height) : Sketch
    {
        internal override Body Compile(FaceRef face, FacePoint at, float amount, bool through, string? name)
        {
            var length = through ? BodyCompiler.ThroughLength(face.Owner, at.Normal) : amount;
            var center = through
                ? BodyCompiler.ThroughCenter(at.World, at.Normal, length)
                : BodyCompiler.OutwardCenter(at.World, at.Normal, amount, out length);
            var entity = BodyCompiler.AxisBox(
                name ?? (through ? "Hole" : "Box"),
                center,
                at.Right,
                at.Up,
                at.Normal,
                width,
                height,
                length);
            return BodyCompiler.WithExtrudeCaps(BodyCompiler.Single(entity), at, through ? length : amount, width, height, rectangular: true);
        }
    }

    private sealed class CircleSketch(float diameter) : Sketch
    {
        internal override Body Compile(FaceRef face, FacePoint at, float amount, bool through, string? name)
        {
            var length = through ? BodyCompiler.ThroughLength(face.Owner, at.Normal) : amount;
            var center = through
                ? BodyCompiler.ThroughCenter(at.World, at.Normal, length)
                : BodyCompiler.OutwardCenter(at.World, at.Normal, amount, out length);
            var entity = BodyCompiler.AxisCylinder(
                name ?? (through ? "Hole" : "Cylinder"),
                center,
                at.Normal,
                diameter * 0.5f,
                length);
            return BodyCompiler.WithExtrudeCaps(
                BodyCompiler.Single(entity),
                at,
                through ? length : amount,
                diameter,
                diameter,
                rectangular: false);
        }
    }

    private sealed class ProfileSketch(IReadOnlyList<Vector2> profile, string fallback) : Sketch
    {
        internal override Body Compile(FaceRef face, FacePoint at, float amount, bool through, string? name)
        {
            var length = through ? BodyCompiler.ThroughLength(face.Owner, at.Normal) : amount + 1e-4f;
            return BodyCompiler.Prism(name ?? (through ? "Hole" : fallback), at, profile, length, through);
        }
    }

    private static List<Vector2> SlotPoints(float length, float diameter)
    {
        const int caps = 12;
        var radius = diameter * 0.5f;
        var half = (length - diameter) * 0.5f;
        var points = new List<Vector2>(caps * 2 + 2);
        for (var i = 0; i <= caps; i++)
        {
            var a = -MathF.PI * 0.5f + MathF.PI * i / caps;
            points.Add(new Vector2(half + MathF.Cos(a) * radius, MathF.Sin(a) * radius));
        }

        for (var i = 1; i <= caps; i++)
        {
            var a = MathF.PI * 0.5f + MathF.PI * i / caps;
            points.Add(new Vector2(-half + MathF.Cos(a) * radius, MathF.Sin(a) * radius));
        }

        return points;
    }

    private static float SignedArea(IReadOnlyList<Vector2> points)
    {
        var area = 0f;
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            area += a.X * b.Y - b.X * a.Y;
        }

        return area * 0.5f;
    }

    private static bool IsConvex(IReadOnlyList<Vector2> points)
    {
        var sign = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var c = points[(i + 2) % points.Count];
            var cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (MathF.Abs(cross) < 1e-8f)
                continue;
            var next = cross > 0f ? 1 : -1;
            if (sign == 0)
                sign = next;
            else if (sign != next)
                return false;
        }

        return sign != 0;
    }
}
