using Novolis.Cad.Evaluation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>Convert a live tour solid into an editable triangle mesh.</summary>
internal static class CadQueryMesh
{
    public static EditableMesh From(CadTourSolid solid)
    {
        ArgumentNullException.ThrowIfNull(solid);
        var mesh = new EditableMesh();
        foreach (var vertex in solid.Vertices)
            mesh.AddVertex(vertex);
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
            mesh.AddTriangle(solid.Indices[i], solid.Indices[i + 1], solid.Indices[i + 2]);
        return mesh;
    }

    public static float Gap(CadTourSolid a, CadTourSolid b) =>
        CadMeshClearance.Gap(From(a), From(b));

    public static CadContactPath ContactPath(
        CadTourSolid leaf,
        CadTourSolid seat,
        IReadOnlyList<System.Numerics.Vector3> stations,
        float squeezeM = 0f) =>
        CadMeshClearance.ContactPath(From(leaf), From(seat), stations, squeezeM);

    public static float PlanArea(CadTourSolid solid, System.Numerics.Vector3? axis = null, int grid = CadPlanMeasure.DefaultGrid) =>
        CadPlanMeasure.PlanArea(From(solid), axis, grid);

    public static CadExposedPlan ExposedPlan(
        IReadOnlyList<CadTourSolid> solids,
        System.Numerics.Vector3 facing,
        int grid = CadPlanMeasure.DefaultGrid) =>
        CadPlanExposure.Measure(solids.Select(From).ToArray(), facing, grid);
}
