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

    public Vector3 ToWorld(float x, float y) => Origin + U * x + V * y;

    public void ToLocal(Vector3 world, out float x, out float y)
    {
        var d = world - Origin;
        x = Vector3.Dot(d, U);
        y = Vector3.Dot(d, V);
    }
}
