using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>
/// Projected plan area of a triangle mesh. The result is the silhouette on the plane
/// perpendicular to the chosen axis, not the sum of both faces.
/// </summary>
public static class CadPlanMeasure
{
    public const int DefaultGrid = 256;

    public static float PlanArea(EditableMesh mesh, Vector3? axis = null, int grid = DefaultGrid)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var mask = Raster(mesh, axis ?? Vector3.UnitZ, grid, out var cellArea);
        var covered = 0;
        foreach (var cell in mask)
        {
            if (cell)
                covered++;
        }

        return covered * cellArea;
    }

    internal static bool[] Raster(EditableMesh mesh, Vector3 axis, int grid, out float cellArea)
    {
        var frame = Frame.FromMeshes([mesh], axis, grid);
        cellArea = frame.CellArea;
        var mask = new bool[frame.Grid * frame.Grid];
        Paint(mesh, frame, mask);
        return mask;
    }

    internal static void Paint(EditableMesh mesh, Frame frame, bool[] mask)
    {
        foreach (var (a, b, c) in Triangles(mesh))
        {
            var pa = frame.Project(a);
            var pb = frame.Project(b);
            var pc = frame.Project(c);
            var minU = MathF.Min(pa.X, MathF.Min(pb.X, pc.X));
            var maxU = MathF.Max(pa.X, MathF.Max(pb.X, pc.X));
            var minV = MathF.Min(pa.Y, MathF.Min(pb.Y, pc.Y));
            var maxV = MathF.Max(pa.Y, MathF.Max(pb.Y, pc.Y));
            var iu0 = System.Math.Clamp((int)MathF.Floor((minU - frame.MinU) / frame.Cell), 0, frame.Grid - 1);
            var iu1 = System.Math.Clamp((int)MathF.Floor((maxU - frame.MinU) / frame.Cell), 0, frame.Grid - 1);
            var iv0 = System.Math.Clamp((int)MathF.Floor((minV - frame.MinV) / frame.Cell), 0, frame.Grid - 1);
            var iv1 = System.Math.Clamp((int)MathF.Floor((maxV - frame.MinV) / frame.Cell), 0, frame.Grid - 1);
            for (var iv = iv0; iv <= iv1; iv++)
            {
                for (var iu = iu0; iu <= iu1; iu++)
                {
                    var point = new Vector2(
                        frame.MinU + (iu + 0.5f) * frame.Cell,
                        frame.MinV + (iv + 0.5f) * frame.Cell);
                    if (Contains(point, pa, pb, pc))
                        mask[iv * frame.Grid + iu] = true;
                }
            }
        }
    }

    internal static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles(EditableMesh mesh)
    {
        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            yield return (
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]]);
        }
    }

    internal static bool Contains(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
    {
        var v0 = c - a;
        var v1 = b - a;
        var v2 = point - a;
        var dot00 = Vector2.Dot(v0, v0);
        var dot01 = Vector2.Dot(v0, v1);
        var dot02 = Vector2.Dot(v0, v2);
        var dot11 = Vector2.Dot(v1, v1);
        var dot12 = Vector2.Dot(v1, v2);
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-12f)
            return false;
        var u = (dot11 * dot02 - dot01 * dot12) / denom;
        var v = (dot00 * dot12 - dot01 * dot02) / denom;
        return u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f;
    }

    internal readonly record struct Frame(
        Vector3 Axis,
        Vector3 U,
        Vector3 V,
        float MinU,
        float MinV,
        float Cell,
        float CellArea,
        int Grid)
    {
        public static Frame FromMeshes(IReadOnlyList<EditableMesh> meshes, Vector3 axis, int grid)
        {
            if (grid < 8)
                throw new ArgumentOutOfRangeException(nameof(grid), "Plan grid must be at least 8.");
            if (axis.LengthSquared() < 1e-12f)
                throw new ArgumentException("Plan axis must be non-zero.", nameof(axis));

            var n = Vector3.Normalize(axis);
            var helper = MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            var u = Vector3.Normalize(Vector3.Cross(helper, n));
            var v = Vector3.Cross(n, u);
            var minU = float.PositiveInfinity;
            var maxU = float.NegativeInfinity;
            var minV = float.PositiveInfinity;
            var maxV = float.NegativeInfinity;
            foreach (var mesh in meshes)
            {
                foreach (var vertex in mesh.Vertices)
                {
                    var pu = Vector3.Dot(vertex, u);
                    var pv = Vector3.Dot(vertex, v);
                    minU = MathF.Min(minU, pu);
                    maxU = MathF.Max(maxU, pu);
                    minV = MathF.Min(minV, pv);
                    maxV = MathF.Max(maxV, pv);
                }
            }

            if (!float.IsFinite(minU))
                throw new ArgumentException("Meshes need vertices.");

            var span = MathF.Max(maxU - minU, maxV - minV);
            var pad = MathF.Max(1e-4f, span * 0.02f);
            minU -= pad;
            minV -= pad;
            var cell = MathF.Max(maxU - minU + pad, maxV - minV + pad) / grid;
            return new Frame(n, u, v, minU, minV, cell, cell * cell, grid);
        }

        public Vector2 Project(Vector3 point) => new(Vector3.Dot(point, U), Vector3.Dot(point, V));

        public float Depth(Vector3 point) => Vector3.Dot(point, Axis);
    }
}
