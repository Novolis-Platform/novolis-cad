namespace Novolis.Cad.Primitives;

/// <summary>Built-in coatings. These are looks, not stock.</summary>
public static class CadCoatingPresets
{
    private static readonly CadCoatingPreset[] AllPresets =
    [
        new("Industrial-yellow", [0.93f, 0.74f, 0.12f], 0.46f, 0.08f, Coat: 0.18f, Surface: "Industrial yellow paint"),
        new("Primer", [0.55f, 0.22f, 0.16f], 0.62f, 0.04f, Coat: 0.08f, Surface: "Primer"),
        new("Anti-glare-display", [0.08f, 0.09f, 0.10f], 0.72f, 0.02f, Surface: "anti-glare-display"),
        new("Cabin-white", [0.86f, 0.87f, 0.84f], 0.48f, 0.04f, Coat: 0.12f, Surface: "Cabin white paint"),
        new("Hazard-black", [0.08f, 0.08f, 0.09f], 0.52f, 0.06f, Coat: 0.10f, Surface: "Hazard black paint"),
    ];

    private static readonly Dictionary<string, CadCoatingPreset> ByName =
        AllPresets.ToDictionary(preset => preset.Name, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CadCoatingPreset> All => AllPresets;

    public static IReadOnlyList<string> Names => AllPresets.Select(preset => preset.Name).ToArray();

    public static bool TryGet(string? name, out CadCoatingPreset preset)
    {
        preset = null!;
        return !string.IsNullOrWhiteSpace(name) && ByName.TryGetValue(name.Trim(), out preset!);
    }

    public static bool IsCoating(string? name) => TryGet(name, out _);
}
