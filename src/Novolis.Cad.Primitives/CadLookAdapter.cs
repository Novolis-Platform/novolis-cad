namespace Novolis.Cad.Primitives;

/// <summary>
/// Maps CAD stock and coating assignment names to Visual look recipe ids.
/// Shader graphs stay in Asset Studio; CAD stores ids and a resolved preview cache.
/// </summary>
public static class CadLookAdapter
{
    public static string? StockRecipeId(string? stockName) =>
        string.IsNullOrWhiteSpace(stockName)
            ? null
            : "cad.stock." + Normalize(stockName);

    public static string? CoatingRecipeId(string? coatingName) =>
        string.IsNullOrWhiteSpace(coatingName)
            ? null
            : "cad.coating." + Normalize(coatingName);

    public static CadResolvedMaterial AttachRecipeIds(
        CadResolvedMaterial resolved,
        string? stockName,
        string? coatingName)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        return new CadResolvedMaterial
        {
            Name = resolved.Name,
            Albedo = resolved.Albedo,
            Roughness = resolved.Roughness,
            Metalness = resolved.Metalness,
            Density = resolved.Density,
            Emission = resolved.Emission,
            Coat = resolved.Coat,
            Sheen = resolved.Sheen,
            GrainMm = resolved.GrainMm,
            ReliefMm = resolved.ReliefMm,
            Transmission = resolved.Transmission,
            Ior = resolved.Ior,
            Alpha = resolved.Alpha,
            Anisotropy = resolved.Anisotropy,
            Surface = resolved.Surface,
            RecipeId = StockRecipeId(stockName) ?? StockRecipeId(resolved.Name),
            CoatingRecipeId = CoatingRecipeId(coatingName),
        };
    }

    private static string Normalize(string name) =>
        name.Trim().ToLowerInvariant().Replace(' ', '-');
}
