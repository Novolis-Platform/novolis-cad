using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>Mesh CSG that refines overlap regions and classifies by point-in-mesh.</summary>
public static class CadMeshCsg
{
    private const int MaxTriangles = 40_000;

    public static EditableMesh Apply(EditableMesh left, EditableMesh right, MeshBooleanKind kind)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var edge = TargetEdge(left, right);
        var a = SubdivideNear(left, Bounds(right), edge);
        var b = SubdivideNear(right, Bounds(left), edge);
        return kind switch
        {
            MeshBooleanKind.Union => Union(a, b),
            MeshBooleanKind.Difference => Difference(a, b),
            MeshBooleanKind.Intersection => Intersection(a, b),
            _ => a.Clone(),
        };
    }

    private static EditableMesh Difference(EditableMesh target, EditableMesh cutter)
    {
        var result = new EditableMesh();
        CopyTriangles(result, target, centroid => !Contains(cutter, centroid));
        CopyTriangles(result, cutter, centroid => Contains(target, centroid), flip: true);
        return result;
    }

    private static EditableMesh Union(EditableMesh a, EditableMesh b)
    {
        var result = new EditableMesh();
        CopyTriangles(result, a, centroid => !Contains(b, centroid));
        CopyTriangles(result, b, centroid => !Contains(a, centroid));
        return result;
    }

    private static EditableMesh Intersection(EditableMesh a, EditableMesh b)
    {
        var result = new EditableMesh();
        CopyTriangles(result, a, centroid => Contains(b, centroid));
        CopyTriangles(result, b, centroid => Contains(a, centroid));
        return result;
    }

    private static void CopyTriangles(EditableMesh dest, EditableMesh source, Func<Vector3, bool> keep, bool flip = false)
    {
        var map = new Dictionary<int, int>();
        for (var i = 0; i < source.Indices.Count; i += 3)
        {
            var ia = source.Indices[i];
            var ib = source.Indices[i + 1];
            var ic = source.Indices[i + 2];
            var a = source.Vertices[ia];
            var b = source.Vertices[ib];
            var c = source.Vertices[ic];
            if (!keep((a + b + c) / 3f))
                continue;
            var ma = Map(dest, map, ia, a);
            var mb = Map(dest, map, ib, b);
            var mc = Map(dest, map, ic, c);
            if (flip)
                dest.AddTriangle(ma, mc, mb);
            else
                dest.AddTriangle(ma, mb, mc);
        }
    }

    private static int Map(EditableMesh dest, Dictionary<int, int> map, int src, Vector3 p)
    {
        if (map.TryGetValue(src, out var id))
            return id;
        id = dest.AddVertex(p);
        map[src] = id;
        return id;
    }

    internal static bool Contains(EditableMesh mesh, Vector3 point)
    {
        var (min, max) = Bounds(mesh);
        if (point.X < min.X || point.X > max.X
            || point.Y < min.Y || point.Y > max.Y
            || point.Z < min.Z || point.Z > max.Z)
            return false;

        var hits = 0;
        var dir = Vector3.UnitX;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(point, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return (hits & 1) == 1;
    }

    private static bool RayHits(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c)
    {
        const float eps = 1e-7f;
        var e1 = b - a;
        var e2 = c - a;
        var p = Vector3.Cross(dir, e2);
        var det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < eps)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = Vector3.Cross(tvec, e1);
        var v = Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        return Vector3.Dot(e2, q) * inv > eps;
    }

    private static float TargetEdge(EditableMesh left, EditableMesh right)
    {
        var size = MathF.Min(Diagonal(left), Diagonal(right));
        if (size <= 0f)
            size = MathF.Max(Diagonal(left), Diagonal(right));
        return MathF.Max(size / 10f, 1e-4f);
    }

    private static float Diagonal(EditableMesh mesh)
    {
        var (min, max) = Bounds(mesh);
        return (max - min).Length();
    }

    private static (Vector3 Min, Vector3 Max) Bounds(EditableMesh mesh)
    {
        if (mesh.VertexCount == 0)
            return (Vector3.Zero, Vector3.Zero);
        var min = mesh.Vertices[0];
        var max = mesh.Vertices[0];
        for (var i = 1; i < mesh.VertexCount; i++)
        {
            min = Vector3.Min(min, mesh.Vertices[i]);
            max = Vector3.Max(max, mesh.Vertices[i]);
        }

        return (min, max);
    }

    private static EditableMesh SubdivideNear(EditableMesh mesh, (Vector3 Min, Vector3 Max) region, float maxEdge)
    {
        var current = mesh.Clone();
        for (var pass = 0; pass < 8 && current.TriangleCount < MaxTriangles; pass++)
        {
            if (!NeedsSplit(current, region, maxEdge))
                break;
            current = SplitNear(current, region, maxEdge);
        }

        return current;
    }

    private static bool NeedsSplit(EditableMesh mesh, (Vector3 Min, Vector3 Max) region, float maxEdge)
    {
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (Overlaps(a, b, c, region) && LongestEdge(a, b, c) > maxEdge)
                return true;
        }

        return false;
    }

    private static EditableMesh SplitNear(EditableMesh mesh, (Vector3 Min, Vector3 Max) region, float maxEdge)
    {
        var result = new EditableMesh();
        var mids = new Dictionary<(int, int), int>();
        for (var i = 0; i < mesh.VertexCount; i++)
            result.AddVertex(mesh.Vertices[i]);

        int Mid(int i, int j)
        {
            var key = i < j ? (i, j) : (j, i);
            if (mids.TryGetValue(key, out var id))
                return id;
            id = result.AddVertex((mesh.Vertices[i] + mesh.Vertices[j]) * 0.5f);
            mids[key] = id;
            return id;
        }

        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Indices[i];
            var b = mesh.Indices[i + 1];
            var c = mesh.Indices[i + 2];
            var pa = mesh.Vertices[a];
            var pb = mesh.Vertices[b];
            var pc = mesh.Vertices[c];
            if (!Overlaps(pa, pb, pc, region) || LongestEdge(pa, pb, pc) <= maxEdge)
            {
                result.AddTriangle(a, b, c);
                continue;
            }

            var ab = Mid(a, b);
            var bc = Mid(b, c);
            var ca = Mid(c, a);
            result.AddTriangle(a, ab, ca);
            result.AddTriangle(b, bc, ab);
            result.AddTriangle(c, ca, bc);
            result.AddTriangle(ab, bc, ca);
        }

        return result;
    }

    private static bool Overlaps(Vector3 a, Vector3 b, Vector3 c, (Vector3 Min, Vector3 Max) region)
    {
        var min = Vector3.Min(a, Vector3.Min(b, c));
        var max = Vector3.Max(a, Vector3.Max(b, c));
        return min.X <= region.Max.X && max.X >= region.Min.X
            && min.Y <= region.Max.Y && max.Y >= region.Min.Y
            && min.Z <= region.Max.Z && max.Z >= region.Min.Z;
    }

    private static float LongestEdge(Vector3 a, Vector3 b, Vector3 c) =>
        MathF.Max((b - a).Length(), MathF.Max((c - b).Length(), (a - c).Length()));
}
