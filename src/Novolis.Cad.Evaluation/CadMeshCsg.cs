using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>Mesh CSG. Convex solids are clipped to each other's faces; other meshes are refined along the overlap.</summary>
public static class CadMeshCsg
{
    public static EditableMesh Apply(EditableMesh left, EditableMesh right, MeshBooleanKind kind) =>
        Novolis.Cad.SceneBridge.Tessellation.CadMeshCsg.Apply(left, right, kind);

    public static bool ContainsPoint(EditableMesh mesh, System.Numerics.Vector3 point) =>
        Novolis.Cad.SceneBridge.Tessellation.CadMeshCsg.ContainsPoint(mesh, point);
}
