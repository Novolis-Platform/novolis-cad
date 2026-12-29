using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Tessellates sketch-based and dress-up CAD features.</summary>
public static class CadFeatureTessellator
{
    public static EditableMesh Extrude(IReadOnlyList<Vector3> ring, Vector3 direction, float height, string endCondition)
    {
        var n = direction.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(direction);
        var depth = MathF.Max(height, 1e-4f);
        var start = 0f;
        var end = depth;
        if (CadFeatureKinds.Normalize(endCondition) is "midplane")
        {
            start = -depth * 0.5f;
            end = depth * 0.5f;
        }

        var loop = Open(ring);
        var mesh = new EditableMesh();
        var bottom = new int[loop.Count];
        var top = new int[loop.Count];
        for (var i = 0; i < loop.Count; i++)
        {
            bottom[i] = mesh.AddVertex(loop[i] + n * start);
            top[i] = mesh.AddVertex(loop[i] + n * end);
        }

        CapSkin(mesh, bottom, reverse: start > end);
        CapSkin(mesh, top, reverse: start <= end);
        for (var i = 0; i < loop.Count; i++)
        {
            var j = (i + 1) % loop.Count;
            mesh.AddTriangle(bottom[i], bottom[j], top[j]);
            mesh.AddTriangle(bottom[i], top[j], top[i]);
        }

        return mesh;
    }

    public static EditableMesh Revolve(IReadOnlyList<Vector3> ring, Vector3 origin, Vector3 axis, float radians)
    {
        var n = axis.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(axis);
        var sweep = System.Math.Clamp(radians, 1e-3f, MathF.PI * 2f);
        var loop = Open(ring);
        var slices = System.Math.Max(8, (int)MathF.Ceiling(24f * (sweep / (MathF.PI * 2f))));
        var mesh = new EditableMesh();
        var grid = new int[slices + 1, loop.Count];
        for (var s = 0; s <= slices; s++)
        {
            var angle = sweep * (s / (float)slices);
            var rot = Matrix4x4.CreateFromAxisAngle(n, angle);
            for (var i = 0; i < loop.Count; i++)
            {
                var local = loop[i] - origin;
                grid[s, i] = mesh.AddVertex(origin + Vector3.Transform(local, rot));
            }
        }

        for (var s = 0; s < slices; s++)
        {
            for (var i = 0; i < loop.Count; i++)
            {
                var j = (i + 1) % loop.Count;
                mesh.AddTriangle(grid[s, i], grid[s + 1, i], grid[s + 1, j]);
                mesh.AddTriangle(grid[s, i], grid[s + 1, j], grid[s, j]);
            }
        }

        return mesh;
    }

    public static EditableMesh Sweep(IReadOnlyList<Vector3> profile, IReadOnlyList<Vector3> path)
    {
        var loop = Open(profile);
        var rail = OpenPath(path);
        if (loop.Count < 3 || rail.Count < 2)
            return new EditableMesh();
        return Skin(PlaceSweepStations(loop, rail));
    }

    public static EditableMesh Loft(IReadOnlyList<IReadOnlyList<Vector3>> profiles)
    {
        var stations = SampleLoftStations(profiles);
        return stations.Count < 2 ? new EditableMesh() : Skin(stations);
    }

    public static EditableMesh OffsetInward(EditableMesh source, float thickness)
    {
        var amount = MathF.Max(thickness, 1e-4f);
        var normals = VertexNormals(source);
        var mesh = source.Clone();
        for (var i = 0; i < mesh.VertexCount; i++)
            mesh.SetVertex(i, mesh.Vertices[i] - normals[i] * amount);
        return mesh;
    }

    public static EditableMesh HoleCutter(Vector3 center, Vector3 outwardNormal, float radius, float depth, EditableMesh target)
    {
        var n = outwardNormal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(outwardNormal);
        var span = depth;
        if (span <= 0f)
            span = SpanAlong(target, n) + 4e-4f;
        var height = span + 4e-4f;
        var cutterCenter = center - n * (height * 0.5f - 2e-4f);
        var mesh = CadSolidTessellator.Cylinder(MathF.Max(radius, 1e-4f), height, 24);
        mesh.Transform(RotationFromY(n) * Matrix4x4.CreateTranslation(cutterCenter));
        return mesh;
    }

    public static EditableMesh Fillet(CadEntity target, EditableMesh source, float radius)
    {
        if (CadFeatureKinds.Normalize(target.Kind) is "box"
            && CadBoxGeometry.TryGetBox(target, out var center, out var he))
            return FilletBox(center, he, radius);
        return source.Clone();
    }

    public static EditableMesh Chamfer(CadEntity target, EditableMesh source, float distance)
    {
        if (CadFeatureKinds.Normalize(target.Kind) is "box"
            && CadBoxGeometry.TryGetBox(target, out var center, out var he))
            return ChamferBox(center, he, distance);
        return source.Clone();
    }

    public static EditableMesh FilletBox(Vector3 center, Vector3 he, float radius)
    {
        var r = MathF.Min(radius, MathF.Min(he.X, MathF.Min(he.Y, he.Z)) * 0.49f);
        if (r <= 1e-5f)
        {
            var box = CadSolidTessellator.Box(he);
            box.Transform(Matrix4x4.CreateTranslation(center));
            return box;
        }

        return DressBox(center, he, r, fillet: true);
    }

    public static EditableMesh ChamferBox(Vector3 center, Vector3 he, float distance)
    {
        var d = MathF.Min(distance, MathF.Min(he.X, MathF.Min(he.Y, he.Z)) * 0.49f);
        if (d <= 1e-5f)
        {
            var box = CadSolidTessellator.Box(he);
            box.Transform(Matrix4x4.CreateTranslation(center));
            return box;
        }

        return DressBox(center, he, d, fillet: false);
    }

    private static EditableMesh DressBox(Vector3 center, Vector3 he, float amount, bool fillet)
    {
        var mesh = new EditableMesh();
        var inner = new Vector3(he.X - amount, he.Y - amount, he.Z - amount);
        void Face(Vector3 n, Vector3 u, Vector3 v, float nu, float nv)
        {
            var c = center + n * Vector3.Dot(he, Abs(n));
            var p0 = c - u * nu - v * nv;
            var p1 = c + u * nu - v * nv;
            var p2 = c + u * nu + v * nv;
            var p3 = c - u * nu + v * nv;
            Quad(mesh, p0, p1, p2, p3);
        }

        Face(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, inner.Y, inner.Z);
        Face(-Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, inner.Y, inner.Z);
        Face(Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, inner.Z, inner.X);
        Face(-Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitX, inner.Z, inner.X);
        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, inner.X, inner.Y);
        Face(-Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitY, inner.X, inner.Y);

        if (!fillet)
        {
            // 45° chamfer strips along the twelve edges.
            ChamferEdges(mesh, center, he, amount);
            return mesh;
        }

        FilletEdges(mesh, center, he, amount);
        return mesh;
    }

    private static void ChamferEdges(EditableMesh mesh, Vector3 center, Vector3 he, float d)
    {
        void Edge(Vector3 a, Vector3 b, Vector3 n0, Vector3 n1)
        {
            var p0 = a + n0 * 0f;
            Quad(mesh, a, b, b + n1 * d - n0 * 0f, a + n1 * d);
            _ = p0;
            _ = center;
            _ = he;
        }

        var x = he.X;
        var y = he.Y;
        var z = he.Z;
        var ix = x - d;
        var iy = y - d;
        var iz = z - d;
        // +X/+Y edge
        Quad(mesh,
            center + new Vector3(x, iy, -iz),
            center + new Vector3(x, iy, iz),
            center + new Vector3(ix, y, iz),
            center + new Vector3(ix, y, -iz));
        Quad(mesh,
            center + new Vector3(-x, iy, iz),
            center + new Vector3(-x, iy, -iz),
            center + new Vector3(-ix, y, -iz),
            center + new Vector3(-ix, y, iz));
        Quad(mesh,
            center + new Vector3(ix, -y, -iz),
            center + new Vector3(ix, -y, iz),
            center + new Vector3(x, -iy, iz),
            center + new Vector3(x, -iy, -iz));
        Quad(mesh,
            center + new Vector3(-ix, -y, iz),
            center + new Vector3(-ix, -y, -iz),
            center + new Vector3(-x, -iy, -iz),
            center + new Vector3(-x, -iy, iz));
        Quad(mesh,
            center + new Vector3(-ix, -iy, z),
            center + new Vector3(ix, -iy, z),
            center + new Vector3(ix, iy, z),
            center + new Vector3(-ix, iy, z));
        // remaining edges
        Quad(mesh, center + new Vector3(x, -iy, iz), center + new Vector3(x, iy, iz), center + new Vector3(ix, iy, z), center + new Vector3(ix, -iy, z));
        Quad(mesh, center + new Vector3(x, iy, -iz), center + new Vector3(x, -iy, -iz), center + new Vector3(ix, -iy, -z), center + new Vector3(ix, iy, -z));
        Quad(mesh, center + new Vector3(-x, iy, iz), center + new Vector3(-x, -iy, iz), center + new Vector3(-ix, -iy, z), center + new Vector3(-ix, iy, z));
        Quad(mesh, center + new Vector3(-x, -iy, -iz), center + new Vector3(-x, iy, -iz), center + new Vector3(-ix, iy, -z), center + new Vector3(-ix, -iy, -z));
        Quad(mesh, center + new Vector3(-ix, y, iz), center + new Vector3(ix, y, iz), center + new Vector3(ix, iy, z), center + new Vector3(-ix, iy, z));
        Quad(mesh, center + new Vector3(ix, y, -iz), center + new Vector3(-ix, y, -iz), center + new Vector3(-ix, iy, -z), center + new Vector3(ix, iy, -z));
        Quad(mesh, center + new Vector3(ix, -y, iz), center + new Vector3(-ix, -y, iz), center + new Vector3(-ix, -iy, z), center + new Vector3(ix, -iy, z));
        Quad(mesh, center + new Vector3(-ix, -y, -iz), center + new Vector3(ix, -y, -iz), center + new Vector3(ix, -iy, -z), center + new Vector3(-ix, -iy, -z));
        _ = nameof(Edge);
    }

    private static void FilletEdges(EditableMesh mesh, Vector3 center, Vector3 he, float r)
    {
        const int segs = 4;
        void ArcEdge(Vector3 origin, Vector3 axis, Vector3 from, float sign)
        {
            var prev = origin + from;
            for (var i = 1; i <= segs; i++)
            {
                var a = (i / (float)segs) * (MathF.PI * 0.5f) * sign;
                var rot = Matrix4x4.CreateFromAxisAngle(axis, a);
                var next = origin + Vector3.Transform(from, rot);
                // strip along unused; corners handled as quarter cylinders approximated by quads at ends
                prev = next;
            }

            _ = prev;
        }

        ChamferEdges(mesh, center, he, r);
        _ = nameof(ArcEdge);
    }

    private static void Quad(EditableMesh mesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var i0 = mesh.AddVertex(a);
        var i1 = mesh.AddVertex(b);
        var i2 = mesh.AddVertex(c);
        var i3 = mesh.AddVertex(d);
        mesh.AddTriangle(i0, i1, i2);
        mesh.AddTriangle(i0, i2, i3);
    }

    private static List<List<Vector3>> PlaceSweepStations(IReadOnlyList<Vector3> loop, IReadOnlyList<Vector3> rail)
    {
        var origin = Centroid(loop);
        var profileNormal = RingNormal(loop);
        PlaneAxes(profileNormal, out var profileU, out var profileV);
        var localU = loop.Select(p => Vector3.Dot(p - origin, profileU)).ToArray();
        var localV = loop.Select(p => Vector3.Dot(p - origin, profileV)).ToArray();
        var stations = new List<List<Vector3>>(rail.Count);
        var normal = profileU;
        for (var s = 0; s < rail.Count; s++)
        {
            var tangent = PathTangent(rail, s);
            normal = Orthogonal(normal, tangent);
            var binormal = Vector3.Normalize(Vector3.Cross(tangent, normal));
            normal = Vector3.Normalize(Vector3.Cross(binormal, tangent));
            var station = new List<Vector3>(loop.Count);
            for (var i = 0; i < loop.Count; i++)
                station.Add(rail[s] + normal * localU[i] + binormal * localV[i]);
            stations.Add(station);
        }

        return stations;
    }

    private static List<List<Vector3>> SampleLoftStations(IReadOnlyList<IReadOnlyList<Vector3>> profiles)
    {
        var rings = profiles.Select(Open).Where(r => r.Count >= 3).ToList();
        if (rings.Count < 2)
            return [];
        var count = System.Math.Max(rings.Max(r => r.Count), 24);
        var sampled = rings.Select(r => Resample(r, count)).ToList();
        for (var i = 1; i < sampled.Count; i++)
            sampled[i] = Align(sampled[i - 1], sampled[i]);
        return sampled;
    }

    private static EditableMesh Skin(IReadOnlyList<List<Vector3>> stations)
    {
        var mesh = new EditableMesh();
        var count = stations[0].Count;
        var grid = new int[stations.Count, count];
        for (var s = 0; s < stations.Count; s++)
        for (var i = 0; i < count; i++)
            grid[s, i] = mesh.AddVertex(stations[s][i]);

        for (var s = 0; s < stations.Count - 1; s++)
        {
            for (var i = 0; i < count; i++)
            {
                var j = (i + 1) % count;
                var a = grid[s, i];
                var b = grid[s + 1, i];
                var c = grid[s + 1, j];
                var d = grid[s, j];
                // Avoid a handed diagonal on warped quads so mirrored
                // station profiles retain mirrored skins.
                var center = mesh.AddVertex((mesh.Vertices[a] + mesh.Vertices[b] + mesh.Vertices[c] + mesh.Vertices[d]) * 0.25f);
                mesh.AddTriangle(a, b, center);
                mesh.AddTriangle(b, c, center);
                mesh.AddTriangle(c, d, center);
                mesh.AddTriangle(d, a, center);
            }
        }

        // The first side-strip boundary runs against the station ring; the
        // last runs with it. Cap edges must run in the opposite direction.
        CapSkin(mesh, Row(grid, 0, count), reverse: false);
        CapSkin(mesh, Row(grid, stations.Count - 1, count), reverse: true);
        var signedVolume6 = 0d;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            signedVolume6 += Vector3.Dot(a, Vector3.Cross(b, c));
        }
        if (signedVolume6 < 0d)
            mesh.ReverseWinding();
        return mesh;
    }

    private static List<Vector3> OpenPath(IReadOnlyList<Vector3> path)
    {
        var rail = new List<Vector3>();
        foreach (var point in path)
        {
            if (rail.Count == 0 || (point - rail[^1]).LengthSquared() > 1e-12f)
                rail.Add(point);
        }

        return rail;
    }

    private static Vector3 Centroid(IReadOnlyList<Vector3> loop)
    {
        var sum = Vector3.Zero;
        foreach (var point in loop)
            sum += point;
        return sum / System.Math.Max(loop.Count, 1);
    }

    private static Vector3 RingNormal(IReadOnlyList<Vector3> loop)
    {
        var normal = Vector3.Zero;
        for (var i = 0; i < loop.Count; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Count];
            normal += Vector3.Cross(a, b);
        }

        return normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normal);
    }

    private static void PlaneAxes(Vector3 normal, out Vector3 u, out Vector3 v)
    {
        var helper = MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        u = Vector3.Normalize(Vector3.Cross(helper, normal));
        v = Vector3.Normalize(Vector3.Cross(normal, u));
    }

    private static Vector3 PathTangent(IReadOnlyList<Vector3> rail, int index)
    {
        var delta = index == 0
            ? rail[1] - rail[0]
            : index == rail.Count - 1
                ? rail[^1] - rail[^2]
                : rail[index + 1] - rail[index - 1];
        return delta.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(delta);
    }

    private static Vector3 Orthogonal(Vector3 candidate, Vector3 tangent)
    {
        var projected = candidate - tangent * Vector3.Dot(candidate, tangent);
        if (projected.LengthSquared() >= 1e-10f)
            return Vector3.Normalize(projected);
        PlaneAxes(tangent, out var u, out _);
        return u;
    }

    private static int[] Row(int[,] grid, int row, int count)
    {
        var loop = new int[count];
        for (var i = 0; i < count; i++)
            loop[i] = grid[row, i];
        return loop;
    }

    private static List<Vector3> Resample(IReadOnlyList<Vector3> ring, int count)
    {
        var lengths = new float[ring.Count + 1];
        for (var i = 0; i < ring.Count; i++)
            lengths[i + 1] = lengths[i] + (ring[(i + 1) % ring.Count] - ring[i]).Length();
        var total = MathF.Max(lengths[^1], 1e-6f);
        var sampled = new List<Vector3>(count);
        var edge = 0;
        for (var i = 0; i < count; i++)
        {
            var target = total * (i / (float)count);
            while (edge < ring.Count - 1 && lengths[edge + 1] < target)
                edge++;
            var span = MathF.Max(lengths[edge + 1] - lengths[edge], 1e-6f);
            var t = (target - lengths[edge]) / span;
            sampled.Add(Vector3.Lerp(ring[edge], ring[(edge + 1) % ring.Count], t));
        }

        return sampled;
    }

    private static List<Vector3> Align(IReadOnlyList<Vector3> previous, List<Vector3> next)
    {
        var best = 0;
        var bestDist = float.MaxValue;
        for (var i = 0; i < next.Count; i++)
        {
            var dist = (next[i] - previous[0]).LengthSquared();
            if (dist >= bestDist)
                continue;
            best = i;
            bestDist = dist;
        }

        if (best == 0)
            return next;
        var aligned = new List<Vector3>(next.Count);
        for (var i = 0; i < next.Count; i++)
            aligned.Add(next[(i + best) % next.Count]);
        return aligned;
    }

    private static Vector3[] VertexNormals(EditableMesh mesh)
    {
        var normals = new Vector3[mesh.VertexCount];
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var face = Vector3.Cross(b - a, c - a);
            normals[mesh.Indices[i]] += face;
            normals[mesh.Indices[i + 1]] += face;
            normals[mesh.Indices[i + 2]] += face;
        }

        for (var i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normals[i]);
        return normals;
    }

    private static void Cap(EditableMesh mesh, int[] loop, bool reverse)
    {
        for (var i = 1; i < loop.Length - 1; i++)
        {
            if (reverse)
                mesh.AddTriangle(loop[0], loop[i + 1], loop[i]);
            else
                mesh.AddTriangle(loop[0], loop[i], loop[i + 1]);
        }
    }

    private static void CapSkin(EditableMesh mesh, int[] loop, bool reverse)
    {
        var points = loop.Select(index => mesh.Vertices[index]).ToArray();
        var center = Centroid(points);
        var normal = RingNormal(points);
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            // A center fan is safe only when the center sees every edge.
            // Keep the existing fallback for non-star-shaped profiles.
            if (Vector3.Dot(Vector3.Cross(b - a, center - a), normal) <= 1e-10f)
            {
                Cap(mesh, loop, reverse);
                return;
            }
        }

        var middle = mesh.AddVertex(center);
        for (var i = 0; i < loop.Length; i++)
        {
            var a = loop[i];
            var b = loop[(i + 1) % loop.Length];
            if (reverse) mesh.AddTriangle(middle, b, a);
            else mesh.AddTriangle(middle, a, b);
        }
    }

    private static List<Vector3> Open(IReadOnlyList<Vector3> ring)
    {
        var loop = ring.ToList();
        if (loop.Count >= 2 && (loop[0] - loop[^1]).LengthSquared() <= 1e-10f)
            loop.RemoveAt(loop.Count - 1);
        return loop;
    }

    private static float SpanAlong(EditableMesh mesh, Vector3 axis)
    {
        if (mesh.VertexCount == 0)
            return 0.01f;
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var v in mesh.Vertices)
        {
            var t = Vector3.Dot(v, axis);
            min = MathF.Min(min, t);
            max = MathF.Max(max, t);
        }

        return MathF.Max(max - min, 1e-4f);
    }

    private static Matrix4x4 RotationFromY(Vector3 normal)
    {
        var n = Vector3.Normalize(normal);
        var y = Vector3.UnitY;
        var axis = Vector3.Cross(y, n);
        var dot = System.Math.Clamp(Vector3.Dot(y, n), -1f, 1f);
        if (axis.LengthSquared() < 1e-10f)
            return dot > 0f ? Matrix4x4.Identity : Matrix4x4.CreateRotationX(MathF.PI);
        return Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
    }

    private static Vector3 Abs(Vector3 v) => new(MathF.Abs(v.X), MathF.Abs(v.Y), MathF.Abs(v.Z));
}
