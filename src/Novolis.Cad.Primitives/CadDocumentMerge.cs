using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Copy a unit document into a parent as ordinary entities.</summary>
public static class CadDocumentMerge
{
    /// <summary>
    /// Clone <paramref name="source"/>, apply <paramref name="transform"/>, remap ids,
    /// merge layers and shapes by name, and prefix entity names.
    /// </summary>
    public static void Merge(CadDocument target, CadDocument source, CadTransform? transform, string? namePrefix)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);
        var clone = Clone(source);
        if (transform is not null)
            CadDocumentXform.Apply(clone, transform);

        var layerMap = MergeLayers(target, clone);
        var shapeMap = MergeShapes(target, clone);
        var idMap = new Dictionary<Guid, Guid>();
        foreach (var entity in clone.Entities)
            idMap[entity.Id] = Guid.NewGuid();

        var prefix = string.IsNullOrWhiteSpace(namePrefix) ? null : namePrefix.Trim();
        var used = new HashSet<string>(
            target.Entities.Where(e => e.Name is not null).Select(e => e.Name!),
            StringComparer.OrdinalIgnoreCase);

        foreach (var entity in clone.Entities)
        {
            Remap(entity, idMap, layerMap, shapeMap);
            entity.Name = UniqueName(Prefixed(prefix, entity.Name), used);
            if (entity.LayerId is null)
                entity.LayerId = CadVec.EnsureDefaultLayer(target);
            target.Entities.Add(entity);
        }
    }

    private static CadDocument Clone(CadDocument source)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(source, CadJson.Options);
        return JsonSerializer.Deserialize<CadDocument>(bytes, CadJson.Options)
               ?? throw new InvalidOperationException("Failed to clone the unit document.");
    }

    private static Dictionary<Guid, Guid> MergeLayers(CadDocument target, CadDocument source)
    {
        var map = new Dictionary<Guid, Guid>();
        CadVec.EnsureDefaultLayer(target);
        foreach (var layer in source.Layers)
        {
            var match = target.Layers.FirstOrDefault(existing =>
                string.Equals(existing.Name, layer.Name, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                map[layer.Id] = match.Id;
                continue;
            }

            var added = new CadLayer
            {
                Id = Guid.NewGuid(),
                Name = layer.Name,
                Visible = layer.Visible,
                Locked = layer.Locked,
                Color = layer.Color is null ? null : [.. layer.Color],
            };
            target.Layers.Add(added);
            map[layer.Id] = added.Id;
        }

        return map;
    }

    private static Dictionary<Guid, Guid> MergeShapes(CadDocument target, CadDocument source)
    {
        var map = new Dictionary<Guid, Guid>();
        if (source.Shapes is not { Count: > 0 })
            return map;
        target.Shapes ??= [];
        foreach (var shape in source.Shapes)
        {
            var match = target.Shapes.FirstOrDefault(existing =>
                string.Equals(existing.Name, shape.Name, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(shape.Name));
            if (match is not null)
            {
                map[shape.Id] = match.Id;
                continue;
            }

            var added = new CadShapeRef { Id = Guid.NewGuid(), Name = shape.Name };
            target.Shapes.Add(added);
            map[shape.Id] = added.Id;
        }

        return map;
    }

    private static void Remap(
        CadEntity entity,
        Dictionary<Guid, Guid> ids,
        Dictionary<Guid, Guid> layers,
        Dictionary<Guid, Guid> shapes)
    {
        entity.Id = ids[entity.Id];
        RemapLinks(entity, ids, layers, shapes);
        RemapMembers(entity, ids, shapes);
        RemapAttachments(entity, ids);
    }

    private static void RemapLinks(
        CadEntity entity,
        Dictionary<Guid, Guid> ids,
        Dictionary<Guid, Guid> layers,
        Dictionary<Guid, Guid> shapes)
    {
        entity.LayerId = RemapId(layers, entity.LayerId);
        entity.ParentId = RemapId(ids, entity.ParentId);
        entity.ShapeId = RemapId(shapes, entity.ShapeId);
        entity.FloorShapeId = RemapId(shapes, entity.FloorShapeId);
        entity.CeilingShapeId = RemapId(shapes, entity.CeilingShapeId);
        entity.HostWallId = RemapId(ids, entity.HostWallId);
        entity.LeftId = RemapId(ids, entity.LeftId);
        entity.RightId = RemapId(ids, entity.RightId);
        entity.TargetId = RemapId(ids, entity.TargetId);
        entity.CutterId = RemapId(ids, entity.CutterId);
        entity.PrototypeId = RemapId(ids, entity.PrototypeId);
        entity.SourceId = RemapId(ids, entity.SourceId);
        entity.InputId = RemapId(ids, entity.InputId);
    }

    private static void RemapMembers(CadEntity entity, Dictionary<Guid, Guid> ids, Dictionary<Guid, Guid> shapes)
    {
        if (entity.SpaceIds is not null)
            entity.SpaceIds = entity.SpaceIds.Select(id => RemapId(ids, id) ?? id).ToList();
        if (entity.MemberIds is not null)
            entity.MemberIds = entity.MemberIds.Select(id => RemapId(ids, id) ?? id).ToList();
        if (entity.Sides?.A is not null)
            entity.Sides.A.ShapeId = RemapId(shapes, entity.Sides.A.ShapeId);
        if (entity.Sides?.B is not null)
            entity.Sides.B.ShapeId = RemapId(shapes, entity.Sides.B.ShapeId);
    }

    private static void RemapAttachments(CadEntity entity, Dictionary<Guid, Guid> ids)
    {
        if (entity.Hooks is not null)
        {
            foreach (var hook in entity.Hooks)
            {
                hook.Id = Guid.NewGuid();
                if (hook.Properties is not null)
                    hook.Properties = RemapProperties(hook.Properties, ids);
            }
        }

        if (entity.Leaves is not null)
        {
            foreach (var leaf in entity.Leaves)
                leaf.Id = Guid.NewGuid();
        }

        if (entity.Properties is not null)
            entity.Properties = RemapProperties(entity.Properties, ids);
    }

    private static Dictionary<string, JsonElement> RemapProperties(
        Dictionary<string, JsonElement> properties,
        Dictionary<Guid, Guid> ids)
    {
        var next = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in properties)
            next[key] = RemapJson(value, ids);
        return next;
    }

    private static JsonElement RemapJson(JsonElement value, Dictionary<Guid, Guid> ids)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                var text = value.GetString();
                if (text is not null && Guid.TryParse(text, out var guid) && ids.TryGetValue(guid, out var mapped))
                    return JsonSerializer.SerializeToElement(mapped.ToString());
                return value.Clone();
            case JsonValueKind.Array:
                return JsonSerializer.SerializeToElement(value.EnumerateArray().Select(item => RemapJson(item, ids)).ToArray());
            case JsonValueKind.Object:
                var obj = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject())
                    obj[property.Name] = RemapJson(property.Value, ids);
                return JsonSerializer.SerializeToElement(obj);
            default:
                return value.Clone();
        }
    }

    private static Guid? RemapId(Dictionary<Guid, Guid> map, Guid? id) =>
        id is { } value && map.TryGetValue(value, out var mapped) ? mapped : id;

    private static string? Prefixed(string? prefix, string? name)
    {
        if (prefix is null)
            return name;
        if (string.IsNullOrWhiteSpace(name))
            return prefix;
        return prefix + "/" + name;
    }

    private static string? UniqueName(string? name, HashSet<string> used)
    {
        if (string.IsNullOrWhiteSpace(name))
            return name;
        if (used.Add(name))
            return name;
        var suffix = 2;
        while (!used.Add($"{name}_{suffix}"))
            suffix++;
        return $"{name}_{suffix}";
    }
}
