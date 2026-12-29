using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Loop subdivision of indexed triangle meshes, with fixed original boundary vertices.</summary>
public static class CadMeshSubdivision
{
    /// <summary>Refine a stored mesh. Validate fit and self-intersections after changing geometry.</summary>
    public static void Subdivide(CadEntity entity, int iterations, float featureAngle = 0f)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.Kind != "mesh" || entity.MeshVertices is not { Count: > 0 } points || entity.MeshIndices is not { Count: > 0 } source)
            throw new ArgumentException("Subdivision requires a stored mesh entity.");
        if (iterations is < 0 or > 3) throw new ArgumentException("Subdivision count must be 0-3.");
        if (!float.IsFinite(featureAngle) || featureAngle < 0f || featureAngle > 180f)
            throw new ArgumentException("Feature angle must be 0-180 degrees; 0 disables crease preservation.");
        if (source.Count % 3 != 0) throw new ArgumentException("Mesh indices must be triangles.");
        var vertices = points.Select(p => p.Length == 3 && p.All(float.IsFinite)
            ? new Vector3(p[0], p[1], p[2]) : throw new ArgumentException("Mesh vertices must be finite XYZ coordinates.")).ToList();
        var indices = source.ToList();
        for (var iteration = 0; iteration < iterations; iteration++)
            (vertices, indices) = Refine(vertices, indices, featureAngle);
        entity.MeshVertices = vertices.Select(v => new[] { v.X, v.Y, v.Z }).ToList();
        entity.MeshIndices = indices;
    }

    private static (List<Vector3>, List<int>) Refine(List<Vector3> vertices, List<int> indices, float featureAngle)
    {
        var neighbors = Enumerable.Range(0, vertices.Count).Select(_ => new HashSet<int>()).ToArray();
        var edges = new Dictionary<(int, int), List<int>>();
        var edgeNormals = new Dictionary<(int, int), List<Vector3>>();
        for (var i = 0; i < indices.Count; i += 3)
        {
            var a = indices[i]; var b = indices[i + 1]; var c = indices[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= vertices.Count || b >= vertices.Count || c >= vertices.Count || a == b || b == c || c == a)
                throw new ArgumentException("Mesh contains invalid or degenerate triangle indices.");
            var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (normal.LengthSquared() < 1e-18f) throw new ArgumentException("Mesh has a degenerate triangle.");
            normal = Vector3.Normalize(normal);
            AddEdge(a, b, c, normal); AddEdge(b, c, a, normal); AddEdge(c, a, b, normal);
        }
        if (edges.Values.Any(v => v.Count > 2)) throw new ArgumentException("Mesh contains a non-manifold edge.");
        var boundary = new bool[vertices.Count];
        var creaseNeighbors = Enumerable.Range(0, vertices.Count).Select(_ => new List<int>()).ToArray();
        foreach (var (edge, opposite) in edges)
        {
            if (opposite.Count == 1) { boundary[edge.Item1] = true; boundary[edge.Item2] = true; }
            else if (IsSharp(edgeNormals[edge], featureAngle))
            { creaseNeighbors[edge.Item1].Add(edge.Item2); creaseNeighbors[edge.Item2].Add(edge.Item1); }
        }
        var next = new List<Vector3>(vertices);
        for (var i = 0; i < vertices.Count; i++)
        {
            var n = neighbors[i].Count;
            if (boundary[i] || n == 0) continue;
            if (creaseNeighbors[i].Count > 0)
            {
                if (creaseNeighbors[i].Count == 2)
                    next[i] = 0.75f * vertices[i] + 0.125f * (vertices[creaseNeighbors[i][0]] + vertices[creaseNeighbors[i][1]]);
                continue;
            }
            var beta = n == 3 ? 3f / 16f : 3f / (8f * n);
            var sum = Vector3.Zero;
            foreach (var neighbor in neighbors[i]) sum += vertices[neighbor];
            next[i] = (1f - n * beta) * vertices[i] + beta * sum;
        }
        var midpoints = new Dictionary<(int, int), int>();
        foreach (var (edge, opposite) in edges)
        {
            var (a, b) = edge;
            var p = opposite.Count == 2 && !IsSharp(edgeNormals[edge], featureAngle)
                ? 0.375f * (vertices[a] + vertices[b]) + 0.125f * (vertices[opposite[0]] + vertices[opposite[1]])
                : 0.5f * (vertices[a] + vertices[b]);
            midpoints.Add(edge, next.Count); next.Add(p);
        }
        var triangles = new List<int>(indices.Count * 4);
        for (var i = 0; i < indices.Count; i += 3)
        {
            var a = indices[i]; var b = indices[i + 1]; var c = indices[i + 2];
            var ab = midpoints[Key(a, b)]; var bc = midpoints[Key(b, c)]; var ca = midpoints[Key(c, a)];
            triangles.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
        }
        return (next, triangles);

        void AddEdge(int a, int b, int opposite, Vector3 normal)
        {
            neighbors[a].Add(b); neighbors[b].Add(a);
            var key = Key(a, b);
            if (!edges.TryGetValue(key, out var list)) edges.Add(key, list = []);
            list.Add(opposite);
            if (!edgeNormals.TryGetValue(key, out var faces)) edgeNormals.Add(key, faces = []);
            faces.Add(normal);
        }
    }

    private static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

    internal static bool IsSharp(IReadOnlyList<Vector3> normals, float angle) =>
        angle > 0f && normals.Count == 2 && Vector3.Dot(normals[0], normals[1]) <= MathF.Cos(angle * MathF.PI / 180f);
}
