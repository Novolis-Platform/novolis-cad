using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Loads and saves the layers catalog sidecar next to a CAD document.</summary>
public static class CadLayersSidecar
{
    public static void BindFromFile(CadDocument document, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        var path = ExistingPath(document, cadPath);
        if (path is null)
            return;

        var catalog = JsonSerializer.Deserialize<CadLayersDocument>(File.ReadAllText(path), CadJson.Options);
        if (catalog is null)
            return;

        document.LayersDocument ??= Path.GetFileName(path);
        foreach (var layer in catalog.Layers)
            Merge(document, layer);
    }

    public static void Save(CadDocument document, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        var existing = ExistingPath(document, cadPath);
        if (existing is null && string.IsNullOrWhiteSpace(document.LayersDocument))
            return;

        var path = existing ?? ResolvePath(document, cadPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var catalog = ReadOrCreate(path, document);
        catalog.ModifiedAt = DateTime.UtcNow.ToString("O");
        catalog.CreatedAt ??= catalog.ModifiedAt;
        catalog.Layers = document.Layers.Select(ToCatalog).ToList();
        File.WriteAllText(path, JsonSerializer.Serialize(catalog, CadJson.Options));
        document.LayersDocument ??= Path.GetFileName(path);
    }

    private static void Merge(CadDocument document, CadCatalogLayer catalog)
    {
        var current = document.Layers.FirstOrDefault(layer => layer.Id == catalog.Id)
            ?? document.Layers.FirstOrDefault(layer =>
                string.Equals(layer.Name, catalog.Name, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            document.Layers.Add(new CadLayer
            {
                Id = catalog.Id,
                Name = catalog.Name,
                Color = catalog.DefaultColor,
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(current.Name))
            current.Name = catalog.Name;
        current.Color ??= catalog.DefaultColor;
    }

    private static CadLayersDocument ReadOrCreate(string path, CadDocument document)
    {
        if (File.Exists(path))
        {
            return JsonSerializer.Deserialize<CadLayersDocument>(File.ReadAllText(path), CadJson.Options)
                ?? new CadLayersDocument { Name = document.Name };
        }

        return new CadLayersDocument { Name = document.Name };
    }

    private static CadCatalogLayer ToCatalog(CadLayer layer) => new()
    {
        Id = layer.Id,
        Name = layer.Name,
        DefaultColor = layer.Color,
    };

    private static string ResolvePath(CadDocument document, string cadPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cadPath)) ?? ".";
        var named = document.LayersDocument;
        if (!string.IsNullOrWhiteSpace(named))
            return Path.IsPathRooted(named) ? named : Path.Combine(directory, named);
        return Path.Combine(directory, Path.GetFileNameWithoutExtension(cadPath) + ".cadlayers.json");
    }

    private static string? ExistingPath(CadDocument document, string cadPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cadPath)) ?? ".";
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(document.LayersDocument))
        {
            candidates.Add(Path.IsPathRooted(document.LayersDocument)
                ? document.LayersDocument
                : Path.Combine(directory, document.LayersDocument));
        }

        candidates.Add(Path.Combine(directory, Path.GetFileNameWithoutExtension(cadPath) + ".cadlayers.json"));
        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }
}
