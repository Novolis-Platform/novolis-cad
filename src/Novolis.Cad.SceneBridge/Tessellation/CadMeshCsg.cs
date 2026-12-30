using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Mesh CSG. Convex solids are clipped to each other's faces; other meshes are refined along the overlap.</summary>
public static class CadMeshCsg
{
    private const int MaxTriangles = 40_000;
    private const float PlaneEps = 1e-5f;

    private readonly record struct CutPlane(Vector3 Normal, float Offset);

    public static bool TryIntersectionVolume(EditableMesh left, EditableMesh right, out float volume) =>
        CadManifoldCsg.TryIntersectionVolume(left, right, out volume);

    public static EditableMesh Apply(EditableMesh left, EditableMesh right, MeshBooleanKind kind)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (kind == MeshBooleanKind.Difference && CadManifoldCsg.TrySubtract(left, right, out var manifold))
            return manifold;
        if (kind == MeshBooleanKind.Union && CadManifoldCsg.TryUnion(left, right, out var union))
            return union;
        EditableMesh result;
        var leftConvex = TryGetConvexPlanes(left, out var leftPlanes);
        var rightConvex = TryGetConvexPlanes(right, out var rightPlanes);
        if (kind == MeshBooleanKind.Difference && rightConvex)
            result = CutSolid(left, leftConvex ? leftPlanes : SupportingPlanes(left), right, leftConvex);
        else if (leftConvex && rightConvex)
            result = ApplyConvex(left, leftPlanes, right, rightPlanes, kind);
        else if (kind == MeshBooleanKind.Union && rightConvex)
            result = UnionConvexTool(left, right, rightPlanes);
        else if (kind == MeshBooleanKind.Union && leftConvex)
            result = UnionConvexTool(right, left, leftPlanes);
        else if (kind == MeshBooleanKind.Union)
            result = UnionByFaces(left, right);
        else
            result = ApplyRefined(left, right, kind);

        var welded = MeshWeld.Apply(SplitCoplanarTJunctions(result), new WeldOptions(5e-5f));
        for (var pass = 0; pass < 2 && welded.FindBoundaryEdges().Count > 0; pass++)
            welded = MeshWeld.Apply(SplitCoplanarTJunctions(SnapBoundary(welded, 4.5e-4f)), new WeldOptions(5e-5f));
        return DropIndexDegenerate(welded);
    }

    private static EditableMesh SnapBoundary(EditableMesh mesh, float tolerance)
    {
        var boundary = new HashSet<int>();
        foreach (var edge in mesh.FindBoundaryEdges())
        {
            boundary.Add(edge.A);
            boundary.Add(edge.B);
        }

        if (boundary.Count == 0)
            return mesh;

        var parent = new int[mesh.VertexCount];
        for (var i = 0; i < parent.Length; i++)
            parent[i] = i;

        int Find(int index)
        {
            while (parent[index] != index)
            {
                parent[index] = parent[parent[index]];
                index = parent[index];
            }

            return index;
        }

        var limit = tolerance * tolerance;
        foreach (var id in boundary)
        {
            for (var j = 0; j < mesh.VertexCount; j++)
            {
                if (j == id || (mesh.Vertices[id] - mesh.Vertices[j]).LengthSquared() > limit)
                    continue;
                var a = Find(id);
                var b = Find(j);
                if (a != b)
                    parent[b] = a;
            }
        }

        var remap = new int[mesh.VertexCount];
        var vertices = new List<Vector3>();
        var placed = new Dictionary<int, int>();
        for (var i = 0; i < mesh.VertexCount; i++)
        {
            var root = Find(i);
            if (!placed.TryGetValue(root, out var mapped))
            {
                mapped = vertices.Count;
                placed[root] = mapped;
                vertices.Add(mesh.Vertices[root]);
            }

            remap[i] = mapped;
        }

        var snapped = new EditableMesh();
        foreach (var vertex in vertices)
            snapped.AddVertex(vertex);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var ia = remap[mesh.Indices[i]];
            var ib = remap[mesh.Indices[i + 1]];
            var ic = remap[mesh.Indices[i + 2]];
            if (ia == ib || ib == ic || ic == ia)
                continue;
            snapped.AddTriangle(ia, ib, ic);
        }

        return snapped;
    }

    private static EditableMesh DropIndexDegenerate(EditableMesh mesh)
    {
        var indices = new List<int>(mesh.Indices.Count);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var ia = mesh.Indices[i];
            var ib = mesh.Indices[i + 1];
            var ic = mesh.Indices[i + 2];
            if (ia == ib || ib == ic || ic == ia)
                continue;
            indices.Add(ia);
            indices.Add(ib);
            indices.Add(ic);
        }

        if (indices.Count == mesh.Indices.Count)
            return mesh;

        var used = new bool[mesh.VertexCount];
        foreach (var index in indices)
            used[index] = true;
        var compact = new int[mesh.VertexCount];
        var vertices = new List<Vector3>();
        for (var i = 0; i < mesh.VertexCount; i++)
        {
            if (!used[i])
                continue;
            compact[i] = vertices.Count;
            vertices.Add(mesh.Vertices[i]);
        }

        for (var i = 0; i < indices.Count; i++)
            indices[i] = compact[indices[i]];
        return new EditableMesh(vertices, indices);
    }

    private static EditableMesh ApplyConvex(
        EditableMesh left,
        List<CutPlane> leftPlanes,
        EditableMesh right,
        List<CutPlane> rightPlanes,
        MeshBooleanKind kind)
    {
        if (kind == MeshBooleanKind.Difference)
            return CutSolid(left, leftPlanes, right, targetConvex: true);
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

    private static EditableMesh CutSolid(EditableMesh target, List<CutPlane> targetPlanes, EditableMesh cutter, bool targetConvex)
    {
        var result = new EditableMesh();
        var cutterFaces = PlanarFaces(cutter);
        TryGetConvexPlanes(cutter, out var cutterPlanes);
        foreach (var face in PlanarFaces(target))
        {
            var hole = Section(cutterFaces, face.Plane);
            var contained = hole.Length >= 3 && face.Loop.Length >= 3 && Contains(face.Loop, hole, face.Plane.Normal);
            var overlap = OverlapsExisting(face.Holes, hole, face.Plane.Normal);
            var emitted = contained && !overlap && EmitHoles(result, face.Loop, face.Holes, hole, face.Plane.Normal);
            if (emitted)
                continue;

            if (hole.Length < 3 || face.Loop.Length < 3 || cutterPlanes.Count == 0 || face.Holes.Count > 0)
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

        var targetFaces = targetConvex ? null : PlanarFaces(target);
        foreach (var face in cutterFaces)
        {
            var clipped = face.Loop;
            foreach (var plane in targetPlanes)
            {
                clipped = Clip(clipped, plane, keepInside: true);
                if (clipped.Length < 3)
                    break;
            }

            if (clipped.Length < 3)
                continue;
            if (targetConvex || targetFaces is null)
            {
                EmitOriented(result, clipped, -face.Plane.Normal);
                continue;
            }

            foreach (var fragment in SplitByPlanes(clipped, targetFaces))
            {
                if (fragment.Length < 3)
                    continue;
                var centroid = Vector3.Zero;
                foreach (var point in fragment)
                    centroid += point;
                centroid /= fragment.Length;
                if (ContainsRobust(target, centroid))
                    EmitOriented(result, fragment, -face.Plane.Normal);
            }
        }

        return result;
    }

    private static EditableMesh FuseSolid(
        EditableMesh left,
        List<CutPlane> leftKeptOutside,
        EditableMesh right,
        List<CutPlane> rightKeptOutside)
    {
        var patches = new List<(Vector3[] Poly, Vector3 Normal)>();
        CollectExposed(patches, PlanarFaces(left), leftKeptOutside);
        CollectExposed(patches, PlanarFaces(right), rightKeptOutside);
        var vertices = new List<Vector3>();
        foreach (var patch in patches)
            vertices.AddRange(patch.Poly);

        var result = new EditableMesh();
        foreach (var patch in patches)
        {
            EmitOriented(result, InsertEdgeVertices(patch.Poly, vertices), patch.Normal);
        }

        return result;
    }

    private static void CollectExposed(List<(Vector3[] Poly, Vector3 Normal)> patches, List<PlanarFace> faces, List<CutPlane> otherPlanes)
    {
        foreach (var face in faces)
        {
            if (face.Loop.Length < 3)
            {
                var clipped = new EditableMesh();
                EmitClipped(clipped, face.Triangles, otherPlanes);
                for (var i = 0; i < clipped.Indices.Count; i += 3)
                {
                    patches.Add((
                        [
                            clipped.Vertices[clipped.Indices[i]],
                            clipped.Vertices[clipped.Indices[i + 1]],
                            clipped.Vertices[clipped.Indices[i + 2]],
                        ],
                        face.Plane.Normal));
                }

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
                patches.Add((poly, face.Plane.Normal));
        }
    }

    private static Vector3[] InsertEdgeVertices(Vector3[] poly, List<Vector3> vertices)
    {
        var loop = new List<Vector3>(poly.Length + 4);
        for (var i = 0; i < poly.Length; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Length];
            loop.Add(a);
            var hits = new List<(float T, Vector3 Point)>();
            foreach (var point in vertices)
            {
                if (!TryEdgeParameter(a, b, point, out var t))
                    continue;
                hits.Add((t, point));
            }

            foreach (var hit in hits.OrderBy(item => item.T))
            {
                if ((loop[^1] - hit.Point).LengthSquared() > 1e-12f)
                    loop.Add(hit.Point);
            }
        }

        return loop.Count >= 3 ? loop.ToArray() : poly;
    }

    private static bool TryEdgeParameter(Vector3 a, Vector3 b, Vector3 point, out float t)
    {
        t = 0f;
        var ab = b - a;
        var lengthSq = ab.LengthSquared();
        if (lengthSq < 1e-12f)
            return false;
        t = Vector3.Dot(point - a, ab) / lengthSq;
        if (t <= 1e-4f || t >= 1f - 1e-4f)
            return false;
        var projected = a + ab * t;
        return (point - projected).LengthSquared() <= 1e-10f;
    }

    private sealed class PlanarFace
    {
        public required CutPlane Plane { get; set; }
        public List<Vector3[]> Triangles { get; } = [];
        public Vector3[] Loop { get; set; } = [];
        public List<Vector3[]> Holes { get; } = [];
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
            var plane = CanonicalPlane(normal, a);
            var face = faces.Find(item => Vector3.Dot(item.Plane.Normal, plane.Normal) > 0.9999f && MathF.Abs(item.Plane.Offset - plane.Offset) <= PlaneEps);
            if (face is null)
            {
                face = new PlanarFace { Plane = plane };
                faces.Add(face);
            }

            face.Triangles.Add([a, b, c]);
        }

        foreach (var face in faces)
        {
            face.Plane = OutwardPlane(mesh, face);
            var loops = AllLoops(face.Triangles);
            if (loops.Count == 0)
                continue;
            for (var i = 0; i < loops.Count; i++)
                loops[i] = StripCollinear(loops[i]);
            var outer = 0;
            var best = LoopArea(loops[0], face.Plane.Normal);
            for (var i = 1; i < loops.Count; i++)
            {
                var area = LoopArea(loops[i], face.Plane.Normal);
                if (area > best)
                {
                    best = area;
                    outer = i;
                }
            }

            face.Loop = loops[outer];
            for (var i = 0; i < loops.Count; i++)
            {
                if (i != outer && loops[i].Length >= 3)
                    face.Holes.Add(loops[i]);
            }
        }

        return faces;
    }

    private static CutPlane CanonicalPlane(Vector3 normal, Vector3 point)
    {
        normal = Vector3.Normalize(normal);
        var ax = MathF.Abs(normal.X);
        var ay = MathF.Abs(normal.Y);
        var az = MathF.Abs(normal.Z);
        var dominant = ax >= ay && ax >= az ? normal.X : ay >= az ? normal.Y : normal.Z;
        if (dominant < 0f)
            normal = -normal;
        return new CutPlane(normal, Vector3.Dot(normal, point));
    }

    private static CutPlane OutwardPlane(EditableMesh mesh, PlanarFace face)
    {
        var triangle = face.Triangles[0];
        var mid = (triangle[0] + triangle[1] + triangle[2]) / 3f;
        var normal = face.Plane.Normal;
        var probe = 2e-4f;
        var plusOutside = !ContainsRobust(mesh, mid + normal * probe);
        var minusOutside = !ContainsRobust(mesh, mid - normal * probe);
        if (minusOutside && !plusOutside)
            normal = -normal;
        else if (plusOutside == minusOutside)
        {
            var wound = Vector3.Cross(triangle[1] - triangle[0], triangle[2] - triangle[0]);
            if (wound.LengthSquared() > 1e-16f && Vector3.Dot(Vector3.Normalize(wound), normal) < 0f)
                normal = -normal;
        }

        return new CutPlane(normal, Vector3.Dot(normal, triangle[0]));
    }

    private static Vector3[] StripCollinear(Vector3[] loop)
    {
        if (loop.Length < 4)
            return loop;

        var current = loop;
        for (var pass = 0; pass < 8 && current.Length >= 4; pass++)
        {
            var kept = new List<Vector3>(current.Length);
            for (var i = 0; i < current.Length; i++)
            {
                var prev = current[(i - 1 + current.Length) % current.Length];
                var curr = current[i];
                var next = current[(i + 1) % current.Length];
                if ((curr - prev).LengthSquared() <= 1e-12f || OnSegment(prev, next, curr))
                    continue;
                kept.Add(curr);
            }

            if (kept.Count < 3 || kept.Count == current.Length)
                break;
            current = kept.ToArray();
        }

        return current.Length >= 3 ? current : loop;
    }

    private static bool OnSegment(Vector3 a, Vector3 b, Vector3 point)
    {
        var ab = b - a;
        var lengthSq = ab.LengthSquared();
        if (lengthSq < 1e-12f)
            return (point - a).LengthSquared() <= 1e-10f;
        var t = Vector3.Dot(point - a, ab) / lengthSq;
        if (t <= 1e-4f || t >= 1f - 1e-4f)
            return false;
        var projected = a + ab * t;
        return (point - projected).LengthSquared() <= 1e-10f;
    }

    private static List<Vector3[]> AllLoops(List<Vector3[]> triangles)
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

        var unused = new bool[open.Count];
        Array.Fill(unused, true);
        var loops = new List<Vector3[]>();
        for (var start = 0; start < open.Count; start++)
        {
            if (!unused[start])
                continue;

            var loop = new List<Vector3> { open[start].A, open[start].B };
            unused[start] = false;
            var closed = false;
            for (var guard = 0; guard < open.Count + 1; guard++)
            {
                var end = Quant.From(loop[^1]);
                var prev = Quant.From(loop[^2]);
                var next = -1;
                for (var i = 0; i < open.Count; i++)
                {
                    if (!unused[i])
                        continue;
                    var qa = Quant.From(open[i].A);
                    var qb = Quant.From(open[i].B);
                    if (!qa.Equals(end) && !qb.Equals(end))
                        continue;
                    var other = qa.Equals(end) ? qb : qa;
                    if (other.Equals(prev) && unused.Count(flag => flag) > 1)
                        continue;
                    next = i;
                    break;
                }

                if (next < 0)
                    break;
                var step = open[next];
                loop.Add(Quant.From(step.A).Equals(end) ? step.B : step.A);
                unused[next] = false;
                if (Quant.From(loop[0]).Equals(Quant.From(loop[^1])))
                {
                    loop.RemoveAt(loop.Count - 1);
                    closed = true;
                    break;
                }
            }

            if (closed && loop.Count >= 3)
                loops.Add(loop.ToArray());
        }

        return loops;
    }

    private static float LoopArea(Vector3[] loop, Vector3 normal)
    {
        var area = Vector3.Zero;
        for (var i = 0; i < loop.Length; i++)
            area += Vector3.Cross(loop[i], loop[(i + 1) % loop.Length]);
        return MathF.Abs(Vector3.Dot(area, normal)) * 0.5f;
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
        if (loop.Length < 3)
            return false;
        var oriented = Orient(loop, normal);
        foreach (var point in points)
        {
            if (!InsideLoop(oriented, point, normal) && !OnLoop(oriented, point))
                return false;
        }

        return true;
    }

    private static bool EmitHoles(
        EditableMesh dest,
        Vector3[] outer,
        List<Vector3[]> holes,
        Vector3[] added,
        Vector3 outward)
    {
        if (outer.Length < 3)
            return false;

        var outerLoop = Orient(outer, outward);
        var existing = holes.Select(hole => Orient(hole, -outward)).ToList();
        var extra = added.Length >= 3 ? Orient(added, -outward) : [];
        var angled = existing.OrderBy(hole => HoleAngle(hole, outerLoop)).ToList();
        var reversed = angled.AsEnumerable().Reverse().ToList();
        var together = extra.Length >= 3 ? existing.Append(extra).ToList() : existing;
        var togetherAngled = together.OrderBy(hole => HoleAngle(hole, outerLoop)).ToList();
        foreach (var order in HoleOrders(angled, reversed, extra, togetherAngled))
        {
            if (!TryBridgeHoles(outerLoop, order, outward, out var built))
                continue;
            AppendMesh(dest, built, flip: false);
            return true;
        }

        return false;
    }

    private static IEnumerable<List<Vector3[]>> HoleOrders(
        List<Vector3[]> angled,
        List<Vector3[]> reversed,
        Vector3[] extra,
        List<Vector3[]> togetherAngled)
    {
        yield return togetherAngled;
        yield return togetherAngled.AsEnumerable().Reverse().ToList();
        yield return ConcatHoles(angled, extra);
        yield return ConcatHoles(extra, angled);
        yield return ConcatHoles(reversed, extra);
        yield return ConcatHoles(extra, reversed);
    }

    private static List<Vector3[]> ConcatHoles(IReadOnlyList<Vector3[]> holes, Vector3[] extra)
    {
        var order = holes.ToList();
        if (extra.Length >= 3)
            order.Add(extra);
        return order;
    }

    private static List<Vector3[]> ConcatHoles(Vector3[] extra, IReadOnlyList<Vector3[]> holes)
    {
        var order = new List<Vector3[]>();
        if (extra.Length >= 3)
            order.Add(extra);
        order.AddRange(holes);
        return order;
    }

    private static bool TryBridgeHoles(Vector3[] outerLoop, List<Vector3[]> holes, Vector3 outward, out EditableMesh built)
    {
        built = new EditableMesh();
        var loop = outerLoop.ToList();
        var placed = new List<Vector3[]>();
        foreach (var hole in holes)
        {
            if (!BridgeLoop(loop, hole, outerLoop, placed))
                return false;
            placed.Add(hole);
        }

        return EarClip(built, loop, outward);
    }

    private static bool OverlapsExisting(List<Vector3[]> holes, Vector3[] added, Vector3 normal)
    {
        foreach (var hole in holes)
        {
            foreach (var point in added)
            {
                if (InsideLoop(hole, point, normal))
                    return true;
            }

            foreach (var point in hole)
            {
                if (InsideLoop(added, point, normal))
                    return true;
            }
        }

        return false;
    }

    private static bool InsideLoop(Vector3[] loop, Vector3 point, Vector3 normal)
    {
        var u = Perp(normal);
        var v = Vector3.Cross(normal, u);
        var px = Vector3.Dot(point, u);
        var py = Vector3.Dot(point, v);
        var inside = false;
        for (int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
        {
            var ix = Vector3.Dot(loop[i], u);
            var iy = Vector3.Dot(loop[i], v);
            var jx = Vector3.Dot(loop[j], u);
            var jy = Vector3.Dot(loop[j], v);
            if (iy > py != jy > py && px < (jx - ix) * (py - iy) / (jy - iy + 1e-20f) + ix)
                inside = !inside;
        }

        return inside;
    }

    private static bool BridgeLoop(List<Vector3> outer, Vector3[] inner, Vector3[] outerLoop, List<Vector3[]> placed)
    {
        if (outer.Count < 3 || inner.Length < 3)
            return false;

        var outerIndex = -1;
        var innerIndex = -1;
        var best = float.MaxValue;
        for (var i = 0; i < outer.Count; i++)
        {
            for (var j = 0; j < inner.Length; j++)
            {
                if (!BridgeClear(outer, inner, i, j) || !BridgeInside(outerLoop, placed, outer[i], inner[j]))
                    continue;
                var distance = (outer[i] - inner[j]).LengthSquared();
                if (distance < best)
                {
                    best = distance;
                    outerIndex = i;
                    innerIndex = j;
                }
            }
        }

        if (outerIndex < 0)
            return false;

        var loop = new List<Vector3>(outer.Count + inner.Length + 2);
        for (var k = 0; k <= outer.Count; k++)
            loop.Add(outer[(outerIndex + k) % outer.Count]);
        for (var k = 0; k <= inner.Length; k++)
            loop.Add(inner[(innerIndex + k) % inner.Length]);
        outer.Clear();
        outer.AddRange(loop);
        return true;
    }

    private static float HoleAngle(Vector3[] hole, Vector3[] outer)
    {
        var holeCenter = Vector3.Zero;
        foreach (var point in hole)
            holeCenter += point;
        holeCenter /= hole.Length;
        var outerCenter = Vector3.Zero;
        foreach (var point in outer)
            outerCenter += point;
        outerCenter /= outer.Length;
        var normal = Vector3.Normalize(Vector3.Cross(outer[1] - outer[0], outer[2] - outer[0]));
        var u = Perp(normal);
        var v = Vector3.Cross(normal, u);
        var delta = holeCenter - outerCenter;
        return MathF.Atan2(Vector3.Dot(delta, v), Vector3.Dot(delta, u));
    }

    private static bool BridgeInside(Vector3[] outerLoop, List<Vector3[]> placed, Vector3 a, Vector3 b)
    {
        var mid = (a + b) * 0.5f;
        var normal = Vector3.Cross(outerLoop[1] - outerLoop[0], outerLoop[2] - outerLoop[0]);
        if (normal.LengthSquared() < 1e-16f)
            return false;
        normal = Vector3.Normalize(normal);
        if (!InsideLoop(outerLoop, mid, normal) && !OnLoop(outerLoop, mid))
            return false;
        foreach (var hole in placed)
        {
            if (InsideLoop(hole, mid, normal))
                return false;
        }

        return true;
    }

    private static bool OnLoop(Vector3[] loop, Vector3 point)
    {
        for (var i = 0; i < loop.Length; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Length];
            var ab = b - a;
            var t = ab.LengthSquared() < 1e-16f ? 0f : System.Math.Clamp(Vector3.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f);
            if ((point - (a + ab * t)).LengthSquared() <= 1e-10f)
                return true;
        }

        return false;
    }

    private static bool BridgeClear(List<Vector3> outer, Vector3[] inner, int outerIndex, int innerIndex)
    {
        var a = outer[outerIndex];
        var b = inner[innerIndex];
        for (var i = 0; i < outer.Count; i++)
        {
            var c = outer[i];
            var d = outer[(i + 1) % outer.Count];
            if (SharesEndpoint(a, b, c, d))
                continue;
            if (SegmentsCross(a, b, c, d))
                return false;
        }

        for (var i = 0; i < inner.Length; i++)
        {
            var c = inner[i];
            var d = inner[(i + 1) % inner.Length];
            if (SharesEndpoint(a, b, c, d))
                continue;
            if (SegmentsCross(a, b, c, d))
                return false;
        }

        return true;
    }

    private static bool SharesEndpoint(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
        (a - c).LengthSquared() <= 1e-12f
        || (a - d).LengthSquared() <= 1e-12f
        || (b - c).LengthSquared() <= 1e-12f
        || (b - d).LengthSquared() <= 1e-12f;

    private static bool SegmentsCross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var ab = b - a;
        var ac = c - a;
        var ad = d - a;
        var cd = d - c;
        var ca = a - c;
        var cb = b - c;
        var n = Vector3.Cross(ab, cd);
        if (n.LengthSquared() < 1e-16f)
            return false;
        var s1 = Vector3.Dot(Vector3.Cross(ac, ab), n);
        var s2 = Vector3.Dot(Vector3.Cross(ad, ab), n);
        var s3 = Vector3.Dot(Vector3.Cross(ca, cd), n);
        var s4 = Vector3.Dot(Vector3.Cross(cb, cd), n);
        return s1 * s2 < 0f && s3 * s4 < 0f;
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
                if (IsFlatCorner(loop[prev], loop[curr], loop[next], outward))
                {
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }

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

    private static bool IsFlatCorner(Vector3 prev, Vector3 curr, Vector3 next, Vector3 outward)
    {
        if ((curr - prev).LengthSquared() <= 1e-12f || (next - curr).LengthSquared() <= 1e-12f)
            return true;
        return OnSegment(prev, next, curr);
    }

    private static Vector3 OutwardNormal(EditableMesh mesh, Vector3 point, Vector3 normal, Vector3 centroid)
    {
        var probe = 2e-4f;
        var plusOutside = !ContainsRobust(mesh, point + normal * probe);
        var minusOutside = !ContainsRobust(mesh, point - normal * probe);
        if (plusOutside && !minusOutside)
            return normal;
        if (minusOutside && !plusOutside)
            return -normal;
        return Vector3.Dot(normal, centroid - point) > 0f ? -normal : normal;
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
        var cross = Vector3.Dot(Vector3.Cross(b - a, c - a), outward);
        if (cross <= 1e-12f)
            return false;

        foreach (var index in remaining)
        {
            if (index == prev || index == curr || index == next)
                continue;
            var point = loop[index];
            if ((point - a).LengthSquared() <= 1e-12f || (point - b).LengthSquared() <= 1e-12f || (point - c).LengthSquared() <= 1e-12f)
                continue;
            if (PointInTriangle(point, a, b, c, outward))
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
        if (polygon.Length < 3)
            return;
        if (polygon.Length == 3)
        {
            AddOriented(dest, polygon[0], polygon[1], polygon[2], outward);
            return;
        }

        if (EarClip(dest, polygon.ToList(), outward))
            return;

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

    private static List<Vector3[]> SplitByPlanes(Vector3[] poly, List<PlanarFace> faces)
    {
        var fragments = new List<Vector3[]> { poly };
        var polyBounds = PolyBounds(poly);
        foreach (var face in faces)
        {
            if (!BoundsOverlap(polyBounds, FaceBounds(face)))
                continue;

            var next = new List<Vector3[]>();
            foreach (var fragment in fragments)
            {
                Span(fragment, face.Plane, out var min, out var max);
                if (min < -PlaneEps && max > PlaneEps)
                {
                    var inside = Clip(fragment, face.Plane, keepInside: true);
                    var outside = Clip(fragment, face.Plane, keepInside: false);
                    if (inside.Length >= 3)
                        next.Add(inside);
                    if (outside.Length >= 3)
                        next.Add(outside);
                }
                else
                    next.Add(fragment);
            }

            fragments = next;
        }

        return fragments;
    }

    private static (Vector3 Min, Vector3 Max) PolyBounds(Vector3[] poly)
    {
        var min = poly[0];
        var max = poly[0];
        for (var i = 1; i < poly.Length; i++)
        {
            min = Vector3.Min(min, poly[i]);
            max = Vector3.Max(max, poly[i]);
        }

        return (min, max);
    }

    private static (Vector3 Min, Vector3 Max) FaceBounds(PlanarFace face)
    {
        if (face.Loop.Length >= 3)
            return PolyBounds(face.Loop);

        var points = face.Triangles.SelectMany(triangle => triangle).ToArray();
        return points.Length == 0 ? (Vector3.Zero, Vector3.Zero) : PolyBounds(points);
    }

    private static bool BoundsOverlap((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b) =>
        a.Min.X <= b.Max.X + PlaneEps && a.Max.X + PlaneEps >= b.Min.X
        && a.Min.Y <= b.Max.Y + PlaneEps && a.Max.Y + PlaneEps >= b.Min.Y
        && a.Min.Z <= b.Max.Z + PlaneEps && a.Max.Z + PlaneEps >= b.Min.Z;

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

    private static EditableMesh ApplyRefined(EditableMesh left, EditableMesh right, MeshBooleanKind kind)
    {
        var edge = TargetEdge(left, right);
        var a = SubdivideNear(left, Bounds(right), edge);
        var b = kind == MeshBooleanKind.Difference ? right : SubdivideNear(right, Bounds(left), edge);
        return kind switch
        {
            MeshBooleanKind.Union => Union(a, b),
            MeshBooleanKind.Difference => Difference(a, b),
            MeshBooleanKind.Intersection => Intersection(a, b),
            _ => a.Clone(),
        };
    }

    private static EditableMesh UnionConvexTool(
        EditableMesh body,
        EditableMesh tool,
        List<CutPlane> toolPlanes)
    {
        var patches = new List<(Vector3[] Poly, Vector3 Normal)>();
        var clippedBody = new EditableMesh();
        EmitClipped(clippedBody, PlanarFaces(body).SelectMany(face => face.Triangles).ToList(), toolPlanes);
        for (var i = 0; i < clippedBody.Indices.Count; i += 3)
        {
            var a = clippedBody.Vertices[clippedBody.Indices[i]];
            var b = clippedBody.Vertices[clippedBody.Indices[i + 1]];
            var c = clippedBody.Vertices[clippedBody.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-16f)
                continue;
            patches.Add(([a, b, c], Vector3.Normalize(normal)));
        }

        var bodyFaces = PlanarFaces(body);
        foreach (var face in PlanarFaces(tool))
        {
            foreach (var poly in FacePolys(face))
            {
                foreach (var fragment in SplitByPlanes(poly, bodyFaces))
                {
                    if (fragment.Length < 3)
                        continue;
                    var centroid = Vector3.Zero;
                    foreach (var point in fragment)
                        centroid += point;
                    centroid /= fragment.Length;
                    if (!ContainsRobust(body, centroid))
                        patches.Add((fragment, face.Plane.Normal));
                }
            }
        }

        return EmitPatches(patches);
    }

    private static EditableMesh UnionByFaces(EditableMesh left, EditableMesh right)
    {
        var patches = new List<(Vector3[] Poly, Vector3 Normal)>();
        CollectOutside(patches, left, right, keepCoveredOverlap: true);
        CollectOutside(patches, right, left, keepCoveredOverlap: false);
        return EmitPatches(patches);
    }

    private static void CollectOutside(
        List<(Vector3[] Poly, Vector3 Normal)> patches,
        EditableMesh solid,
        EditableMesh other,
        bool keepCoveredOverlap)
    {
        var otherFaces = PlanarFaces(other);
        foreach (var face in PlanarFaces(solid))
        {
            var covers = CoplanarCovers(otherFaces, face.Plane);
            foreach (var poly in FacePolys(face))
            {
                if (covers.Count > 0)
                {
                    if (keepCoveredOverlap)
                    {
                        patches.Add((poly, face.Plane.Normal));
                        continue;
                    }

                    foreach (var kept in KeepUncovered(poly, covers))
                        patches.Add((kept, face.Plane.Normal));
                    continue;
                }

                foreach (var fragment in SplitByPlanes(poly, otherFaces))
                {
                    if (fragment.Length < 3)
                        continue;
                    var centroid = Vector3.Zero;
                    foreach (var point in fragment)
                        centroid += point;
                    centroid /= fragment.Length;
                    if (!ContainsRobust(other, centroid))
                        patches.Add((fragment, face.Plane.Normal));
                }
            }
        }
    }

    private static List<PlanarFace> CoplanarCovers(List<PlanarFace> faces, CutPlane plane)
    {
        var covers = new List<PlanarFace>();
        foreach (var face in faces)
        {
            if (face.Loop.Length < 3 && face.Triangles.Count == 0)
                continue;
            if (Vector3.Dot(face.Plane.Normal, plane.Normal) < 0.999f)
                continue;
            var sample = face.Loop.Length >= 3 ? face.Loop[0] : face.Triangles[0][0];
            if (MathF.Abs(Vector3.Dot(plane.Normal, sample) - plane.Offset) > PlaneEps)
                continue;
            covers.Add(face);
        }

        return covers;
    }

    private static List<Vector3[]> KeepUncovered(Vector3[] poly, List<PlanarFace> covers)
    {
        var pending = new List<Vector3[]> { poly };
        foreach (var cover in covers)
        {
            var next = new List<Vector3[]>();
            foreach (var fragment in pending)
                next.AddRange(OutsideCover(fragment, cover));
            pending = next;
        }

        return pending;
    }

    private static List<Vector3[]> OutsideCover(Vector3[] poly, PlanarFace cover)
    {
        var pieces = new List<Vector3[]> { poly };
        foreach (var (plane, a, b) in CoverEdges(cover))
        {
            var next = new List<Vector3[]>();
            foreach (var piece in pieces)
            {
                Span(piece, plane, out var min, out var max);
                if (min < -PlaneEps && max > PlaneEps && CrossesSegment(piece, plane, a, b))
                {
                    var inside = Clip(piece, plane, keepInside: true);
                    var outside = Clip(piece, plane, keepInside: false);
                    if (inside.Length >= 3)
                        next.Add(inside);
                    if (outside.Length >= 3)
                        next.Add(outside);
                }
                else
                    next.Add(piece);
            }

            pieces = next;
        }

        var kept = new List<Vector3[]>();
        foreach (var piece in pieces)
        {
            if (piece.Length < 3)
                continue;
            var centroid = Vector3.Zero;
            foreach (var point in piece)
                centroid += point;
            centroid /= piece.Length;
            if (!InsideCover(cover, centroid))
                kept.Add(piece);
        }

        return kept;
    }

    private static bool InsideCover(PlanarFace cover, Vector3 point)
    {
        if (cover.Loop.Length >= 3)
        {
            if (!InsideLoop(cover.Loop, point, cover.Plane.Normal))
                return false;
            foreach (var hole in cover.Holes)
            {
                if (InsideLoop(hole, point, cover.Plane.Normal))
                    return false;
            }

            return true;
        }

        foreach (var triangle in cover.Triangles)
        {
            if (PointInTriangle(point, triangle[0], triangle[1], triangle[2], cover.Plane.Normal))
                return true;
        }

        return false;
    }

    private static List<(CutPlane Plane, Vector3 A, Vector3 B)> CoverEdges(PlanarFace cover)
    {
        var edges = new List<(CutPlane Plane, Vector3 A, Vector3 B)>();
        if (cover.Loop.Length >= 3)
        {
            AddCoverEdges(edges, cover.Loop, cover.Plane.Normal);
            foreach (var hole in cover.Holes)
                AddCoverEdges(edges, hole, cover.Plane.Normal);
            return edges;
        }

        foreach (var triangle in cover.Triangles)
            AddCoverEdges(edges, triangle, cover.Plane.Normal);
        return edges;
    }

    private static void AddCoverEdges(List<(CutPlane Plane, Vector3 A, Vector3 B)> edges, Vector3[] loop, Vector3 normal)
    {
        for (var i = 0; i < loop.Length; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Length];
            var edge = Vector3.Cross(b - a, normal);
            if (edge.LengthSquared() < 1e-16f)
                continue;
            edge = Vector3.Normalize(edge);
            edges.Add((new CutPlane(edge, Vector3.Dot(edge, a)), a, b));
        }
    }

    private static bool CrossesSegment(Vector3[] poly, CutPlane plane, Vector3 a, Vector3 b)
    {
        var hits = new List<Vector3>();
        for (var i = 0; i < poly.Length; i++)
        {
            var current = poly[i];
            var next = poly[(i + 1) % poly.Length];
            var dc = Vector3.Dot(plane.Normal, current) - plane.Offset;
            var dn = Vector3.Dot(plane.Normal, next) - plane.Offset;
            if (MathF.Abs(dc) <= PlaneEps)
                hits.Add(current);
            if (dc * dn < 0f)
            {
                var denom = dc - dn;
                if (MathF.Abs(denom) > 1e-12f)
                    hits.Add(current + (next - current) * (dc / denom));
            }
        }

        if (hits.Count == 0)
            return false;

        var ab = b - a;
        var lengthSq = ab.LengthSquared();
        if (lengthSq < 1e-12f)
            return false;
        var minT = float.MaxValue;
        var maxT = float.MinValue;
        foreach (var hit in hits)
        {
            var t = Vector3.Dot(hit - a, ab) / lengthSq;
            minT = MathF.Min(minT, t);
            maxT = MathF.Max(maxT, t);
        }

        return maxT >= -1e-4f && minT <= 1f + 1e-4f;
    }

    private static IEnumerable<Vector3[]> FacePolys(PlanarFace face) =>
        face.Holes.Count == 0 && face.Loop.Length >= 3 ? [face.Loop] : face.Triangles;

    private static EditableMesh EmitPatches(List<(Vector3[] Poly, Vector3 Normal)> patches)
    {
        var vertices = new List<Vector3>();
        foreach (var patch in patches)
            vertices.AddRange(patch.Poly);

        var result = new EditableMesh();
        foreach (var patch in patches)
            EmitOriented(result, InsertEdgeVertices(patch.Poly, vertices), patch.Normal);
        return result;
    }

    private static List<CutPlane> SupportingPlanes(EditableMesh mesh)
    {
        if (TryGetConvexPlanes(mesh, out var convex))
            return convex;

        var planes = new List<CutPlane>();
        var centroid = Vector3.Zero;
        for (var i = 0; i < mesh.VertexCount; i++)
            centroid += mesh.Vertices[i];
        centroid /= MathF.Max(mesh.VertexCount, 1);

        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-16f)
                continue;
            normal = Vector3.Normalize(normal);
            normal = OutwardNormal(mesh, a, normal, centroid);
            var offset = Vector3.Dot(normal, a);
            if (planes.Exists(p => Vector3.Dot(p.Normal, normal) > 0.9999f && MathF.Abs(p.Offset - offset) <= PlaneEps))
                continue;
            if (!Supports(mesh, normal, offset))
                continue;
            planes.Add(new CutPlane(normal, offset));
        }

        return planes;
    }

    private static bool Supports(EditableMesh mesh, Vector3 normal, float offset)
    {
        for (var v = 0; v < mesh.VertexCount; v++)
        {
            if (Vector3.Dot(normal, mesh.Vertices[v]) - offset > 2e-4f)
                return false;
        }

        return true;
    }

    private static EditableMesh ClassifyOutside(EditableMesh mesh, List<CutPlane> planes)
    {
        var outside = new EditableMesh();
        var pending = mesh.Clone();
        foreach (var plane in planes)
        {
            AppendMesh(outside, SplitKeep(pending, plane, keepInside: false), flip: false);
            pending = SplitKeep(pending, plane, keepInside: true);
        }

        return outside;
    }

    private static EditableMesh ClipInsidePlanes(EditableMesh mesh, List<CutPlane> planes)
    {
        var pending = mesh.Clone();
        foreach (var plane in planes)
            pending = SplitKeep(pending, plane, keepInside: true);
        return pending;
    }

    private static EditableMesh SplitKeep(EditableMesh mesh, CutPlane plane, bool keepInside)
    {
        var result = new EditableMesh();
        var remap = new int[mesh.VertexCount];
        Array.Fill(remap, -1);
        var cuts = new Dictionary<(int, int), int>();

        int MapVertex(int index)
        {
            if (remap[index] >= 0)
                return remap[index];
            remap[index] = result.AddVertex(mesh.Vertices[index]);
            return remap[index];
        }

        int CutVertex(int i, int j)
        {
            var key = i < j ? (i, j) : (j, i);
            if (cuts.TryGetValue(key, out var id))
                return id;
            var a = mesh.Vertices[i];
            var b = mesh.Vertices[j];
            var da = Vector3.Dot(plane.Normal, a) - plane.Offset;
            var db = Vector3.Dot(plane.Normal, b) - plane.Offset;
            var denom = da - db;
            id = result.AddVertex(MathF.Abs(denom) < 1e-12f ? a : a + (b - a) * (da / denom));
            cuts[key] = id;
            return id;
        }

        bool Keep(int index) =>
            keepInside
                ? Vector3.Dot(plane.Normal, mesh.Vertices[index]) - plane.Offset <= PlaneEps
                : Vector3.Dot(plane.Normal, mesh.Vertices[index]) - plane.Offset >= -PlaneEps;

        for (var t = 0; t < mesh.Indices.Count; t += 3)
        {
            var i0 = mesh.Indices[t];
            var i1 = mesh.Indices[t + 1];
            var i2 = mesh.Indices[t + 2];
            var loop = new List<int>(4);
            AddSplitEdge(loop, i0, i1, Keep, MapVertex, CutVertex);
            AddSplitEdge(loop, i1, i2, Keep, MapVertex, CutVertex);
            AddSplitEdge(loop, i2, i0, Keep, MapVertex, CutVertex);
            if (loop.Count > 1 && loop[0] == loop[^1])
                loop.RemoveAt(loop.Count - 1);
            if (loop.Count < 3)
                continue;
            for (var i = 2; i < loop.Count; i++)
            {
                if (loop[0] == loop[i - 1] || loop[i - 1] == loop[i] || loop[i] == loop[0])
                    continue;
                var area = Vector3.Cross(
                    result.Vertices[loop[i - 1]] - result.Vertices[loop[0]],
                    result.Vertices[loop[i]] - result.Vertices[loop[0]]);
                if (area.LengthSquared() > 1e-16f)
                    result.AddTriangle(loop[0], loop[i - 1], loop[i]);
            }
        }

        return result;
    }

    private static void AddSplitEdge(
        List<int> loop,
        int start,
        int end,
        Func<int, bool> keep,
        Func<int, int> mapVertex,
        Func<int, int, int> cutVertex)
    {
        var startKeep = keep(start);
        var endKeep = keep(end);
        if (startKeep)
            AddUniqueIndex(loop, mapVertex(start));
        if (startKeep != endKeep)
            AddUniqueIndex(loop, cutVertex(start, end));
    }

    private static void AddUniqueIndex(List<int> loop, int index)
    {
        if (loop.Count == 0 || loop[^1] != index)
            loop.Add(index);
    }

    private static void AppendProbed(
        EditableMesh dest,
        EditableMesh source,
        EditableMesh solid,
        EditableMesh tool,
        bool keepInside,
        bool flip)
    {
        var interior = Vector3.Zero;
        for (var i = 0; i < tool.VertexCount; i++)
            interior += tool.Vertices[i];
        interior /= MathF.Max(tool.VertexCount, 1);

        for (var i = 0; i < source.Indices.Count; i += 3)
        {
            var a = source.Vertices[source.Indices[i]];
            var b = source.Vertices[source.Indices[i + 1]];
            var c = source.Vertices[source.Indices[i + 2]];
            var centroid = (a + b + c) / 3f;
            var inward = interior - centroid;
            if (inward.LengthSquared() > 1e-16f)
                centroid += Vector3.Normalize(inward) * 2e-5f;
            var inside = ContainsRobust(solid, centroid);
            if (inside != keepInside)
                continue;
            var ia = dest.AddVertex(a);
            var ib = dest.AddVertex(b);
            var ic = dest.AddVertex(c);
            if (flip)
                dest.AddTriangle(ia, ic, ib);
            else
                dest.AddTriangle(ia, ib, ic);
        }
    }

    private static bool ContainsRobust(EditableMesh mesh, Vector3 point)
    {
        var votes = 0;
        if (ContainsAlong(mesh, point, Vector3.UnitX))
            votes++;
        if (ContainsAlong(mesh, point, Vector3.UnitY))
            votes++;
        if (ContainsAlong(mesh, point, Vector3.UnitZ))
            votes++;
        return votes >= 2;
    }

    private static bool ContainsAlong(EditableMesh mesh, Vector3 point, Vector3 dir)
    {
        var (min, max) = Bounds(mesh);
        if (point.X < min.X || point.X > max.X
            || point.Y < min.Y || point.Y > max.Y
            || point.Z < min.Z || point.Z > max.Z)
            return false;

        var hits = 0;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(point, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return (hits & 1) == 1;
    }

    private static EditableMesh SplitCoplanarTJunctions(EditableMesh mesh)
    {
        var current = MeshWeld.Apply(mesh, new WeldOptions(1e-5f));
        if (current.FindBoundaryEdges().Count == 0)
            return current;

        for (var pass = 0; pass < 16 && current.TriangleCount < MaxTriangles; pass++)
        {
            var boundary = new HashSet<(int, int)>();
            foreach (var edge in current.FindBoundaryEdges())
                boundary.Add(edge.A < edge.B ? (edge.A, edge.B) : (edge.B, edge.A));
            var next = new EditableMesh();
            var split = false;
            for (var i = 0; i < current.Indices.Count; i += 3)
            {
                var ia = current.Indices[i];
                var ib = current.Indices[i + 1];
                var ic = current.Indices[i + 2];
                if (!TryFindCoplanarTJunction(current, ia, ib, ic, boundary, out var edge, out var vertex))
                {
                    next.AddTriangle(
                        next.AddVertex(current.Vertices[ia]),
                        next.AddVertex(current.Vertices[ib]),
                        next.AddVertex(current.Vertices[ic]));
                    continue;
                }

                split = true;
                var pa = next.AddVertex(current.Vertices[ia]);
                var pb = next.AddVertex(current.Vertices[ib]);
                var pc = next.AddVertex(current.Vertices[ic]);
                var pv = next.AddVertex(vertex);
                if (edge == 0)
                {
                    next.AddTriangle(pa, pv, pc);
                    next.AddTriangle(pv, pb, pc);
                }
                else if (edge == 1)
                {
                    next.AddTriangle(pb, pv, pa);
                    next.AddTriangle(pv, pc, pa);
                }
                else
                {
                    next.AddTriangle(pc, pv, pb);
                    next.AddTriangle(pv, pa, pb);
                }
            }

            current = MeshWeld.Apply(next, new WeldOptions(1e-5f));
            if (!split || current.FindBoundaryEdges().Count == 0)
                break;
        }

        return current;
    }

    private static bool TryFindCoplanarTJunction(
        EditableMesh mesh,
        int ia,
        int ib,
        int ic,
        HashSet<(int, int)> boundary,
        out int edge,
        out Vector3 vertex)
    {
        edge = -1;
        vertex = default;
        var a = mesh.Vertices[ia];
        var b = mesh.Vertices[ib];
        var c = mesh.Vertices[ic];
        var normal = Vector3.Cross(b - a, c - a);
        if (normal.LengthSquared() < 1e-16f)
            return false;
        normal = Vector3.Normalize(normal);
        if (IsBoundary(boundary, ia, ib) && TryCoplanarEdgeVertex(mesh, a, b, ia, ib, ic, normal, out vertex))
        {
            edge = 0;
            return true;
        }

        if (IsBoundary(boundary, ib, ic) && TryCoplanarEdgeVertex(mesh, b, c, ia, ib, ic, normal, out vertex))
        {
            edge = 1;
            return true;
        }

        if (IsBoundary(boundary, ic, ia) && TryCoplanarEdgeVertex(mesh, c, a, ia, ib, ic, normal, out vertex))
        {
            edge = 2;
            return true;
        }

        return false;
    }

    private static bool IsBoundary(HashSet<(int, int)> boundary, int a, int b) =>
        boundary.Contains(a < b ? (a, b) : (b, a));

    private static bool TryCoplanarEdgeVertex(
        EditableMesh mesh,
        Vector3 a,
        Vector3 b,
        int ia,
        int ib,
        int ic,
        Vector3 normal,
        out Vector3 vertex)
    {
        vertex = default;
        var ab = b - a;
        var lengthSq = ab.LengthSquared();
        if (lengthSq < 1e-12f)
            return false;

        var best = 2f;
        var found = false;
        for (var i = 0; i < mesh.VertexCount; i++)
        {
            if (i == ia || i == ib || i == ic)
                continue;
            var point = mesh.Vertices[i];
            if (MathF.Abs(Vector3.Dot(point - a, normal)) > 2e-5f)
                continue;
            var t = Vector3.Dot(point - a, ab) / lengthSq;
            if (t <= 1e-4f || t >= 1f - 1e-4f)
                continue;
            if ((point - (a + ab * t)).LengthSquared() > 4e-10f)
                continue;
            if (t < best)
            {
                best = t;
                vertex = point;
                found = true;
            }
        }

        return found;
    }

    private static void AppendMesh(EditableMesh dest, EditableMesh source, bool flip)
    {
        for (var i = 0; i < source.Indices.Count; i += 3)
        {
            var a = dest.AddVertex(source.Vertices[source.Indices[i]]);
            var b = dest.AddVertex(source.Vertices[source.Indices[i + 1]]);
            var c = dest.AddVertex(source.Vertices[source.Indices[i + 2]]);
            if (flip)
                dest.AddTriangle(a, c, b);
            else
                dest.AddTriangle(a, b, c);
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

    public static bool ContainsPoint(EditableMesh mesh, Vector3 point) => Contains(mesh, point);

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
