using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>
/// A space is a volume. Membership is whole-object containment in that volume.
/// </summary>
public static class CadSpaceVolume
{
    const float PlanMargin = 0.04f;
    const float HeightMargin = 0.08f;

    public static bool ContainsPoint(CadEntity space, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(space);
        if (!TryVolumeBounds(space, out var min, out var max))
            return false;
        if (point.X < min.X - PlanMargin || point.X > max.X + PlanMargin
            || point.Y < min.Y - HeightMargin || point.Y > max.Y + HeightMargin
            || point.Z < min.Z - PlanMargin || point.Z > max.Z + PlanMargin)
            return false;
        if (space.MeshVertices is { Count: > 0 } mesh)
        {
            var meshMin = mesh.Where(vertex => vertex is { Length: >= 3 }).Min(vertex => vertex[1]);
            var meshMax = mesh.Where(vertex => vertex is { Length: >= 3 }).Max(vertex => vertex[1]);
            if (point.Y < meshMin - HeightMargin || point.Y > meshMax + HeightMargin)
                return false;
        }
        else if (!HeightContains(space, point.Y))
        {
            return false;
        }

        return PlanContains(space, point);
    }

    public static bool WholeObjectInside(CadEntity entity, CadEntity space)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(space);
        var points = CadVec.EnumerateWorldPoints(entity).ToArray();
        if (points.Length == 0)
            return false;
        foreach (var point in points)
        {
            if (!ContainsPoint(space, point))
                return false;
        }

        return true;
    }

    public static bool Overlaps(CadEntity entity, CadEntity space)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(space);
        if (!TryVolumeBounds(space, out var spaceMin, out var spaceMax)
            || !TryEntityBounds(entity, out var min, out var max))
            return false;
        return max.X >= spaceMin.X - PlanMargin && min.X <= spaceMax.X + PlanMargin
            && max.Y >= spaceMin.Y - HeightMargin && min.Y <= spaceMax.Y + HeightMargin
            && max.Z >= spaceMin.Z - PlanMargin && min.Z <= spaceMax.Z + PlanMargin;
    }

    public static bool TryVolumeBounds(CadEntity space, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        if (space.MeshVertices is { Count: > 0 } mesh)
        {
            var points = mesh
                .Where(vertex => vertex is { Length: >= 3 })
                .Select(vertex => new Vector3(vertex[0], vertex[1], vertex[2]))
                .ToArray();
            if (points.Length == 0)
                return false;
            min = points[0];
            max = points[0];
            foreach (var point in points)
            {
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }

            return true;
        }

        var ring = PlanRing(space);
        if (ring.Count == 0)
            return false;
        min = ring[0];
        max = ring[0];
        foreach (var point in ring)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        var floor = ring.Min(point => point.Y);
        min.Y = floor;
        max.Y = floor + System.Math.Max(0f, space.Height);
        return true;
    }

    private static bool HeightContains(CadEntity space, float y)
    {
        if (!TryVolumeBounds(space, out var min, out var max))
            return false;
        return y >= min.Y - HeightMargin && y <= max.Y + HeightMargin;
    }

    private static bool PlanContains(CadEntity space, Vector3 point)
    {
        var ring = PlanRing(space);
        if (ring.Count < 3)
            return TryVolumeBounds(space, out var min, out var max)
                && point.X >= min.X - PlanMargin && point.X <= max.X + PlanMargin
                && point.Z >= min.Z - PlanMargin && point.Z <= max.Z + PlanMargin;
        return ContainsXz(ring, point);
    }

    private static List<Vector3> PlanRing(CadEntity space)
    {
        var source = space.Footprint is { Count: >= 3 } ? space.Footprint : space.Points;
        if (source is null)
            return [];
        var lift = CadVec.PlanLift(space);
        return source
            .Where(point => point is { Length: >= 3 })
            .Select(point => new Vector3(point[0], point[1] + lift, point[2]))
            .ToList();
    }

    private static bool ContainsXz(IReadOnlyList<Vector3> ring, Vector3 point)
    {
        var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i];
            var b = ring[j];
            var crosses = (a.Z > point.Z) != (b.Z > point.Z)
                && point.X < (b.X - a.X) * (point.Z - a.Z) / ((b.Z - a.Z) + float.Epsilon) + a.X;
            if (crosses)
                inside = !inside;
            if (DistanceToSegmentXz(point, a, b) <= PlanMargin)
                return true;
        }

        return inside;
    }

    private static float DistanceToSegmentXz(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = new Vector2(b.X - a.X, b.Z - a.Z);
        var ap = new Vector2(point.X - a.X, point.Z - a.Z);
        var length = ab.LengthSquared();
        var t = length <= 1e-12f ? 0f : System.Math.Clamp(Vector2.Dot(ap, ab) / length, 0f, 1f);
        var closest = new Vector2(a.X, a.Z) + ab * t;
        return Vector2.Distance(new Vector2(point.X, point.Z), closest);
    }

    private static bool ClosedMeshContains(CadEntity space, Vector3 point)
    {
        var vertices = space.MeshVertices!;
        var indices = space.MeshIndices!;
        var hits = 0;
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            if (RayHitsTriangle(point, Point(vertices, indices[i]), Point(vertices, indices[i + 1]), Point(vertices, indices[i + 2])))
                hits++;
        }

        return hits % 2 == 1;
    }

    private static bool RayHitsTriangle(Vector3 origin, Vector3 a, Vector3 b, Vector3 c)
    {
        var direction = Vector3.UnitX;
        var edge1 = b - a;
        var edge2 = c - a;
        var p = Vector3.Cross(direction, edge2);
        var det = Vector3.Dot(edge1, p);
        if (MathF.Abs(det) < 1e-8f)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = Vector3.Cross(tvec, edge1);
        var v = Vector3.Dot(direction, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        var t = Vector3.Dot(edge2, q) * inv;
        return t > 1e-6f;
    }

    private static Vector3 Point(List<float[]> vertices, int index)
    {
        if (index < 0 || index >= vertices.Count || vertices[index] is not { Length: >= 3 } point)
            return Vector3.Zero;
        return new Vector3(point[0], point[1], point[2]);
    }

    private static bool TryEntityBounds(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        var points = CadVec.EnumerateWorldPoints(entity).ToArray();
        if (points.Length == 0)
            return false;
        min = points[0];
        max = points[0];
        foreach (var point in points)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        return true;
    }
}
