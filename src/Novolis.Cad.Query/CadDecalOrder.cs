using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Deterministic decal order: level, then name, then id.</summary>
public static class CadDecalOrder
{
    public static IReadOnlyList<CadFaceDecal> Sort(IEnumerable<CadFaceDecal>? decals)
    {
        if (decals is null)
            return [];
        return decals
            .OrderBy(decal => decal.Order)
            .ThenBy(decal => decal.Name ?? "", StringComparer.OrdinalIgnoreCase)
            .ThenBy(decal => decal.Id)
            .ToArray();
    }
}
