using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>
/// Stacked-mesh plan exposure. Each covered plan point is assigned to the mesh
/// farthest along the facing direction.
/// </summary>
public static class CadPlanExposure
{
    public static CadExposedPlan Measure(
        IReadOnlyList<EditableMesh> meshes,
        Vector3 facing,
        int grid = CadPlanMeasure.DefaultGrid)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        if (meshes.Count == 0)
            throw new ArgumentException("At least one mesh is required.", nameof(meshes));

        var frame = CadPlanMeasure.Frame.FromMeshes(meshes, facing, grid);
        var masks = new bool[meshes.Count][];
        var depths = new float[meshes.Count];
        for (var i = 0; i < meshes.Count; i++)
        {
            masks[i] = new bool[frame.Grid * frame.Grid];
            CadPlanMeasure.Paint(meshes[i], frame, masks[i]);
            depths[i] = MeanDepth(meshes[i], frame);
        }

        var full = new float[meshes.Count];
        var exposed = new float[meshes.Count];
        var unionCells = 0;
        for (var cell = 0; cell < frame.Grid * frame.Grid; cell++)
        {
            var best = -1;
            var bestDepth = float.NegativeInfinity;
            for (var i = 0; i < meshes.Count; i++)
            {
                if (!masks[i][cell])
                    continue;
                full[i] += frame.CellArea;
                if (depths[i] > bestDepth)
                {
                    bestDepth = depths[i];
                    best = i;
                }
            }

            if (best < 0)
                continue;
            unionCells++;
            exposed[best] += frame.CellArea;
        }

        var parts = new CadExposedPart[meshes.Count];
        for (var i = 0; i < meshes.Count; i++)
            parts[i] = new CadExposedPart(i, full[i], exposed[i]);

        return new CadExposedPlan(
            unionCells * frame.CellArea,
            full.Sum(),
            exposed.Sum(),
            parts);
    }

    private static float MeanDepth(EditableMesh mesh, CadPlanMeasure.Frame frame)
    {
        if (mesh.VertexCount == 0)
            return 0f;
        var sum = 0f;
        foreach (var vertex in mesh.Vertices)
            sum += frame.Depth(vertex);
        return sum / mesh.VertexCount;
    }
}
