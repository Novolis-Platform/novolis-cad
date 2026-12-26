using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Axis-aligned projection using signed, one-based horizontal and vertical axes.</summary>
public static class CadProjection
{
    public static Func<Vector3, Vector2> Planar(CadTourSolid solid, int right, int up)
    {
        if (right is < -3 or > 3 or 0 || up is < -3 or > 3 or 0 || System.Math.Abs(right) == System.Math.Abs(up))
            throw new ArgumentException("Expected two distinct signed axes.");
        var i = System.Math.Abs(right) - 1;
        var j = System.Math.Abs(up) - 1;
        if (!(solid.Half[i] > 0 && solid.Half[j] > 0))
            throw new ArgumentException("Projection has no area.");
        float x = System.Math.Sign(right) / (2 * solid.Half[i]);
        float y = System.Math.Sign(up) / (2 * solid.Half[j]);
        return p => new(.5f + (p[i] - solid.Center[i]) * x, .5f + (p[j] - solid.Center[j]) * y);
    }

    public static Vector3 Composite(Vector3 background, Vector3 ink, byte alpha) =>
        Vector3.Lerp(background, ink, alpha / 255f);
}
