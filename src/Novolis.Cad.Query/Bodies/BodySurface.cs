using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query.Bodies;

internal static class BodySurface
{
    private const float Lift = 0.01f;
    private const float PlaneTolerance = 2e-3f;

    public static void RequireHit(Body body, string faceName, Vector3 point, Vector3 normal)
    {
        if (!HitsPlane(body, point, normal))
            throw new InvalidOperationException($"Face '{faceName}' misses the solid at the sample point.");
    }

    public static bool HitsPlane(Body body, Vector3 point, Vector3 normal)
    {
        var mesh = CadStlWriter.Collect(body.Document, body.RootId);
        if (mesh.TriangleCount == 0)
            return false;

        var n = Vector3.Normalize(normal);
        var origin = point + n * Lift;
        var dir = -n;
        if (!TryClosest(mesh, origin, dir, out var t))
            return false;
        return MathF.Abs(t - Lift) <= PlaneTolerance;
    }

    private static bool TryClosest(EditableMesh mesh, Vector3 origin, Vector3 dir, out float closest)
    {
        closest = float.MaxValue;
        var hit = false;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (!TryHit(
                    origin,
                    dir,
                    mesh.Vertices[mesh.Indices[i]],
                    mesh.Vertices[mesh.Indices[i + 1]],
                    mesh.Vertices[mesh.Indices[i + 2]],
                    out var t))
                continue;
            if (t < closest)
            {
                closest = t;
                hit = true;
            }
        }

        return hit;
    }

    private static bool TryHit(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0f;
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
        if (u < -1e-5f || u > 1f + 1e-5f)
            return false;
        var q = Vector3.Cross(tvec, e1);
        var v = Vector3.Dot(dir, q) * inv;
        if (v < -1e-5f || u + v > 1f + 1e-5f)
            return false;
        t = Vector3.Dot(e2, q) * inv;
        return t > eps;
    }
}
