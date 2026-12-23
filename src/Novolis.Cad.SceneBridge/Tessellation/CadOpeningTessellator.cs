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
        if (opening.Leaves is { Count: > 0 })
            return TessellateLeaves(opening);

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

    private static EditableMesh TessellateLeaves(CadEntity opening)
    {
        EditableMesh? merged = null;
        foreach (var leaf in opening.Leaves!)
        {
            var corners = CadLeafPose.Corners(leaf);
            var mesh = BoxFromCorners(corners);
            merged = merged is null ? mesh : Concat(merged, mesh);
        }

        return merged ?? new EditableMesh();
    }

    private static EditableMesh BoxFromCorners(Vector3[] corners)
    {
        var mesh = new EditableMesh();
        foreach (var corner in corners)
            mesh.AddVertex(corner);
        int[] inds =
        [
            0, 2, 3, 0, 3, 1,
            4, 5, 7, 4, 7, 6,
            0, 1, 5, 0, 5, 4,
            2, 6, 7, 2, 7, 3,
            0, 4, 6, 0, 6, 2,
            1, 3, 7, 1, 7, 5,
        ];
        for (var i = 0; i < inds.Length; i += 3)
            mesh.AddTriangle(inds[i], inds[i + 1], inds[i + 2]);
        return mesh;
    }

    private static EditableMesh Concat(EditableMesh a, EditableMesh b)
    {
        var result = a.Clone();
        var offset = result.VertexCount;
        foreach (var v in b.Vertices)
            result.AddVertex(v);
        for (var i = 0; i < b.Indices.Count; i += 3)
            result.AddTriangle(b.Indices[i] + offset, b.Indices[i + 1] + offset, b.Indices[i + 2] + offset);
        return result;
    }
}
