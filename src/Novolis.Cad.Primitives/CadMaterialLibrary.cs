using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Shape-catalog materials bound to a loaded CAD document.</summary>
public sealed class CadMaterialLibrary
{
    private static readonly ConditionalWeakTable<CadDocument, CadMaterialLibrary> Bound = new();

    private readonly Dictionary<Guid, CadCatalogShape> _shapes = [];
    private readonly Dictionary<string, CadCatalogShape> _byName = new(StringComparer.OrdinalIgnoreCase);

    public CadShapesDocument Shapes { get; }

    public string? SidecarPath { get; set; }

    public string? DocumentDirectory =>
        string.IsNullOrWhiteSpace(SidecarPath) ? null : Path.GetDirectoryName(SidecarPath);

    public bool Dirty { get; private set; }

    public void MarkDirty() => Dirty = true;

    private CadMaterialLibrary(CadShapesDocument? shapes)
    {
        Shapes = shapes ?? new CadShapesDocument();
        foreach (var shape in Shapes.Shapes)
            Index(shape);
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
        var library = Bind(document, LoadSidecar(document, cadPath));
        library.SidecarPath = ResolveSidecarPath(document, cadPath);
        return library;
    }

    public static CadMaterialLibrary For(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Bound.TryGetValue(document, out var library) ? library : Bind(document, null);
    }

    public static CadShapesDocument? LoadSidecar(CadDocument document, string cadPath)
    {
        var path = ExistingSidecarPath(document, cadPath);
        return path is null
            ? null
            : JsonSerializer.Deserialize<CadShapesDocument>(File.ReadAllText(path), CadJson.Options);
    }

    public static void SaveSidecar(CadDocument document, string cadPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        var library = For(document);
        var named = !string.IsNullOrWhiteSpace(document.ShapesDocument);
        if (!library.Dirty && library.Shapes.Shapes.Count == 0 && !named)
            return;

        var path = library.SidecarPath ?? ResolveSidecarPath(document, cadPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!string.IsNullOrWhiteSpace(document.Name))
            library.Shapes.Name = document.Name;
        library.Shapes.BaseDocument = Path.GetFileName(cadPath);
        library.Shapes.ModifiedAt = DateTime.UtcNow.ToString("O");
        library.Shapes.CreatedAt ??= library.Shapes.ModifiedAt;
        File.WriteAllText(path, JsonSerializer.Serialize(library.Shapes, CadJson.Options));
        library.SidecarPath = path;
        document.ShapesDocument ??= Path.GetFileName(path);
        library.Dirty = false;
    }

    public IReadOnlyList<string> Names()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var preset in CadMaterialPresets.Names)
            names.Add(preset);
        foreach (var coating in CadCoatingPresets.Names)
            names.Add(coating);
        foreach (var coating in Shapes.Coatings)
        {
            if (!string.IsNullOrWhiteSpace(coating.Name))
                names.Add(coating.Name);
        }
        foreach (var shape in Shapes.Shapes)
        {
            if (!string.IsNullOrWhiteSpace(shape.Name))
                names.Add(shape.Name);
            var preset = shape.Extensions?.Material?.Preset;
            if (!string.IsNullOrWhiteSpace(preset))
                names.Add(preset);
        }

        return names.ToArray();
    }

    public bool IsCoating(string? name)
    {
        if (CadCoatingPresets.IsCoating(name))
            return true;
        return TryGetCatalogCoating(name, out _);
    }

    public bool TryGetCoating(string? name, out CadCoatingPreset coating)
    {
        if (CadCoatingPresets.TryGet(name, out coating))
            return true;
        if (TryGetCatalogCoating(name, out var catalog))
        {
            coating = FromCatalog(catalog);
            return true;
        }

        coating = null!;
        return false;
    }

    public CadCatalogCoating EnsureCoating(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        if (TryGetCatalogCoating(name, out var existing))
            return existing;
        if (CadCoatingPresets.TryGet(name, out var preset))
        {
            var created = new CadCatalogCoating
            {
                Name = preset.Name,
                Albedo = [preset.Albedo[0], preset.Albedo[1], preset.Albedo[2]],
                Roughness = preset.Roughness,
                Metalness = preset.Metalness,
                Coat = preset.Coat,
                Sheen = preset.Sheen,
                Transmission = preset.Transmission,
                Ior = preset.Ior,
                Alpha = preset.Alpha,
                Anisotropy = preset.Anisotropy,
                Surface = preset.Surface ?? preset.Name,
            };
            Shapes.Coatings.Add(created);
            Dirty = true;
            return created;
        }

        var coating = new CadCatalogCoating { Name = name };
        Shapes.Coatings.Add(coating);
        Dirty = true;
        return coating;
    }

    public CadCatalogShape Ensure(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_byName.TryGetValue(name.Trim(), out var existing))
            return existing;

        var shape = CadMaterialPresets.TryGet(name, out var preset)
            ? CadMaterialPresets.ToShape(preset)
            : CadCoatingPresets.TryGet(name, out var coating)
            ? CoatingShape(coating)
            : new CadCatalogShape
            {
                Name = name.Trim(),
                Extensions = new CadShapeExtensions
                {
                    Material = new CadMaterialExtension
                    {
                        Preset = name.Trim(),
                        Albedo = [0.64f, 0.72f, 0.75f],
                        Roughness = 0.48f,
                        Metalness = 0.05f,
                        Surface = name.Trim(),
                    },
                },
            };
        Shapes.Shapes.Add(shape);
        Index(shape);
        Dirty = true;
        return shape;
    }

    public CadResolvedMaterial Resolve(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var coatingName = entity.Coating;
        var stockName = entity.Material;
        if (string.IsNullOrWhiteSpace(coatingName) && IsCoating(stockName))
        {
            coatingName = stockName;
            stockName = null;
        }

        CadCatalogShape? shape = null;
        if (entity.ShapeId is Guid id)
            _shapes.TryGetValue(id, out shape);
        if (shape is not null && IsCoating(shape.Extensions?.Material?.Preset ?? shape.Name))
            shape = null;
        if (shape is null && !string.IsNullOrWhiteSpace(stockName))
            _byName.TryGetValue(stockName, out shape);

        CadMaterialPreset? preset = null;

        if (shape is null)
            CadMaterialPresets.TryGet(stockName, out preset!);
        else
            CadMaterialPresets.TryGet(shape.Extensions?.Material?.Preset ?? shape.Name, out preset!);

        var material = shape?.Extensions?.Material;
        var albedo = AlbedoOf(entity, material, shape, preset);
        var name = material?.Preset
            ?? shape?.Name
            ?? preset?.Name
            ?? (string.IsNullOrWhiteSpace(stockName) ? "unspecified" : stockName!);
        var density = material?.Density ?? preset?.Density ?? 0f;
        if (density <= 0f)
            CadMaterials.TryDensity(name, out density);
        if (density <= 0f)
            CadMaterials.TryDensity(stockName, out density);
        if (TryProperty(entity, "density", out var storedDensity) && storedDensity > 0f)
            density = storedDensity;

        var resolved = new CadResolvedMaterial
        {
            Name = name,
            Albedo = albedo,
            Roughness = PropertyOr(entity, "roughness", material?.Roughness ?? preset?.Roughness ?? 0.48f),
            Metalness = PropertyOr(entity, "metalness", material?.Metalness ?? preset?.Metalness ?? 0.05f),
            Density = density,
            Emission = PropertyOr(entity, "emission", material?.Emission ?? preset?.Emission ?? 0f),
            Coat = PropertyOr(entity, "coat", material?.Coat ?? preset?.Coat ?? 0f),
            Sheen = PropertyOr(entity, "sheen", material?.Sheen ?? preset?.Sheen ?? 0f),
            GrainMm = PropertyOr(entity, "grainMm", material?.GrainMm ?? preset?.GrainMm ?? 0f),
            ReliefMm = PropertyOr(entity, "reliefMm", material?.ReliefMm ?? preset?.ReliefMm ?? 0f),
            Transmission = PropertyOr(entity, "transmission", material?.Transmission ?? preset?.Transmission ?? 0f),
            Ior = PropertyOr(entity, "ior", material?.Ior ?? preset?.Ior ?? 1.5f),
            Alpha = PropertyOr(entity, "alpha", material?.Alpha ?? preset?.Alpha ?? 1f),
            Anisotropy = PropertyOr(entity, "anisotropy", material?.Anisotropy ?? preset?.Anisotropy ?? 0f),
            Surface = material?.Surface ?? material?.Preset ?? preset?.Surface ?? shape?.Name,
        };
        var finished = TryGetCoating(coatingName, out var coating)
            ? ApplyCoating(resolved, coating)
            : resolved;
        return CadLookAdapter.AttachRecipeIds(finished, stockName, coatingName);
    }

    public static void ClearFinishOverrides(CadEntity entity)
    {
        if (entity.Properties is null)
            return;
        foreach (var key in FinishKeys)
            entity.Properties.Remove(key);
        if (entity.Properties.Count == 0)
            entity.Properties = null;
    }

    public static void SetFinishOverride(CadEntity entity, string key, float value)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.Properties ??= new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        entity.Properties[key] = JsonSerializer.SerializeToElement(value);
    }

    private static readonly string[] FinishKeys =
        ["roughness", "metalness", "coat", "sheen", "emission", "grainMm", "reliefMm", "density",
         "transmission", "ior", "alpha", "anisotropy", "albedoR", "albedoG", "albedoB"];

    private static CadResolvedMaterial ApplyCoating(CadResolvedMaterial stock, CadCoatingPreset coating) =>
        new()
        {
            Name = stock.Name,
            Albedo = [coating.Albedo[0], coating.Albedo[1], coating.Albedo[2]],
            Roughness = coating.Roughness,
            Metalness = coating.Metalness,
            Density = stock.Density,
            Emission = stock.Emission,
            Coat = coating.Coat,
            Sheen = coating.Sheen,
            GrainMm = 0f,
            ReliefMm = 0f,
            Transmission = coating.Transmission,
            Ior = coating.Ior,
            Alpha = coating.Alpha,
            Anisotropy = coating.Anisotropy,
            Surface = coating.Surface ?? coating.Name,
            RecipeId = stock.RecipeId,
            CoatingRecipeId = CadLookAdapter.CoatingRecipeId(coating.Name),
        };

    private bool TryGetCatalogCoating(string? name, out CadCatalogCoating coating)
    {
        coating = null!;
        if (string.IsNullOrWhiteSpace(name))
            return false;
        foreach (var item in Shapes.Coatings)
        {
            if (string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                coating = item;
                return true;
            }
        }

        return false;
    }

    private static CadCoatingPreset FromCatalog(CadCatalogCoating coating)
    {
        var albedo = coating.Albedo is { Length: >= 3 } stored
            ? stored
            : [0.64f, 0.72f, 0.75f];
        return new CadCoatingPreset(
            coating.Name ?? "coating",
            [albedo[0], albedo[1], albedo[2]],
            coating.Roughness,
            coating.Metalness,
            Coat: coating.Coat,
            Sheen: coating.Sheen,
            Surface: coating.Surface ?? coating.Name,
            Transmission: coating.Transmission,
            Ior: coating.Ior,
            Alpha: coating.Alpha,
            Anisotropy: coating.Anisotropy);
    }

    private static CadCatalogShape CoatingShape(CadCoatingPreset coating) =>
        new()
        {
            Name = coating.Name,
            Extensions = new CadShapeExtensions
            {
                Appearance = new CadAppearanceExtension
                {
                    Fill = new CadFill { Enabled = true, Color = [coating.Albedo[0], coating.Albedo[1], coating.Albedo[2]] },
                },
                Material = new CadMaterialExtension
                {
                    Preset = coating.Name,
                    Albedo = [coating.Albedo[0], coating.Albedo[1], coating.Albedo[2]],
                    Roughness = coating.Roughness,
                    Metalness = coating.Metalness,
                    Coat = coating.Coat,
                    Sheen = coating.Sheen,
                    Transmission = coating.Transmission,
                    Ior = coating.Ior,
                    Alpha = coating.Alpha,
                    Anisotropy = coating.Anisotropy,
                    Surface = coating.Surface ?? coating.Name,
                },
            },
        };

    private void Index(CadCatalogShape shape)
    {
        _shapes[shape.Id] = shape;
        if (!string.IsNullOrWhiteSpace(shape.Name))
            _byName[shape.Name] = shape;
        var preset = shape.Extensions?.Material?.Preset;
        if (!string.IsNullOrWhiteSpace(preset))
            _byName[preset] = shape;
    }

    private static float[] AlbedoOf(
        CadEntity entity,
        CadMaterialExtension? material,
        CadCatalogShape? shape,
        CadMaterialPreset? preset)
    {
        if (TryProperty(entity, "albedoR", out var red)
            && TryProperty(entity, "albedoG", out var green)
            && TryProperty(entity, "albedoB", out var blue))
            return [red, green, blue];
        if (material?.Albedo is { Length: >= 3 } catalog)
            return [catalog[0], catalog[1], catalog[2]];
        if (shape?.Extensions?.Appearance?.Fill?.Color is { Length: >= 3 } fill)
            return [fill[0], fill[1], fill[2]];
        if (entity.Color is { Length: >= 3 } color)
            return [color[0], color[1], color[2]];
        if (preset?.Albedo is { Length: >= 3 } named)
            return [named[0], named[1], named[2]];
        return [0.64f, 0.72f, 0.75f];
    }

    private static float PropertyOr(CadEntity entity, string key, float fallback) =>
        TryProperty(entity, key, out var value) ? value : fallback;

    private static bool TryProperty(CadEntity entity, string key, out float value)
    {
        value = 0f;
        if (entity.Properties is null || !entity.Properties.TryGetValue(key, out var stored))
            return false;
        if (stored.ValueKind == JsonValueKind.Number && stored.TryGetSingle(out value))
            return true;
        return stored.ValueKind == JsonValueKind.String
               && float.TryParse(stored.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static string ResolveSidecarPath(CadDocument document, string cadPath)
    {
        var existing = ExistingSidecarPath(document, cadPath);
        if (existing is not null)
            return existing;
        var directory = Path.GetDirectoryName(Path.GetFullPath(cadPath)) ?? ".";
        var named = document.ShapesDocument;
        if (!string.IsNullOrWhiteSpace(named))
            return Path.IsPathRooted(named) ? named : Path.Combine(directory, named);
        return Path.Combine(directory, Path.GetFileNameWithoutExtension(cadPath) + ".cadshapejson");
    }

    private static string? ExistingSidecarPath(CadDocument document, string cadPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(cadPath)) ?? ".";
        var named = document.ShapesDocument;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(named))
            candidates.Add(Path.IsPathRooted(named) ? named : Path.Combine(directory, named));
        candidates.Add(Path.Combine(directory, Path.GetFileNameWithoutExtension(cadPath) + ".cadshapejson"));
        foreach (var path in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }
}
