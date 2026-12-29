using System.Numerics;

namespace Novolis.Cad.Raylib;

/// <summary>Angle-weighted corner normals for a mesh with preserved sharp edges.</summary>
public static class CadSmoothNormals
{
    /// <summary>Compute one normal per triangle corner, without changing the mesh.</summary>
    public static Vector3[] Calculate(Vector3[] vertices, int[] indices, float creaseDegrees)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        if (indices.Length % 3 != 0 || !float.IsFinite(creaseDegrees) || creaseDegrees is < 0 or > 180)
            throw new ArgumentException("Expected triangle indices and a crease angle between 0 and 180 degrees.");
        var faces = new Vector3[indices.Length / 3];
        var corners = Enumerable.Range(0, vertices.Length).Select(_ => new List<int>()).ToArray();
        var weights = new float[indices.Length];
        for (var i = 0; i < indices.Length; i += 3)
        {
            for (var k = 0; k < 3; k++)
                if (indices[i + k] < 0 || indices[i + k] >= vertices.Length)
                    throw new ArgumentException("Triangle index is outside the vertex array.");
            var a = vertices[indices[i]]; var b = vertices[indices[i + 1]]; var c = vertices[indices[i + 2]];
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() < 1e-18f) continue;
            faces[i / 3] = Vector3.Normalize(cross);
            for (var k = 0; k < 3; k++)
            {
                var point = vertices[indices[i + k]];
                var u = Vector3.Normalize(vertices[indices[i + (k + 1) % 3]] - point);
                var v = Vector3.Normalize(vertices[indices[i + (k + 2) % 3]] - point);
                weights[i + k] = MathF.Acos(System.Math.Clamp(Vector3.Dot(u, v), -1f, 1f));
                corners[indices[i + k]].Add(i + k);
            }
        }
        var limit = MathF.Cos(creaseDegrees * MathF.PI / 180f);
        var result = new Vector3[indices.Length];
        for (var i = 0; i < result.Length; i++)
        {
            var normal = faces[i / 3];
            if (normal == Vector3.Zero) continue;
            var sum = Vector3.Zero;
            foreach (var adjacent in corners[indices[i]])
            {
                var candidate = faces[adjacent / 3];
                if (Vector3.Dot(normal, candidate) >= limit)
                    sum += candidate * weights[adjacent];
            }
            result[i] = sum.LengthSquared() < 1e-18f ? normal : Vector3.Normalize(sum);
        }
        return result;
    }
}
