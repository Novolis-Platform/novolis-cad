using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Ownership parent from <see cref="CadEntity.ParentId"/> or <c>properties.physicalRelationship.parent</c>.</summary>
public static class CadEntityOwnership
{
    public static Guid? ParentOf(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.ParentId is { } parentId)
            return parentId;
        return RelationshipParent(entity);
    }

    public static void SetParent(CadEntity entity, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(entity);
        entity.ParentId = parentId;
        if (entity.Properties is null)
            return;
        if (!entity.Properties.TryGetValue("physicalRelationship", out var relationship)
            || relationship.ValueKind != JsonValueKind.Object)
            return;

        var map = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in relationship.EnumerateObject())
            map[property.Name] = property.Value.Clone();
        if (parentId is { } id)
            map["parent"] = JsonSerializer.SerializeToElement(id.ToString());
        else
            map.Remove("parent");
        entity.Properties["physicalRelationship"] = JsonSerializer.SerializeToElement(map);
    }

    private static Guid? RelationshipParent(CadEntity entity)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("physicalRelationship", out var relationship)
            || relationship.ValueKind != JsonValueKind.Object
            || !relationship.TryGetProperty("parent", out var parent))
            return null;

        if (parent.ValueKind == JsonValueKind.String && Guid.TryParse(parent.GetString(), out var id))
            return id;
        return null;
    }
}
