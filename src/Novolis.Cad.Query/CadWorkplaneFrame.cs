using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Right-handed workplane: origin plus orthonormal U/V and normal.</summary>
internal readonly record struct CadWorkplaneFrame(Vector3 Origin, Vector3 U, Vector3 V, Vector3 Normal)
{
    public static CadWorkplaneFrame FromPlane(string plane)
    {
        var key = plane.Trim().ToUpperInvariant();
        return key switch
        {
            "XY" or "XZ" => new CadWorkplaneFrame(Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
            "YZ" => new CadWorkplaneFrame(Vector3.Zero, Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX),
            "YX" => new CadWorkplaneFrame(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
            _ => throw new ArgumentOutOfRangeException(nameof(plane), plane, "Plane must be XY, XZ, YZ, or YX."),
        };
    }

    public CadWorkplaneFrame WithOrigin(Vector3 origin) => this with { Origin = origin };

    public CadWorkplaneFrame WithNormal(Vector3 origin, Vector3 normal)
    {
        var n = Vector3.Normalize(normal);
        var u = MathF.Abs(n.Y) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(Vector3.UnitY, n));
        if (u.LengthSquared() < 1e-8f)
            u = Vector3.UnitX;
        var v = Vector3.Normalize(Vector3.Cross(n, u));
        return new CadWorkplaneFrame(origin, u, v, n);
    }
}
