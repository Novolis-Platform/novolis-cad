using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>
/// Mesh-to-mesh clearance, closest points, and contact-path area on triangle meshes.
/// Distances are metres in the caller's Cartesian frame.
/// </summary>
public static class CadMeshClearance
{
    public static float Gap(EditableMesh a, EditableMesh b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.VertexCount == 0 || b.VertexCount == 0)
            throw new ArgumentException("Both meshes need vertices.");

        var best = float.PositiveInfinity;
        foreach (var vertex in a.Vertices)
            best = MathF.Min(best, DistanceToMesh(vertex, b));
        foreach (var vertex in b.Vertices)
            best = MathF.Min(best, DistanceToMesh(vertex, a));
        if (best <= 1e-6f)
            return 0f;

        best = MathF.Min(best, EdgeMeshGap(a, b));
        best = MathF.Min(best, EdgeMeshGap(b, a));
        return best;
    }

    public static float DistanceToMesh(Vector3 point, EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var best = float.PositiveInfinity;
        foreach (var (a, b, c) in Triangles(mesh))
        {
            var distance = Vector3.Distance(point, ClosestOnTriangle(point, a, b, c));
            if (distance < best)
                best = distance;
            if (best <= 1e-7f)
                return 0f;
        }

        return best;
    }

    public static Vector3 ClosestOnMesh(Vector3 point, EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var best = float.PositiveInfinity;
        var closest = point;
        foreach (var (a, b, c) in Triangles(mesh))
        {
            var candidate = ClosestOnTriangle(point, a, b, c);
            var distance = Vector3.DistanceSquared(point, candidate);
            if (distance >= best)
                continue;
            best = distance;
            closest = candidate;
        }

        return closest;
    }

    /// <summary>
    /// Sample a path on <paramref name="seat"/> and measure the gap to <paramref name="leaf"/>
    /// at each station. Open gap is max(0, gap − squeeze). Area is the integral of open gap along the path.
    /// </summary>
    public static CadContactPath ContactPath(
        EditableMesh leaf,
        EditableMesh seat,
        IReadOnlyList<Vector3> stations,
        float squeezeM = 0f)
    {
        ArgumentNullException.ThrowIfNull(leaf);
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(stations);
        if (stations.Count < 2)
            return new CadContactPath(0f, 0f, 0f, 0f, []);

        var samples = new CadContactSample[stations.Count];
        var maxGap = 0f;
        var maxOpen = 0f;
        var length = 0f;
        var area = 0f;
        for (var i = 0; i < stations.Count; i++)
        {
            var station = stations[i];
            FacingGap(station, leaf, seat, out var onSeat, out var onLeaf, out var gap);
            var open = MathF.Max(0f, gap - squeezeM);
            samples[i] = new CadContactSample(station, onSeat, onLeaf, gap, open);
            maxGap = MathF.Max(maxGap, gap);
            maxOpen = MathF.Max(maxOpen, open);
            if (i == 0)
                continue;
            var ds = Vector3.Distance(stations[i - 1], station);
            length += ds;
            area += 0.5f * (samples[i - 1].OpenGapM + open) * ds;
        }

        return new CadContactPath(maxGap, maxOpen, length, area, samples);
    }

    /// <summary>
    /// Facing gap at a station: nearest leaf-to-seat pair through the station,
    /// so a mid-thickness sample does not jump to a far outer face.
    /// </summary>
    public static float FacingGap(Vector3 station, EditableMesh leaf, EditableMesh seat)
    {
        FacingGap(station, leaf, seat, out _, out _, out var gap);
        return gap;
    }

    public static CadContactPath Combine(IEnumerable<CadContactPath> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var maxGap = 0f;
        var maxOpen = 0f;
        var length = 0f;
        var area = 0f;
        var samples = new List<CadContactSample>();
        foreach (var path in paths)
        {
            maxGap = MathF.Max(maxGap, path.MaxGapM);
            maxOpen = MathF.Max(maxOpen, path.OpenGapM);
            length += path.LengthM;
            area += path.AreaM2;
            samples.AddRange(path.Samples);
        }

        return new CadContactPath(maxGap, maxOpen, length, area, samples);
    }

    public static IReadOnlyList<Vector3> LineStations(Vector3 a, Vector3 b, int count)
    {
        if (count < 2)
            throw new ArgumentOutOfRangeException(nameof(count), "A line path needs at least two stations.");
        var stations = new Vector3[count];
        for (var i = 0; i < count; i++)
            stations[i] = Vector3.Lerp(a, b, i / (float)(count - 1));
        return stations;
    }

    public static IReadOnlyList<Vector3> RectStations(float x0, float x1, float y0, float y1, float z, int perSide)
    {
        if (perSide < 1)
            throw new ArgumentOutOfRangeException(nameof(perSide));
        var stations = new List<Vector3>();
        void Side(Vector3 a, Vector3 b)
        {
            for (var i = 0; i < perSide; i++)
                stations.Add(Vector3.Lerp(a, b, i / (float)perSide));
        }

        Side(new Vector3(x0, y1, z), new Vector3(x1, y1, z));
        Side(new Vector3(x1, y1, z), new Vector3(x1, y0, z));
        Side(new Vector3(x1, y0, z), new Vector3(x0, y0, z));
        Side(new Vector3(x0, y0, z), new Vector3(x0, y1, z));
        stations.Add(new Vector3(x0, y1, z));
        return stations;
    }

    public static IReadOnlyList<Vector3> CircleStations(Vector3 center, Vector3 axisU, Vector3 axisV, float radius, int count)
    {
        if (count < 3)
            throw new ArgumentOutOfRangeException(nameof(count));
        var stations = new Vector3[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var angle = i * MathF.Tau / count;
            stations[i] = center + axisU * (MathF.Cos(angle) * radius) + axisV * (MathF.Sin(angle) * radius);
        }

        return stations;
    }

    private static void FacingGap(
        Vector3 station,
        EditableMesh leaf,
        EditableMesh seat,
        out Vector3 onSeat,
        out Vector3 onLeaf,
        out float gap)
    {
        var seatFromStation = ClosestOnMesh(station, seat);
        var leafFromSeat = ClosestOnMesh(seatFromStation, leaf);
        var gapSeat = Vector3.Distance(seatFromStation, leafFromSeat);

        var leafFromStation = ClosestOnMesh(station, leaf);
        var seatFromLeaf = ClosestOnMesh(leafFromStation, seat);
        var gapLeaf = Vector3.Distance(leafFromStation, seatFromLeaf);

        if (gapLeaf < gapSeat)
        {
            onSeat = seatFromLeaf;
            onLeaf = leafFromStation;
            gap = gapLeaf;
        }
        else
        {
            onSeat = seatFromStation;
            onLeaf = leafFromSeat;
            gap = gapSeat;
        }

        if (gap > 1e-6f && ((IsClosedVolume(leaf) && Contains(leaf, onSeat)) || (IsClosedVolume(seat) && Contains(seat, onLeaf))))
            gap = 0f;
    }

    private static bool IsClosedVolume(EditableMesh mesh)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var vertex in mesh.Vertices)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }

        var size = max - min;
        return size.X > 1e-4f && size.Y > 1e-4f && size.Z > 1e-4f;
    }

    public static bool Contains(EditableMesh mesh, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var hits = 0;
        var direction = Vector3.Normalize(new Vector3(0.137f, 0.311f, 0.941f));
        foreach (var (a, b, c) in Triangles(mesh))
        {
            if (RayHits(point, direction, a, b, c))
                hits++;
        }

        return (hits & 1) == 1;
    }

    private static bool RayHits(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        var edge1 = b - a;
        var edge2 = c - a;
        var p = Vector3.Cross(direction, edge2);
        var det = Vector3.Dot(edge1, p);
        if (MathF.Abs(det) < 1e-8f)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = Vector3.Dot(tvec, p) * inv;
        if (u is < 0f or > 1f)
            return false;
        var q = Vector3.Cross(tvec, edge1);
        var v = Vector3.Dot(direction, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        return Vector3.Dot(edge2, q) * inv > 1e-7f;
    }

    private static float EdgeMeshGap(EditableMesh edges, EditableMesh faces)
    {
        var best = float.PositiveInfinity;
        foreach (var (a, b, c) in Triangles(edges))
        {
            best = MathF.Min(best, EdgeFaceGap(a, b, faces));
            best = MathF.Min(best, EdgeFaceGap(b, c, faces));
            best = MathF.Min(best, EdgeFaceGap(c, a, faces));
            if (best <= 1e-6f)
                return 0f;
        }

        return best;
    }

    private static float EdgeFaceGap(Vector3 a, Vector3 b, EditableMesh faces)
    {
        var best = float.PositiveInfinity;
        foreach (var (p, q, r) in Triangles(faces))
        {
            var distance = SegmentTriangleDistance(a, b, p, q, r);
            if (distance < best)
                best = distance;
            if (best <= 1e-6f)
                return 0f;
        }

        return best;
    }

    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var ap = p - a;
        var d1 = Vector3.Dot(ab, ap);
        var d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f)
            return a;

        var bp = p - b;
        var d3 = Vector3.Dot(ab, bp);
        var d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3)
            return b;

        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            return a + ab * (d1 / (d1 - d3));

        var cp = p - c;
        var d5 = Vector3.Dot(ab, cp);
        var d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6)
            return c;

        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            return a + ac * (d2 / (d2 - d6));

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));

        var denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    private static float SegmentTriangleDistance(Vector3 p0, Vector3 p1, Vector3 a, Vector3 b, Vector3 c)
    {
        var dir = p1 - p0;
        var ab = b - a;
        var ac = c - a;
        var n = Vector3.Cross(ab, ac);
        var denom = Vector3.Dot(n, dir);
        if (MathF.Abs(denom) > 1e-12f)
        {
            var t = Vector3.Dot(n, a - p0) / denom;
            if (t is >= 0f and <= 1f)
            {
                var hit = p0 + dir * t;
                if (Vector3.Distance(hit, ClosestOnTriangle(hit, a, b, c)) <= 1e-6f)
                    return 0f;
            }
        }

        return MathF.Min(
            MathF.Min(Vector3.Distance(p0, ClosestOnTriangle(p0, a, b, c)), Vector3.Distance(p1, ClosestOnTriangle(p1, a, b, c))),
            MathF.Min(
                MathF.Min(PointSegmentDistance(a, p0, p1), PointSegmentDistance(b, p0, p1)),
                PointSegmentDistance(c, p0, p1)));
    }

    private static float PointSegmentDistance(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var t = System.Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
        return Vector3.Distance(p, a + ab * t);
    }

    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles(EditableMesh mesh)
    {
        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            yield return (
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]]);
        }
    }
}
