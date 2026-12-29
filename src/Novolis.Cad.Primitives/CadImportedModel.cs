namespace Novolis.Cad.Primitives;

/// <summary>Imported or placed model root. Geometry lives on child parts.</summary>
public static class CadImportedModel
{
    public const string Kind = "model";

    public static bool Is(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return string.Equals(entity.Kind, Kind, StringComparison.OrdinalIgnoreCase);
    }

    public static IEnumerable<CadEntity> Children(CadDocument document, Guid parentId)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var entity in document.Entities)
        {
            if (CadEntityOwnership.ParentOf(entity) == parentId)
                yield return entity;
        }
    }

    public static bool IsOwnedBy(CadDocument document, Guid entityId, HashSet<Guid> ancestors)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ancestors);
        var byId = document.Entities.ToDictionary(entity => entity.Id);
        if (!byId.TryGetValue(entityId, out var current))
            return false;

        var guard = 0;
        while (guard++ < 64 && CadEntityOwnership.ParentOf(current) is { } parent)
        {
            if (ancestors.Contains(parent))
                return true;
            if (!byId.TryGetValue(parent, out current))
                return false;
        }

        return false;
    }
}
