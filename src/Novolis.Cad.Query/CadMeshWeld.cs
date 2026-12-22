using System.Numerics;

namespace Novolis.Cad.Query;

internal sealed class CadMeshWeld
{
    private readonly Dictionary<(int X, int Y, int Z), int> _index = new();
    private readonly List<Vector3> _vertices = [];
    private readonly List<int> _indices = [];

    public int TriangleCount => _indices.Count / 3;

    public IReadOnlyList<Vector3> Vertices => _vertices;

    public IReadOnlyList<int> Indices => _indices;

    public void Add(Vector3 a, Vector3 b, Vector3 c)
    {
        _indices.Add(Id(a));
        _indices.Add(Id(b));
        _indices.Add(Id(c));
    }

    public CadNamedMesh Finish(string name) => new(name, _vertices, _indices);

    private int Id(Vector3 point)
    {
        var key = (
            (int)MathF.Round(point.X * 100000f),
            (int)MathF.Round(point.Y * 100000f),
            (int)MathF.Round(point.Z * 100000f));
        if (_index.TryGetValue(key, out var existing))
            return existing;
        var id = _vertices.Count;
        _index[key] = id;
        _vertices.Add(point);
        return id;
    }
}
