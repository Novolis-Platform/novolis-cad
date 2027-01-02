using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>In-plane axes for a named CAD face. Matches the axis-face paint frames.</summary>
public static class CadFaceTangents
{
    public static void Ensure(CadFaceLook face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (face.Right is { Length: 3 } && face.Up is { Length: 3 })
            return;
        if (face.Normal is not { Length: 3 } normal)
            return;
        FromNormal(normal, out var right, out var up);
        face.Right = right;
        face.Up = up;
    }

    public static void FromNormal(float[] normal, out float[] right, out float[] up)
    {
        ArgumentNullException.ThrowIfNull(normal);
        if (normal.Length != 3)
            throw new InvalidDataException("Expected three face-normal coordinates");
        FromNormal(new Vector3(normal[0], normal[1], normal[2]), out var r, out var u);
        right = [r.X, r.Y, r.Z];
        up = [u.X, u.Y, u.Z];
    }

    public static void FromNormal(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        var n = normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normal);
        var ax = MathF.Abs(n.X);
        var ay = MathF.Abs(n.Y);
        var az = MathF.Abs(n.Z);
        if (ay >= ax && ay >= az)
        {
            right = Vector3.UnitX;
            up = n.Y >= 0f ? -Vector3.UnitZ : Vector3.UnitZ;
        }
        else if (ax >= az)
        {
            right = n.X >= 0f ? -Vector3.UnitZ : Vector3.UnitZ;
            up = Vector3.UnitY;
        }
        else
        {
            right = n.Z >= 0f ? Vector3.UnitX : -Vector3.UnitX;
            up = Vector3.UnitY;
        }

        right -= n * Vector3.Dot(right, n);
        if (right.LengthSquared() < 1e-12f)
            right = MathF.Abs(n.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY;
        right = Vector3.Normalize(right);
        up = Vector3.Normalize(Vector3.Cross(n, right));
    }
}
