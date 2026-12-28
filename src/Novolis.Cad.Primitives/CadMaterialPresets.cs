namespace Novolis.Cad.Primitives;

/// <summary>Named stock presets used when a document has no sidecar catalog entry. Paint lives in <see cref="CadCoatingPresets"/>.</summary>
public static class CadMaterialPresets
{
    private static readonly CadMaterialPreset[] AllPresets =
    [
        new("Steel", [0.66f, 0.69f, 0.72f], 0.28f, 0.92f, 7850f, Surface: "Machined steel"),
        new("Mild-steel", [0.62f, 0.64f, 0.66f], 0.38f, 0.82f, 7850f, Surface: "Mild steel"),
        new("Stainless", [0.74f, 0.76f, 0.78f], 0.22f, 0.95f, 8000f, Surface: "Stainless steel"),
        new("Hull-steel", [0.42f, 0.48f, 0.55f], 0.40f, 0.65f, 7850f, Coat: 0.08f, GrainMm: 2f, ReliefMm: 0.09f, Surface: "Hardened hull steel"),
        new("Aluminum", [0.77f, 0.79f, 0.82f], 0.24f, 0.88f, 2700f, Surface: "Aluminum"),
        new("Aluminium", [0.77f, 0.79f, 0.82f], 0.24f, 0.88f, 2700f, Surface: "Aluminium"),
        new("Copper", [0.72f, 0.45f, 0.28f], 0.26f, 0.95f, 8960f, Surface: "Copper"),
        new("Brass", [0.77f, 0.64f, 0.33f], 0.30f, 0.90f, 8500f, Surface: "Brass"),
        new("Titanium", [0.62f, 0.60f, 0.58f], 0.32f, 0.86f, 4500f, Surface: "Titanium"),
        new("Plastic", [0.18f, 0.46f, 0.78f], 0.42f, 0.04f, 1040f, Coat: 0.12f, Surface: "Molded plastic"),
        new("ABS", [0.22f, 0.24f, 0.26f], 0.38f, 0.02f, 1040f, Surface: "ABS"),
        new("PLA", [0.86f, 0.84f, 0.78f], 0.46f, 0.02f, 1240f, Surface: "PLA"),
        new("Concrete", [0.61f, 0.60f, 0.58f], 0.82f, 0.02f, 2400f, GrainMm: 4f, ReliefMm: 0.4f, Surface: "Concrete"),
        new("Glass", [0.64f, 0.77f, 0.82f], 0.06f, 0.02f, 2500f, Coat: 0.4f, Surface: "Glass", Transmission: 0.92f, Ior: 1.52f, Alpha: 0.22f),
        new("Rubber", [0.19f, 0.20f, 0.23f], 0.78f, 0.02f, 1100f, Sheen: 0.2f, Surface: "Rubber"),
        new("Elastomer", [0.18f, 0.18f, 0.20f], 0.74f, 0.02f, 1100f, Surface: "Elastomer"),
        new("Oak", [0.55f, 0.38f, 0.22f], 0.58f, 0.02f, 700f, GrainMm: 3f, ReliefMm: 0.2f, Surface: "Oak"),
        new("Pine", [0.72f, 0.58f, 0.36f], 0.62f, 0.02f, 500f, GrainMm: 2.5f, ReliefMm: 0.16f, Surface: "Pine"),
        new("Plywood", [0.68f, 0.54f, 0.34f], 0.64f, 0.02f, 600f, GrainMm: 2f, Surface: "Plywood"),
        new("Water", [0.18f, 0.38f, 0.52f], 0.08f, 0.02f, 1000f, Coat: 0.2f, Surface: "Water", Transmission: 0.72f, Ior: 1.33f, Alpha: 0.42f),
    ];

    private static readonly Dictionary<string, CadMaterialPreset> ByName =
        AllPresets.ToDictionary(preset => preset.Name, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CadMaterialPreset> All => AllPresets;

    public static IReadOnlyList<string> Names => AllPresets.Select(preset => preset.Name).ToArray();

    public static bool TryGet(string? name, out CadMaterialPreset preset)
    {
        preset = null!;
        return !string.IsNullOrWhiteSpace(name) && ByName.TryGetValue(name.Trim(), out preset!);
    }

    public static CadCatalogShape ToShape(CadMaterialPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return new CadCatalogShape
        {
            Name = preset.Name,
            Extensions = new CadShapeExtensions
            {
                Appearance = new CadAppearanceExtension
                {
                    Fill = new CadFill { Enabled = true, Color = [preset.Albedo[0], preset.Albedo[1], preset.Albedo[2]] },
                },
                Material = new CadMaterialExtension
                {
                    Preset = preset.Name,
                    Albedo = [preset.Albedo[0], preset.Albedo[1], preset.Albedo[2]],
                    Roughness = preset.Roughness,
                    Metalness = preset.Metalness,
                    Density = preset.Density,
                    Emission = preset.Emission,
                    Coat = preset.Coat,
                    Sheen = preset.Sheen,
                    GrainMm = preset.GrainMm,
                    ReliefMm = preset.ReliefMm,
                    Transmission = preset.Transmission,
                    Ior = preset.Ior,
                    Alpha = preset.Alpha,
                    Anisotropy = preset.Anisotropy,
                    Surface = preset.Surface ?? preset.Name,
                },
            },
        };
    }
}
