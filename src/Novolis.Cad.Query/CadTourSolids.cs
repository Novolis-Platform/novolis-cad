using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Tessellates remaining CAD roots into walkthrough / Cycles solids.</summary>
public static class CadTourSolids
{
    /// <summary>
    /// Evaluates remaining solids, including boolean, hole, fillet, and moved meshes.
    /// Operand cutters stay out of the scene. A whole-document collect skips mannequins.
    /// </summary>
    public static List<CadTourSolid> Remaining(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var includeReferences = CadStlWriter.IncludesNamedMannequin(document, solidId, solidIds);
        var solids = new List<CadTourSolid>();
        foreach (var (id, name, mesh, color) in CadStlWriter.CollectTourParts(
                     document, solidId, classification, includeReferences, solidIds))
        {
            if (mesh.TriangleCount == 0 || mesh.VertexCount == 0)
                continue;

            var vertices = mesh.Vertices.ToArray();
            var indices = mesh.Indices.ToArray();
            var lo = vertices.Aggregate(Vector3.Min);
            var hi = vertices.Aggregate(Vector3.Max);
            solids.Add(new CadTourSolid(
                vertices,
                indices,
                (lo + hi) * 0.5f,
                (hi - lo) * 0.5f,
                Rgb(color),
                name,
                id));
        }

        return solids;
    }

    private static Vector3 Rgb(float[]? color)
    {
        if (color is { Length: >= 3 })
        {
            return new Vector3(
                Channel(color[0]),
                Channel(color[1]),
                Channel(color[2]));
        }

        return new Vector3(0xA4, 0xB7, 0xC0);
    }

    private static float Channel(float value) =>
        System.Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
}
