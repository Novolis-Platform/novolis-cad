using System.Globalization;
using System.Numerics;
using System.Text;

namespace Novolis.Cad.Query;

/// <summary>ASCII or binary STL reader that welds coincident vertices.</summary>
public static class CadStlReader
{
    public static (List<Vector3> Vertices, List<int> Indices) Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var bytes = File.ReadAllBytes(path);
        return LooksBinary(bytes) ? ReadBinary(bytes) : ReadAscii(Encoding.ASCII.GetString(bytes));
    }

    private static bool LooksBinary(byte[] bytes)
    {
        if (bytes.Length < 84)
            return false;
        var triangles = BitConverter.ToUInt32(bytes, 80);
        var expected = 84L + triangles * 50L;
        if (expected == bytes.Length)
            return true;
        var text = Encoding.ASCII.GetString(bytes, 0, System.Math.Min(bytes.Length, 80));
        return !text.Contains("solid", StringComparison.OrdinalIgnoreCase);
    }

    private static (List<Vector3> Vertices, List<int> Indices) ReadBinary(byte[] bytes)
    {
        var count = BitConverter.ToUInt32(bytes, 80);
        var weld = new Weld();
        var offset = 84;
        for (var i = 0; i < count; i++)
        {
            offset += 12;
            var a = ReadVec(bytes, ref offset);
            var b = ReadVec(bytes, ref offset);
            var c = ReadVec(bytes, ref offset);
            offset += 2;
            weld.Add(a, b, c);
        }

        return weld.Finish();
    }

    private static (List<Vector3> Vertices, List<int> Indices) ReadAscii(string text)
    {
        var weld = new Weld();
        var corners = new Vector3[3];
        var filled = 0;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("vertex", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4)
                throw new InvalidOperationException("STL vertex needs three coordinates.");
            corners[filled++] = new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3]));
            if (filled < 3)
                continue;
            weld.Add(corners[0], corners[1], corners[2]);
            filled = 0;
        }

        if (weld.TriangleCount == 0)
            throw new InvalidOperationException("STL file has no triangles.");
        return weld.Finish();
    }

    private static Vector3 ReadVec(byte[] bytes, ref int offset)
    {
        var x = BitConverter.ToSingle(bytes, offset);
        var y = BitConverter.ToSingle(bytes, offset + 4);
        var z = BitConverter.ToSingle(bytes, offset + 8);
        offset += 12;
        return new Vector3(x, y, z);
    }

    private static float Parse(string text) =>
        float.Parse(text, CultureInfo.InvariantCulture);

    private sealed class Weld
    {
        private readonly Dictionary<(int X, int Y, int Z), int> _index = new();
        private readonly List<Vector3> _vertices = [];
        private readonly List<int> _indices = [];

        public int TriangleCount => _indices.Count / 3;

        public void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            _indices.Add(Id(a));
            _indices.Add(Id(b));
            _indices.Add(Id(c));
        }

        public (List<Vector3> Vertices, List<int> Indices) Finish() => (_vertices, _indices);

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
}
