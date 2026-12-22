using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Mesh CSG. Convex solids are clipped to each other's faces; other meshes are refined along the overlap.</summary>
public static class CadMeshCsg
{
    private const int MaxTriangles = 40_000;
    private const float PlaneEps = 1e-5f;

    private readonly record struct CutPlane(Vector3 Normal, float Offset);

    public static EditableMesh Apply(EditableMesh left, EditableMesh right, MeshBooleanKind kind)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        EditableMesh result;
        if (TryGetConvexPlanes(left, out var leftPlanes) && TryGetConvexPlanes(right, out var rightPlanes))
            result = ApplyConvex(left, leftPlanes, right, rightPlanes, kind);
        else
        {
            var edge = TargetEdge(left, right);
            var a = SubdivideNear(left, Bounds(right), edge);
            var b = kind == MeshBooleanKind.Difference ? right : SubdivideNear(right, Bounds(left), edge);
            result = kind switch
            {
                MeshBooleanKind.Union => Union(a, b),
                MeshBooleanKind.Difference => Difference(a, b),
                MeshBooleanKind.Intersection => Intersection(a, b),
                _ => a.Clone(),
            };
        }

        return MeshWeld.Apply(result, new WeldOptions(1e-5f));
    }

    private static EditableMesh ApplyConvex(
        EditableMesh left,
        List<CutPlane> leftPlanes,
        EditableMesh right,
        List<CutPlane> rightPlanes,
        MeshBooleanKind kind)
    {
        if (kind == MeshBooleanKind.Difference)
            return CutSolid(left, leftPlanes, right);
        if (kind == MeshBooleanKind.Union)
            return FuseSolid(left, rightPlanes, right, leftPlanes);

        Classify(left, rightPlanes, out var leftOutside, out var leftInside);
        Classify(right, leftPlanes, out var rightOutside, out var rightInside);
        var result = new EditableMesh();
        if (kind == MeshBooleanKind.Intersection)
        {
            Emit(result, leftInside, flip: false);
            Emit(result, rightInside, flip: false);
        }
        else
        {
            Emit(result, leftOutside, flip: false);
            Emit(result, rightOutside, flip: false);
        }

        return result;
    }

    private static bool TryGetConvexPlanes(EditableMesh mesh, out List<CutPlane> planes)
    {
        planes = [];
        if (mesh.VertexCount < 4 || mesh.TriangleCount < 4)
            return false;

        var centroid = Vector3.Zero;
        for (var i = 0; i < mesh.VertexCount; i++)
            centroid += mesh.Vertices[i];
        centroid /= mesh.VertexCount;

        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-16f)
                continue;
            normal = Vector3.Normalize(normal);
            if (Vector3.Dot(normal, centroid - a) > 0f)
                normal = -normal;
            var offset = Vector3.Dot(normal, a);
            if (planes.Exists(p => Vector3.Dot(p.Normal, normal) > 0.9999f && MathF.Abs(p.Offset - offset) <= PlaneEps))
                continue;
            planes.Add(new CutPlane(normal, offset));
        }

        if (planes.Count < 4)
            return false;

        for (var v = 0; v < mesh.VertexCount; v++)
        {
            var point = mesh.Vertices[v];
            for (var p = 0; p < planes.Count; p++)
            {
                if (Vector3.Dot(planes[p].Normal, point) - planes[p].Offset > 2e-4f)
                    return false;
            }
        }

        return true;
    }

    private static EditableMesh CutSolid(EditableMesh target, List<CutPlane> targetPlanes, EditableMesh cutter)
    {
        var result = new EditableMesh();
        var cutterFaces = PlanarFaces(cutter);
        TryGetConvexPlanes(cutter, out var cutterPlanes);
        foreach (var face in PlanarFaces(target))
        {
            var hole = Section(cutterFaces, face.Plane);
            if (hole.Length >= 3 && Contains(face.Loop, hole, face.Plane.Normal) && EmitRing(result, face.Loop, hole, face.Plane.Normal))
                continue;
            if (hole.Length < 3 || face.Loop.Length < 3 || cutterPlanes.Count == 0)
            {
                foreach (var triangle in face.Triangles)
                    EmitOriented(result, triangle, face.Plane.Normal);
                continue;
            }

            var pending = new List<Vector3[]> { face.Loop };
            var outside = new List<Vector3[]>();
            foreach (var plane in cutterPlanes)
            {
                var next = new List<Vector3[]>();
                foreach (var poly in pending)
                    Peel(poly, plane, outside, next);
                pending = next;
            }

            foreach (var poly in outside)
                EmitOriented(result, poly, face.Plane.Normal);
        }

        foreach (var face in cutterFaces)
        {
            var clipped = face.Loop;
            foreach (var plane in targetPlanes)
            {
                clipped = Clip(clipped, plane, keepInside: true);
                if (clipped.Length < 3)
                    break;
            }

            EmitOriented(result, clipped, -face.Plane.Normal);
        }

        return result;
    }

    private static EditableMesh FuseSolid(
        EditableMesh left,
        List<CutPlane> leftKeptOutside,
        EditableMesh right,
        List<CutPlane> rightKeptOutside)
    {
        var result = new EditableMesh();
        EmitExposed(result, PlanarFaces(left), leftKeptOutside);
        EmitExposed(result, PlanarFaces(right), rightKeptOutside);
        return result;
    }

    private static void EmitExposed(EditableMesh dest, List<PlanarFace> faces, List<CutPlane> otherPlanes)
    {
        foreach (var face in faces)
        {
            if (face.Loop.Length < 3)
            {
                EmitClipped(dest, face.Triangles, otherPlanes);
                continue;
            }

            var pending = new List<Vector3[]> { face.Loop };
            var outside = new List<Vector3[]>();
            foreach (var plane in otherPlanes)
            {
                var next = new List<Vector3[]>();
                foreach (var poly in pending)
                    Peel(poly, plane, outside, next);
                pending = next;
            }

            foreach (var poly in outside)
                EmitOriented(dest, poly, face.Plane.Normal);
        }
    }

    private sealed class PlanarFace
    {
        public required CutPlane Plane { get; init; }
        public List<Vector3[]> Triangles { get; } = [];
        public Vector3[] Loop { get; set; } = [];
    }

    private readonly record struct Quant(long X, long Y, long Z)
    {
        public static Quant From(Vector3 point) => new(
            (long)MathF.Round(point.X * 1_000_000f),
            (long)MathF.Round(point.Y * 1_000_000f),
            (long)MathF.Round(point.Z * 1_000_000f));
    }

    private static List<PlanarFace> PlanarFaces(EditableMesh mesh)
    {
        var centroid = Vector3.Zero;
        for (var i = 0; i < mesh.VertexCount; i++)
            centroid += mesh.Vertices[i];
        centroid /= MathF.Max(mesh.VertexCount, 1);
        var faces = new List<PlanarFace>();
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-16f)
                continue;
            normal = Vector3.Normalize(normal);
            if (Vector3.Dot(normal, centroid - a) > 0f)
            {
                normal = -normal;
                (b, c) = (c, b);
            }

            var plane = new CutPlane(normal, Vector3.Dot(normal, a));
            var face = faces.Find(item => Vector3.Dot(item.Plane.Normal, normal) > 0.9999f && MathF.Abs(item.Plane.Offset - plane.Offset) <= PlaneEps);
            if (face is null)
            {
                face = new PlanarFace { Plane = plane };
                faces.Add(face);
            }

            face.Triangles.Add([a, b, c]);
        }

        foreach (var face in faces)
            face.Loop = Boundary(face.Triangles) ?? [];
        return faces;
    }

    private static Vector3[]? Boundary(List<Vector3[]> triangles)
    {
        var edges = new Dictionary<(Quant, Quant), (Vector3 A, Vector3 B, int Uses)>();
        foreach (var tri in triangles)
        {
            for (var i = 0; i < 3; i++)
                AddEdge(edges, tri[i], tri[(i + 1) % 3]);
        }

        var open = new List<(Vector3 A, Vector3 B)>();
        foreach (var edge in edges.Values)
        {
            if (edge.Uses == 1)
                open.Add((edge.A, edge.B));
        }

        if (open.Count < 3)
            return null;
        var loop = new List<Vector3> { open[0].A, open[0].B };
        open.RemoveAt(0);
        while (open.Count > 0)
        {
            var end = Quant.From(loop[^1]);
            var next = open.FindIndex(edge => Quant.From(edge.A).Equals(end));
            if (next < 0)
                return null;
            loop.Add(open[next].B);
            open.RemoveAt(next);
        }

        if (Quant.From(loop[0]).Equals(Quant.From(loop[^1])))
            loop.RemoveAt(loop.Count - 1);
        return loop.Count >= 3 ? loop.ToArray() : null;
    }

    private static void AddEdge(Dictionary<(Quant, Quant), (Vector3 A, Vector3 B, int Uses)> edges, Vector3 start, Vector3 end)
    {
        var a = Quant.From(start);
        var b = Quant.From(end);
        var key = Compare(a, b) <= 0 ? (a, b) : (b, a);
        if (!edges.TryGetValue(key, out var slot))
            edges[key] = (start, end, 1);
        else
            edges[key] = (slot.A, slot.B, slot.Uses + 1);
    }

    private static int Compare(Quant a, Quant b)
    {
        var x = a.X.CompareTo(b.X);
        if (x != 0)
            return x;
        var y = a.Y.CompareTo(b.Y);
        return y != 0 ? y : a.Z.CompareTo(b.Z);
    }

    private static void EmitClipped(EditableMesh dest, List<Vector3[]> triangles, List<CutPlane> planes)
    {
        if (triangles.Count == 0)
            return;
        if (planes.Count == 0)
        {
            foreach (var tri in triangles)
                EmitOriented(dest, tri, Vector3.Cross(tri[1] - tri[0], tri[2] - tri[0]));
            return;
        }

        var soup = new EditableMesh();
        foreach (var tri in triangles)
        {
            var a = soup.AddVertex(tri[0]);
            var b = soup.AddVertex(tri[1]);
            var c = soup.AddVertex(tri[2]);
            soup.AddTriangle(a, b, c);
        }

        Classify(soup, planes, out var outside, out _);
        Emit(dest, outside, flip: false);
    }

    private static Vector3[] Section(List<PlanarFace> faces, CutPlane plane)
    {
        var points = new List<Vector3>();
        var seen = new HashSet<(Quant, Quant)>();
        foreach (var face in faces)
        {
            var loop = face.Loop;
            for (var e = 0; e < loop.Length; e++)
            {
                var a = loop[e];
                var b = loop[(e + 1) % loop.Length];
                var qa = Quant.From(a);
                var qb = Quant.From(b);
                var key = Compare(qa, qb) <= 0 ? (qa, qb) : (qb, qa);
                if (!seen.Add(key))
                    continue;
                var da = Vector3.Dot(plane.Normal, a) - plane.Offset;
                var db = Vector3.Dot(plane.Normal, b) - plane.Offset;
                if (da > PlaneEps && db > PlaneEps || da < -PlaneEps && db < -PlaneEps)
                    continue;
                if (MathF.Abs(da) <= PlaneEps && MathF.Abs(db) <= PlaneEps)
                    continue;
                if (MathF.Abs(da) <= PlaneEps)
                    points.Add(a);
                else if (MathF.Abs(db) <= PlaneEps)
                    points.Add(b);
                else if (da * db < 0f)
                    points.Add(a + (b - a) * (da / (da - db)));
            }
        }

        var unique = Dedupe(points);
        if (unique.Length < 3)
            return [];
        var origin = Vector3.Zero;
        foreach (var point in unique)
            origin += point;
        origin /= unique.Length;
        var u = Perp(plane.Normal);
        var v = Vector3.Cross(plane.Normal, u);
        return unique
            .OrderBy(point => MathF.Atan2(Vector3.Dot(point - origin, v), Vector3.Dot(point - origin, u)))
            .ToArray();
    }

    private static bool Contains(Vector3[] loop, Vector3[] points, Vector3 normal)
    {
        foreach (var point in points)
        {
            for (var i = 0; i < loop.Length; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Length];
                if (Vector3.Dot(Vector3.Cross(b - a, point - a), normal) < -1e-4f)
                    return false;
            }
        }

        return loop.Length >= 3;
    }

    private static bool EmitRing(EditableMesh dest, Vector3[] outer, Vector3[] inner, Vector3 outward)
    {
        if (outer.Length < 3)
            return false;
        outer = Orient(outer, outward);
        inner = Orient(inner, -outward);
        return BridgeHole(dest, outer, inner, outward);
    }

    private static bool BridgeHole(EditableMesh dest, Vector3[] outer, Vector3[] inner, Vector3 outward)
    {
        if (outer.Length < 3 || inner.Length < 3)
            return false;

        var outerIndex = 0;
        var innerIndex = 0;
        var best = float.MaxValue;
        for (var i = 0; i < outer.Length; i++)
        {
            for (var j = 0; j < inner.Length; j++)
            {
                var distance = (outer[i] - inner[j]).LengthSquared();
                if (distance < best)
                {
                    best = distance;
                    outerIndex = i;
                    innerIndex = j;
                }
            }
        }

        var loop = new List<Vector3>(outer.Length + inner.Length + 2);
        for (var k = 0; k <= outer.Length; k++)
            loop.Add(outer[(outerIndex + k) % outer.Length]);
        for (var k = 0; k <= inner.Length; k++)
            loop.Add(inner[(innerIndex + k) % inner.Length]);

        return EarClip(dest, loop, outward);
    }

    private static bool EarClip(EditableMesh dest, List<Vector3> loop, Vector3 outward)
    {
        var remaining = new List<int>(loop.Count);
        for (var i = 0; i < loop.Count; i++)
            remaining.Add(i);

        var guard = 0;
        while (remaining.Count > 3 && guard++ < loop.Count * loop.Count)
        {
            var clipped = false;
            for (var i = 0; i < remaining.Count; i++)
            {
                var prev = remaining[(i - 1 + remaining.Count) % remaining.Count];
                var curr = remaining[i];
                var next = remaining[(i + 1) % remaining.Count];
                if (!IsEar(loop, remaining, prev, curr, next, outward))
                    continue;
                AddOriented(dest, loop[prev], loop[curr], loop[next], outward);
                remaining.RemoveAt(i);
                clipped = true;
                break;
            }

            if (!clipped)
                return false;
        }

        if (remaining.Count != 3)
            return false;
        AddOriented(dest, loop[remaining[0]], loop[remaining[1]], loop[remaining[2]], outward);
        return true;
    }

    private static bool IsEar(
        List<Vector3> loop,
        List<int> remaining,
        int prev,
        int curr,
        int next,
        Vector3 outward)
    {
        var a = loop[prev];
        var b = loop[curr];
        var c = loop[next];
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) <= 1e-12f)
            return false;

        foreach (var index in remaining)
        {
            if (index == prev || index == curr || index == next)
                continue;
            if (PointInTriangle(loop[index], a, b, c, outward))
                return false;
        }

        return true;
    }

    private static bool PointInTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        var u = Perp(outward);
        var v = Vector3.Cross(outward, u);
        Vector2 Flat(Vector3 p) => new(Vector3.Dot(p, u), Vector3.Dot(p, v));
        var p = Flat(point);
        var pa = Flat(a);
        var pb = Flat(b);
        var pc = Flat(c);
        var v0 = pc - pa;
        var v1 = pb - pa;
        var v2 = p - pa;
        var dot00 = Vector2.Dot(v0, v0);
        var dot01 = Vector2.Dot(v0, v1);
        var dot02 = Vector2.Dot(v0, v2);
        var dot11 = Vector2.Dot(v1, v1);
        var dot12 = Vector2.Dot(v1, v2);
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-20f)
            return false;
        var inv = 1f / denom;
        var uu = (dot11 * dot02 - dot01 * dot12) * inv;
        var vv = (dot00 * dot12 - dot01 * dot02) * inv;
        return uu > 1e-5f && vv > 1e-5f && uu + vv < 1f - 1e-5f;
    }

    private static Vector3[] Orient(Vector3[] loop, Vector3 outward)
    {
        var area = Vector3.Zero;
        for (var i = 0; i < loop.Length; i++)
            area += Vector3.Cross(loop[i], loop[(i + 1) % loop.Length]);
        if (Vector3.Dot(area, outward) >= 0f)
            return loop;
        var reversed = (Vector3[])loop.Clone();
        Array.Reverse(reversed);
        return reversed;
    }

    private static Vector3 Perp(Vector3 normal)
    {
        var axis = MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        return Vector3.Normalize(Vector3.Cross(axis, normal));
    }

    private static void EmitOriented(EditableMesh dest, Vector3[] polygon, Vector3 outward)
    {
        for (var i = 2; i < polygon.Length; i++)
            AddOriented(dest, polygon[0], polygon[i - 1], polygon[i], outward);
    }

    private static void AddOriented(EditableMesh dest, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-16f)
            return;
        if (Vector3.Dot(normal, outward) < 0f)
            (b, c) = (c, b);
        dest.AddTriangle(dest.AddVertex(a), dest.AddVertex(b), dest.AddVertex(c));
    }

    private static void Classify(EditableMesh mesh, List<CutPlane> planes, out List<Vector3[]> outside, out List<Vector3[]> inside)
    {
        outside = [];
        inside = [];
        var pending = new List<Vector3[]>(mesh.TriangleCount);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            pending.Add(
            [
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]],
            ]);
        }

        foreach (var plane in planes)
        {
            var next = new List<Vector3[]>();
            foreach (var poly in pending)
                Peel(poly, plane, outside, next);
            pending = next;
        }

        inside.AddRange(pending);
    }

    private static void Peel(Vector3[] poly, CutPlane plane, List<Vector3[]> outside, List<Vector3[]> pending)
    {
        Span(poly, plane, out var min, out var max);
        if (min >= -PlaneEps)
            outside.Add(poly);
        else if (max <= PlaneEps)
            pending.Add(poly);
        else
        {
            var kept = Clip(poly, plane, keepInside: false);
            var rest = Clip(poly, plane, keepInside: true);
            if (kept.Length >= 3)
                outside.Add(kept);
            if (rest.Length >= 3)
                pending.Add(rest);
        }
    }

    private static void Span(Vector3[] poly, CutPlane plane, out float min, out float max)
    {
        min = float.MaxValue;
        max = float.MinValue;
        foreach (var point in poly)
        {
            var signed = Vector3.Dot(plane.Normal, point) - plane.Offset;
            min = MathF.Min(min, signed);
            max = MathF.Max(max, signed);
        }
    }

    private static Vector3[] Clip(Vector3[] poly, CutPlane plane, bool keepInside)
    {
        var output = new List<Vector3>(poly.Length + 1);
        for (var i = 0; i < poly.Length; i++)
        {
            var current = poly[i];
            var next = poly[(i + 1) % poly.Length];
            var dc = Vector3.Dot(plane.Normal, current) - plane.Offset;
            var dn = Vector3.Dot(plane.Normal, next) - plane.Offset;
            var currentKeep = keepInside ? dc <= PlaneEps : dc >= -PlaneEps;
            var nextKeep = keepInside ? dn <= PlaneEps : dn >= -PlaneEps;
            if (currentKeep && nextKeep)
                output.Add(next);
            else if (currentKeep != nextKeep)
            {
                var denom = dc - dn;
                if (MathF.Abs(denom) > 1e-12f)
                    output.Add(current + (next - current) * (dc / denom));
                if (!currentKeep)
                    output.Add(next);
            }
        }

        return Dedupe(output);
    }

    private static Vector3[] Dedupe(List<Vector3> points)
    {
        var unique = new List<Vector3>(points.Count);
        foreach (var point in points)
        {
            if (unique.Count == 0 || (unique[^1] - point).LengthSquared() > 1e-12f)
                unique.Add(point);
        }

        if (unique.Count > 1 && (unique[0] - unique[^1]).LengthSquared() <= 1e-12f)
            unique.RemoveAt(unique.Count - 1);
        return unique.ToArray();
    }

    private static void Emit(EditableMesh dest, List<Vector3[]> polygons, bool flip)
    {
        foreach (var poly in polygons)
        {
            if (poly.Length < 3)
                continue;
            var i0 = dest.AddVertex(poly[0]);
            var previous = dest.AddVertex(poly[1]);
            for (var i = 2; i < poly.Length; i++)
            {
                var current = dest.AddVertex(poly[i]);
                var area = Vector3.Cross(dest.Vertices[previous] - dest.Vertices[i0], dest.Vertices[current] - dest.Vertices[i0]);
                if (area.LengthSquared() > 1e-16f)
                {
                    if (flip)
                        dest.AddTriangle(i0, current, previous);
                    else
                        dest.AddTriangle(i0, previous, current);
                }

                previous = current;
            }
        }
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
