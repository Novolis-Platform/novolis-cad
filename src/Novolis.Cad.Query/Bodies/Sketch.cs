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
            return BodyCompiler.Single(entity);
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
            return BodyCompiler.Single(entity);
        }
    }
}
