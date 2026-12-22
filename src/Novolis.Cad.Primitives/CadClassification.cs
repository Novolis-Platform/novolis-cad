namespace Novolis.Cad.Primitives;

/// <summary>
/// Membership helpers for the three include/exclude axes beside hierarchy:
/// layer, space, and tag.
/// </summary>
public static class CadClassification
{
    public static bool HasTag(CadEntity entity, string tag)
    {
        if (entity.Tags is null || string.IsNullOrWhiteSpace(tag))
            return false;
        foreach (var existing in entity.Tags)
        {
            if (string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static IReadOnlyList<Guid> SpaceMembership(CadEntity entity)
    {
        var ids = new List<Guid>();
        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            ids.Add(entity.Id);
        if (entity.SpaceIds is null)
            return ids;
        foreach (var id in entity.SpaceIds)
        {
            if (!ids.Contains(id))
                ids.Add(id);
        }

        return ids;
    }

    public static CadLayer? FindLayerByName(CadDocument document, string name) =>
        document.Layers.FirstOrDefault(layer =>
            string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<CadEntity> SpacesNamed(CadDocument document, string name) =>
        document.Entities
            .Where(entity =>
                string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)
                && string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToArray();
}
