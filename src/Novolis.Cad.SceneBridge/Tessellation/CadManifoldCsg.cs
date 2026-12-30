using System.Numerics;
using ManifoldSharp;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

// The manifold kernel handles booleans without retriangulating separate
// coplanar patches as independent faces. Non-manifold legacy inputs remain on the
// existing mesh path; a failure after a successful import must not be hidden.
internal static class CadManifoldCsg
{
    // Manifold unions can leave numerically collapsed faces at coplanar joins.
    private const double UnionSimplificationTolerance = 1e-6;

    public static bool TrySubtract(EditableMesh left, EditableMesh right, out EditableMesh resultMesh) =>
        TryApply(left, right, union: false, out resultMesh);

    public static bool TryUnion(EditableMesh left, EditableMesh right, out EditableMesh resultMesh) =>
        TryApply(left, right, union: true, out resultMesh);

    static Manifold Import(EditableMesh source)
    {
        var mesh = MeshWeld.Apply(source, new WeldOptions(1e-6f));
        var raw = new MeshGL { NumProp = 3 };
        foreach (var vertex in mesh.Vertices)
            raw.VertProperties.AddRange([vertex.X, vertex.Y, vertex.Z]);
        foreach (var index in mesh.Indices)
            raw.TriVerts.Add((uint)index);
        return Manifold.FromMeshGL(raw);
    }

    internal static bool TryIntersectionVolume(EditableMesh left, EditableMesh right, out float volume)
    {
        volume = 0;
        var a = Import(left);
        var b = Import(right);
        if (a.Status() != Error.NoError || b.Status() != Error.NoError || a.Volume() <= 0 || b.Volume() <= 0)
            return false;
        var intersection = a.Intersection(b);
        if (intersection.Status() != Error.NoError) return false;
        volume = (float)intersection.Volume();
        return float.IsFinite(volume) && volume >= 0;
    }

    private static bool TryApply(EditableMesh left, EditableMesh right, bool union, out EditableMesh resultMesh)
    {
        var a = Import(left);
        var b = Import(right);
        if (a.Status() != Error.NoError || b.Status() != Error.NoError || a.Volume() <= 0 || b.Volume() <= 0)
        {
            resultMesh = new EditableMesh();
            return false;
        }
        var result = union ? (a + b).Simplify(UnionSimplificationTolerance) : a.Difference(b);
        if (result.Status() != Error.NoError)
            throw new InvalidOperationException($"Manifold boolean: {result.Status()}");
        if (union && result.HasSelfIntersections())
            throw new InvalidOperationException("Manifold union produced a self-intersecting mesh.");
        var output = result.GetMeshGL(-1);
        var vertices = new List<Vector3>();
        for (var i = 0; i < output.VertProperties.Count; i += (int)output.NumProp)
            vertices.Add(new Vector3(output.VertProperties[i], output.VertProperties[i + 1], output.VertProperties[i + 2]));
        resultMesh = new EditableMesh(vertices, output.TriVerts.Select(i => (int)i).ToList());
        return true;
    }
}
