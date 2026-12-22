using System.Numerics;

namespace Novolis.Cad.Query.Bodies;

/// <summary>A named face with a local frame. Right × up equals the outward normal.</summary>
public sealed class FaceRef
{
    internal FaceRef(
        Body owner,
        string name,
        Vector3 origin,
        Vector3 right,
        Vector3 up,
        Vector3 normal,
        float width,
        float height,
        bool rectangular)
    {
        Owner = owner;
        Name = name;
        Origin = origin;
        Right = right;
        Up = up;
        Normal = normal;
        Width = width;
        Height = height;
        Rectangular = rectangular;
    }

    internal Body Owner { get; }

    public string Name { get; }

    public Vector3 Origin { get; }

    public Vector3 Normal { get; }

    public Vector3 Right { get; }

    public Vector3 Up { get; }

    /// <summary>Extent along <see cref="Right"/>.</summary>
    public float Width { get; }

    /// <summary>Extent along <see cref="Up"/>.</summary>
    public float Height { get; }

    public FacePoint Center => new(Origin, Right, Up, Normal, 0f, 0f);

    /// <summary>Corners of a planar rectangle. Throws when any corner misses the solid.</summary>
    public FaceCornerSet Corners
    {
        get
        {
            if (!Rectangular)
                throw new InvalidOperationException($"Face '{Name}' is not a planar rectangle.");

            var halfW = Width * 0.5f;
            var halfH = Height * 0.5f;
            var tl = Corner(-halfW, halfH, 1f, -1f);
            var tr = Corner(halfW, halfH, -1f, -1f);
            var bl = Corner(-halfW, -halfH, 1f, 1f);
            var br = Corner(halfW, -halfH, -1f, 1f);
            foreach (var corner in new[] { tl, tr, bl, br })
            {
                var probe = corner.World + (Origin - corner.World) * 0.05f;
                if (!BodySurface.HitsPlane(Owner, probe, Normal))
                    throw new InvalidOperationException($"Face '{Name}' is not a planar rectangle.");
            }

            return new FaceCornerSet(tl, tr, bl, br);
        }
    }

    /// <summary>
    /// Extrude <paramref name="sketch"/> outward from this face.
    /// <paramref name="through"/> cuts along the face normal through the host solid.
    /// </summary>
    public Body Extrude(Sketch sketch, float amount = 0f, bool through = false, FacePoint? at = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        if (!through && amount <= 0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Extrude needs a positive amount or through: true.");

        var point = at ?? Center;
        BodySurface.RequireHit(Owner, Name, point.World, Normal);
        return sketch.Compile(this, point, amount, through, name);
    }

    /// <summary>
    /// Cut a circular hole in the host. A null <paramref name="depth"/> cuts through the solid.
    /// A depth cuts inward from this face.
    /// </summary>
    public Body Hole(float diameter, float? depth = null, FacePoint? at = null, string? name = null)
    {
        if (diameter <= 0f)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Hole diameter must be positive.");
        if (depth is <= 0f)
            throw new ArgumentOutOfRangeException(nameof(depth), "Hole depth must be positive.");

        var point = at ?? Center;
        BodySurface.RequireHit(Owner, Name, point.World, Normal);
        var cutter = depth is { } cut
            ? BodyCompiler.InwardCylinder(name ?? "Hole", point.World, Normal, diameter * 0.5f, cut)
            : Sketch.Circle(diameter).Compile(this, point, 0f, through: true, name ?? "Hole");
        return Owner - cutter;
    }

    private FacePoint Corner(float localX, float localY, float towardRight, float towardUp) =>
        new(Origin + Right * localX + Up * localY, Right, Up, Normal, towardRight, towardUp);

    private bool Rectangular { get; }
}
