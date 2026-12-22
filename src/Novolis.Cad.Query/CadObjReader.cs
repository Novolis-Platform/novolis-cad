using System.Globalization;
using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Reads Wavefront OBJ triangle meshes. Polygons are fan-triangulated.</summary>
public static class CadObjReader
{
    public static IReadOnlyList<CadNamedMesh> Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return ReadText(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));
    }

    public static IReadOnlyList<CadNamedMesh> ReadText(string text, string fallbackName)
    {
        ArgumentNullException.ThrowIfNull(text);
        var positions = new List<Vector3>();
        var groups = new List<(string Name, CadMeshWeld Weld)>();
        var current = StartGroup(groups, fallbackName);

        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                continue;

            switch (parts[0])
            {
                case "o":
                case "g":
                    current = StartGroup(groups, parts.Length > 1 ? parts[1] : fallbackName);
                    break;
                case "v" when parts.Length >= 4:
                    positions.Add(new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3])));
                    break;
                case "f" when parts.Length >= 4:
                    AddFace(current, positions, parts);
                    break;
            }
        }

        var meshes = groups
            .Where(group => group.Weld.TriangleCount > 0)
            .Select(group => group.Weld.Finish(group.Name))
            .ToArray();
        if (meshes.Length == 0)
            throw new InvalidOperationException("OBJ file has no triangles.");
        return meshes;
    }

    private static CadMeshWeld StartGroup(List<(string Name, CadMeshWeld Weld)> groups, string name)
    {
        if (groups.Count > 0 && groups[^1].Weld.TriangleCount == 0)
        {
            groups[^1] = (Sanitize(name), groups[^1].Weld);
            return groups[^1].Weld;
        }

        var weld = new CadMeshWeld();
        groups.Add((Sanitize(name), weld));
        return weld;
    }

    private static void AddFace(CadMeshWeld weld, List<Vector3> positions, string[] parts)
    {
        var corners = new Vector3[parts.Length - 1];
        for (var i = 1; i < parts.Length; i++)
            corners[i - 1] = positions[IndexOf(parts[i], positions.Count)];

        for (var i = 1; i + 1 < corners.Length; i++)
            weld.Add(corners[0], corners[i], corners[i + 1]);
    }

    private static int IndexOf(string token, int count)
    {
        var slash = token.IndexOf('/');
        var text = slash < 0 ? token : token[..slash];
        var index = int.Parse(text, CultureInfo.InvariantCulture);
        if (index < 0)
            index = count + index + 1;
        if (index < 1 || index > count)
            throw new InvalidOperationException($"OBJ face index {token} is outside the vertex list.");
        return index - 1;
    }

    private static float Parse(string text) =>
        float.Parse(text, CultureInfo.InvariantCulture);

    private static string Sanitize(string name) =>
        string.IsNullOrWhiteSpace(name) ? "mesh" : name.Trim();
}
