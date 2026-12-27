using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Same-level decals may share a face only when their footprints do not overlap.</summary>
public static class CadDecalOccupancy
{
    private const float Touch = 1e-6f;

    public static void Validate(string face, IEnumerable<CadFaceDecal>? decals)
    {
        var items = CadDecalOrder.Sort(decals);
        for (var i = 0; i < items.Count; i++)
        {
            for (var j = i + 1; j < items.Count; j++)
            {
                if (items[i].Order != items[j].Order)
                    continue;
                if (Overlaps(items[i], items[j]))
                {
                    throw new InvalidOperationException(
                        $"Decals '{Label(items[i])}' and '{Label(items[j])}' occupy the same space on face '{face}' at order {items[i].Order}.");
                }
            }
        }
    }

    public static bool Overlaps(CadFaceDecal left, CadFaceDecal right) =>
        SeparatingAxes(Corners(left), Corners(right));

    public static Vector2[] Corners(CadFaceDecal decal)
    {
        var cx = decal.U + decal.Width * 0.5f;
        var cy = decal.V + decal.Height * 0.5f;
        var rad = decal.RotationDeg * (MathF.PI / 180f);
        var c = MathF.Cos(rad);
        var s = MathF.Sin(rad);
        var hw = decal.Width * 0.5f;
        var hh = decal.Height * 0.5f;
        Vector2 Map(float x, float y) => new(cx + x * c - y * s, cy + x * s + y * c);
        return [Map(-hw, -hh), Map(hw, -hh), Map(hw, hh), Map(-hw, hh)];
    }

    private static bool SeparatingAxes(Vector2[] a, Vector2[] b)
    {
        return OverlapsOnAxes(a, b) && OverlapsOnAxes(b, a);
    }

    private static bool OverlapsOnAxes(Vector2[] a, Vector2[] b)
    {
        for (var i = 0; i < a.Length; i++)
        {
            var edge = a[(i + 1) % a.Length] - a[i];
            var axis = new Vector2(-edge.Y, edge.X);
            if (axis.LengthSquared() < 1e-16f)
                continue;
            axis = Vector2.Normalize(axis);
            Project(a, axis, out var aMin, out var aMax);
            Project(b, axis, out var bMin, out var bMax);
            if (aMax <= bMin + Touch || bMax <= aMin + Touch)
                return false;
        }

        return true;
    }

    private static void Project(Vector2[] points, Vector2 axis, out float min, out float max)
    {
        min = float.PositiveInfinity;
        max = float.NegativeInfinity;
        foreach (var point in points)
        {
            var value = Vector2.Dot(point, axis);
            min = MathF.Min(min, value);
            max = MathF.Max(max, value);
        }
    }

    private static string Label(CadFaceDecal decal) =>
        string.IsNullOrWhiteSpace(decal.Name) ? decal.Artwork : decal.Name;
}
