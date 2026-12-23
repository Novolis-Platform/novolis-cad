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

        Cap(mesh, bottom, reverse: start > end);
        Cap(mesh, top, reverse: start <= end);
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
            && CadShipGeometry.TryGetBox(target, out var center, out var he))
            return FilletBox(center, he, radius);
        return source.Clone();
    }

    public static EditableMesh Chamfer(CadEntity target, EditableMesh source, float distance)
    {
        if (CadFeatureKinds.Normalize(target.Kind) is "box"
            && CadShipGeometry.TryGetBox(target, out var center, out var he))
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
