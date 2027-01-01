using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Tessellates opening leaves. A leafless opening is a hole and has no solid.</summary>
public static class CadOpeningTessellator
{
    public static EditableMesh? TryTessellate(CadEntity opening)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (!string.Equals(opening.Kind, "opening", StringComparison.OrdinalIgnoreCase))
            return null;
        if (opening.Leaves is { Count: > 0 })
            return TessellateLeaves(opening);
        return null;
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
