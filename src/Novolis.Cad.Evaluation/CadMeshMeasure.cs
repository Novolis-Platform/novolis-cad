using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>Volume, area, and centroid from a triangle mesh.</summary>
public static class CadMeshMeasure
{
    public static float Volume(EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        double volume = 0;
        foreach (var (a, b, c) in Triangles(mesh))
            volume += Vector3.Dot(a, Vector3.Cross(b, c));
        return (float)System.Math.Abs(volume / 6.0);
    }

    public static float SignedVolume(EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        double volume = 0;
        foreach (var (a, b, c) in Triangles(mesh))
            volume += Vector3.Dot(a, Vector3.Cross(b, c));
        return (float)(volume / 6.0);
    }

    public static float Area(EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        double area = 0;
        foreach (var (a, b, c) in Triangles(mesh))
            area += Vector3.Cross(b - a, c - a).Length() * 0.5;
        return (float)area;
    }

    public static Vector3 Centroid(EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        double volume = 0;
        var moment = Vector3.Zero;
        foreach (var (a, b, c) in Triangles(mesh))
        {
            var tet = Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
            volume += tet;
            moment += (a + b + c) * (float)(tet / 4.0);
        }

        if (System.Math.Abs(volume) < 1e-12)
            return mesh.VertexCount == 0 ? Vector3.Zero : Average(mesh);
        return moment / (float)volume;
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

    private static Vector3 Average(EditableMesh mesh)
    {
        var sum = Vector3.Zero;
        foreach (var vertex in mesh.Vertices)
            sum += vertex;
        return sum / mesh.VertexCount;
    }
}
