using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Named densities in kg/m³ for mass, weight, and buoyancy.</summary>
public static class CadMaterials
{
    public const float Gravity = 9.80665f;

    public const float FreshWaterDensity = 1000f;

    public const float SeaWaterDensity = 1025f;

    private static readonly Dictionary<string, float> Densities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["steel"] = 7850f,
        ["mild-steel"] = 7850f,
        ["stainless"] = 8000f,
        ["316L steel"] = 8000f,
        ["hardened hull steel"] = 7850f,
        ["hull-steel"] = 7850f,
        ["Replaceable elastomer"] = 1100f,
        ["elastomer"] = 1100f,
        ["aluminum"] = 2700f,
        ["aluminium"] = 2700f,
        ["copper"] = 8960f,
        ["brass"] = 8500f,
        ["titanium"] = 4500f,
        ["oak"] = 700f,
        ["pine"] = 500f,
        ["plywood"] = 600f,
        ["concrete"] = 2400f,
        ["glass"] = 2500f,
        ["rubber"] = 1100f,
        ["abs"] = 1040f,
        ["pla"] = 1240f,
        ["plastic"] = 1040f,
        ["water"] = FreshWaterDensity,
        ["seawater"] = SeaWaterDensity,
        ["air"] = 1.225f,
    };

    public static bool TryDensity(string? name, out float density)
    {
        density = 0f;
        return !string.IsNullOrWhiteSpace(name) && Densities.TryGetValue(name.Trim(), out density);
    }

    public static float DensityOf(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (TryPropertyDensity(entity, out var stored))
            return stored;
        if (TryDensity(entity.Material, out var named))
            return named;
        return 0f;
    }

    public static float DensityOf(CadDocument document, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        if (TryPropertyDensity(entity, out var stored))
            return stored;
        var resolved = CadMaterialLibrary.For(document).Resolve(entity);
        if (resolved.Density > 0f)
            return resolved.Density;
        if (TryDensity(entity.Material, out var named))
            return named;
        return 0f;
    }

    public static string NameOf(CadEntity entity) =>
        string.IsNullOrWhiteSpace(entity.Material) ? "unspecified" : entity.Material!;

    private static bool TryPropertyDensity(CadEntity entity, out float density)
    {
        density = 0f;
        if (entity.Properties is null || !entity.Properties.TryGetValue("density", out var value))
            return false;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out density) && density > 0f)
            return true;
        return value.ValueKind == JsonValueKind.String && TryDensity(value.GetString(), out density);
    }
}
