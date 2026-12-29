using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Atlas;

public static class CadAtlasJson
{
    public static CadAtlasDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var atlas = JsonSerializer.Deserialize<CadAtlasDocument>(File.ReadAllBytes(path), CadJson.Options)
            ?? throw new InvalidDataException(path);
        Require(atlas);
        return atlas;
    }

    public static void Save(CadAtlasDocument atlas, string path)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Require(atlas);
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(atlas, CadJson.Options));
    }

    public static void Require(CadAtlasDocument atlas)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        if (!string.Equals(atlas.Format, "novolis.cad.atlas", StringComparison.Ordinal))
            throw new InvalidOperationException("Expected format=novolis.cad.atlas.");
        if (atlas.SchemaVersion != 1)
            throw new InvalidOperationException("Unsupported atlas schemaVersion.");
        if (string.IsNullOrWhiteSpace(atlas.Name))
            throw new InvalidOperationException("atlas.name is required.");
        if (string.IsNullOrWhiteSpace(atlas.Document))
            throw new InvalidOperationException("atlas.document is required.");
    }
}
