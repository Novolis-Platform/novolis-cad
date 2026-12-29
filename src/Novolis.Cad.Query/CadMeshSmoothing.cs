using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Topology-preserving Taubin smoothing for stored, indexed mesh entities.</summary>
public static class CadMeshSmoothing
{
    /// <summary>Smooth a mesh in place, keeping boundary vertices fixed. This does not prove clearance or prevent self-intersection.</summary>
    public static void Smooth(CadEntity entity, int iterations, float strength, float featureAngle = 0f)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.Kind != "mesh" || entity.MeshVertices is not { Count: > 0 } vertices || entity.MeshIndices is not { Count: > 0 } indices)
            throw new ArgumentException("Smoothing requires a stored mesh entity.");
        if (iterations is < 1 or > 100 || !float.IsFinite(strength) || strength <= 0f || strength > 0.5f)
            throw new ArgumentException("Iterations must be 1-100 and strength must be greater than zero and at most 0.5.");
        if (!float.IsFinite(featureAngle) || featureAngle < 0f || featureAngle > 180f)
            throw new ArgumentException("Feature angle must be 0-180 degrees; 0 disables crease preservation.");
        if (indices.Count % 3 != 0)
            throw new ArgumentException("Mesh indices must be triangles.");

        var original = vertices.Select(v => v.Length == 3 && v.All(float.IsFinite)
            ? new Vector3(v[0], v[1], v[2]) : throw new ArgumentException("Mesh vertices must be finite XYZ coordinates.")).ToArray();
        var neighbors = Enumerable.Range(0, original.Length).Select(_ => new HashSet<int>()).ToArray();
        var edges = new Dictionary<(int, int), List<Vector3>>();
        for (var i = 0; i < indices.Count; i += 3)
        {
            var a = indices[i]; var b = indices[i + 1]; var c = indices[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= original.Length || b >= original.Length || c >= original.Length || a == b || b == c || c == a)
                throw new ArgumentException("Mesh contains invalid or degenerate triangle indices.");
            var normal = Vector3.Cross(original[b] - original[a], original[c] - original[a]);
            if (normal.LengthSquared() < 1e-18f) throw new ArgumentException("Mesh has a degenerate triangle.");
            normal = Vector3.Normalize(normal);
            AddEdge(a, b, normal); AddEdge(b, c, normal); AddEdge(c, a, normal);
        }
        if (edges.Values.Any(faces => faces.Count > 2))
            throw new ArgumentException("Mesh contains a non-manifold edge.");
        var fixedVertices = new bool[original.Length];
        foreach (var (edge, faces) in edges)
            if (faces.Count == 1 || CadMeshSubdivision.IsSharp(faces, featureAngle))
            { fixedVertices[edge.Item1] = true; fixedVertices[edge.Item2] = true; }

        var current = original;
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            current = Pass(current, strength);
            current = Pass(current, -strength / (1f - 0.1f * strength));
        }
        for (var i = 0; i < indices.Count; i += 3)
        {
            var a = indices[i]; var b = indices[i + 1]; var c = indices[i + 2];
            var before = Vector3.Cross(original[b] - original[a], original[c] - original[a]);
            var after = Vector3.Cross(current[b] - current[a], current[c] - current[a]);
            if (before.LengthSquared() < 1e-18f || after.LengthSquared() < 1e-18f || Vector3.Dot(before, after) <= 0f)
                throw new InvalidOperationException("Smoothing would degenerate or reverse a face; the mesh was not changed.");
        }
        entity.MeshVertices = current.Select(v => new[] { v.X, v.Y, v.Z }).ToList();
        return;

        void AddEdge(int a, int b, Vector3 normal)
        {
            neighbors[a].Add(b); neighbors[b].Add(a);
            var key = a < b ? (a, b) : (b, a);
            if (!edges.TryGetValue(key, out var faces)) edges.Add(key, faces = []);
            faces.Add(normal);
        }

        Vector3[] Pass(Vector3[] input, float amount)
        {
            var result = (Vector3[])input.Clone();
            for (var i = 0; i < input.Length; i++)
            {
                if (fixedVertices[i] || neighbors[i].Count == 0) continue;
                var average = Vector3.Zero;
                foreach (var n in neighbors[i]) average += input[n];
                result[i] += amount * (average / neighbors[i].Count - input[i]);
            }
            return result;
        }
    }
}
