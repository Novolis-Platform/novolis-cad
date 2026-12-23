using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Shape-catalog materials bound to a loaded CAD document.</summary>
public sealed class CadMaterialLibrary
{
    private static readonly ConditionalWeakTable<CadDocument, CadMaterialLibrary> Bound = new();

    private readonly Dictionary<Guid, CadCatalogShape> _shapes = [];
    private readonly Dictionary<string, CadCatalogShape> _byName = new(StringComparer.OrdinalIgnoreCase);

    public CadShapesDocument? Shapes { get; }

    private CadMaterialLibrary(CadShapesDocument? shapes)
    {
        Shapes = shapes;
        if (shapes is null)
            return;
        foreach (var shape in shapes.Shapes)
        {
            _shapes[shape.Id] = shape;
            if (!string.IsNullOrWhiteSpace(shape.Name))
                _byName[shape.Name] = shape;
            var preset = shape.Extensions?.Material?.Preset;
            if (!string.IsNullOrWhiteSpace(preset))
                _byName[preset] = shape;
        }
    }

    public static CadMaterialLibrary Bind(CadDocument document, CadShapesDocument? shapes)
    {
        ArgumentNullException.ThrowIfNull(document);
        var library = new CadMaterialLibrary(shapes);
        Bound.AddOrUpdate(document, library);
        return library;
    }

    public static CadMaterialLibrary BindFromFile(CadDocument document, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        return Bind(document, LoadSidecar(document, cadPath));
    }

    public static CadMaterialLibrary For(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Bound.TryGetValue(document, out var library) ? library : Bind(document, null);
    }

    public static CadShapesDocument? LoadSidecar(CadDocument document, string cadPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cadPath)) ?? ".";
        var named = document.ShapesDocument;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(named))
            candidates.Add(Path.IsPathRooted(named) ? named : Path.Combine(directory, named));
        var stem = Path.GetFileNameWithoutExtension(cadPath);
        candidates.Add(Path.Combine(directory, stem + ".cadshapejson"));
        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
                continue;
            return JsonSerializer.Deserialize<CadShapesDocument>(File.ReadAllText(path), CadJson.Options);
        }

        return null;
    }

    public CadResolvedMaterial Resolve(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        CadCatalogShape? shape = null;
        if (entity.ShapeId is Guid id)
            _shapes.TryGetValue(id, out shape);
        if (shape is null && !string.IsNullOrWhiteSpace(entity.Material))
            _byName.TryGetValue(entity.Material, out shape);

        var material = shape?.Extensions?.Material;
        var albedo = AlbedoOf(entity, material, shape);
        var name = material?.Preset
            ?? shape?.Name
            ?? (string.IsNullOrWhiteSpace(entity.Material) ? "unspecified" : entity.Material!);
        var density = material?.Density ?? 0f;
        if (density <= 0f)
            CadMaterials.TryDensity(name, out density);
        if (density <= 0f)
            CadMaterials.TryDensity(entity.Material, out density);

        return new CadResolvedMaterial
        {
            Name = name,
            Albedo = albedo,
            Roughness = material?.Roughness ?? 0.48f,
            Metalness = material?.Metalness ?? 0.05f,
            Density = density,
            Emission = material?.Emission ?? 0f,
            Coat = material?.Coat ?? 0f,
            Sheen = material?.Sheen ?? 0f,
            GrainMm = material?.GrainMm ?? 0f,
            ReliefMm = material?.ReliefMm ?? 0f,
            Surface = material?.Surface ?? material?.Preset ?? shape?.Name,
        };
    }

    private static float[] AlbedoOf(CadEntity entity, CadMaterialExtension? material, CadCatalogShape? shape)
    {
        if (material?.Albedo is { Length: >= 3 } catalog)
            return [catalog[0], catalog[1], catalog[2]];
        if (shape?.Extensions?.Appearance?.Fill?.Color is { Length: >= 3 } fill)
            return [fill[0], fill[1], fill[2]];
        if (entity.Color is { Length: >= 3 } color)
            return [color[0], color[1], color[2]];
        return [0.64f, 0.72f, 0.75f];
    }
}
