using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Tessellates an opening footprint into a leaf slab of the opening height.</summary>
public static class CadOpeningTessellator
{
    public static EditableMesh? TryTessellate(CadEntity opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (!string.Equals(opening.Kind, "opening", StringComparison.OrdinalIgnoreCase))
            return null;
        if (opening.Footprint is not { Count: >= 3 })
            return null;

        var lift = CadVec.PlanLift(opening);
        var ring = opening.Footprint.Select(point => CadVec.To(point) + new Vector3(0, lift, 0)).ToArray();
        var min = ring[0];
        var max = ring[0];
        foreach (var point in ring)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var height = MathF.Max(0.05f, opening.Height <= 0 ? 2.1f : opening.Height);
        var half = new Vector3(
            MathF.Max(0.02f, (max.X - min.X) * 0.5f),
            height * 0.5f,
            MathF.Max(0.02f, (max.Z - min.Z) * 0.5f));
        var center = new Vector3(
            (min.X + max.X) * 0.5f,
            min.Y + half.Y,
            (min.Z + max.Z) * 0.5f);
        var mesh = CadSolidTessellator.Box(half);
        mesh.Transform(Matrix4x4.CreateTranslation(center));
        return mesh;
    }
}
