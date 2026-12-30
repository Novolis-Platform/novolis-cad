using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

internal static class CadQueryJointMeasure
{
    public static CadQueryJoint Measure(CadDocument document, string aName, string bName)
    {
        ArgumentNullException.ThrowIfNull(document);
        var a = CadQuery.Live(document, aName);
        var b = CadQuery.Live(document, bName);
        if (a.Vertices.Length == 0 || b.Vertices.Length == 0)
            throw new InvalidOperationException($"Joint '{aName}'/'{bName}' has an empty live mesh.");

        ClosestPair(a, b, out _, out var pointA, out var pointB);
        var min = CadQueryMesh.Gap(a, b);
        return new CadQueryJoint(aName, bName, min, CountHits(a, b), pointA, pointB);
    }

    private static void ClosestPair(
        CadTourSolid a,
        CadTourSolid b,
        out float min,
        out Vector3 pointA,
        out Vector3 pointB)
    {
        min = float.MaxValue;
        pointA = a.Vertices[0];
        pointB = b.Vertices[0];
        foreach (var point in a.Vertices)
        {
            var distance = DistanceToMesh(point, b, out var closest);
            if (distance >= min)
                continue;
            min = distance;
            pointA = point;
            pointB = closest;
        }

        foreach (var point in b.Vertices)
        {
            var distance = DistanceToMesh(point, a, out var closest);
            if (distance >= min)
                continue;
            min = distance;
            pointA = closest;
            pointB = point;
        }
    }

    private static int CountHits(CadTourSolid a, CadTourSolid b)
    {
        var hits = 0;
        for (var i = 0; i < a.Indices.Length; i += 3)
        for (var j = 0; j < b.Indices.Length; j += 3)
        {
            if (TrianglesHit(
                    a.Vertices[a.Indices[i]], a.Vertices[a.Indices[i + 1]], a.Vertices[a.Indices[i + 2]],
                    b.Vertices[b.Indices[j]], b.Vertices[b.Indices[j + 1]], b.Vertices[b.Indices[j + 2]]))
                hits++;
        }

        return hits;
    }

    private static float DistanceToMesh(Vector3 point, CadTourSolid solid, out Vector3 closest)
    {
        var best = float.MaxValue;
        closest = point;
        for (var i = 0; i < solid.Indices.Length; i += 3)
        {
            var candidate = Closest(
                point,
                solid.Vertices[solid.Indices[i]],
                solid.Vertices[solid.Indices[i + 1]],
                solid.Vertices[solid.Indices[i + 2]]);
            var distance = Vector3.Distance(point, candidate);
            if (distance >= best)
                continue;
            best = distance;
            closest = candidate;
        }

        return best;
    }

    private static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
            return a;
        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3)
            return b;
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
            return a + ab * (d1 / (d1 - d3));
        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6)
            return c;
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
            return a + ac * (d2 / (d2 - d6));
        var va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        var denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    private static bool TrianglesHit(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e, Vector3 f) =>
        SegmentHitsTriangle(a, b, d, e, f) || SegmentHitsTriangle(b, c, d, e, f) || SegmentHitsTriangle(c, a, d, e, f)
        || SegmentHitsTriangle(d, e, a, b, c) || SegmentHitsTriangle(e, f, a, b, c) || SegmentHitsTriangle(f, d, a, b, c);

    private static bool SegmentHitsTriangle(Vector3 p, Vector3 q, Vector3 a, Vector3 b, Vector3 c)
    {
        var dir = q - p;
        var e1 = b - a;
        var e2 = c - a;
        var h = Vector3.Cross(dir, e2);
        var det = Vector3.Dot(e1, h);
        if (MathF.Abs(det) < 1e-12f)
            return false;
        var inv = 1f / det;
        var s = p - a;
        var u = inv * Vector3.Dot(s, h);
        if (u < 1e-6f || u > 1f - 1e-6f)
            return false;
        var qv = Vector3.Cross(s, e1);
        var v = inv * Vector3.Dot(dir, qv);
        if (v < 1e-6f || u + v > 1f - 1e-6f)
            return false;
        var t = inv * Vector3.Dot(e2, qv);
        return t > 1e-6f && t < 1f - 1e-6f;
    }
}
