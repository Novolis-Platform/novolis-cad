namespace Novolis.Cad.Primitives;

/// <summary>Cinema 4D-style hierarchy edits: reparent, reorder, move out, and collect children.</summary>
public static class CadHierarchyEdit
{
    public static bool WouldCycle(CadDocument document, Guid childId, Guid parentId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (childId == parentId)
            return true;

        var byId = document.Entities.ToDictionary(entity => entity.Id);
        var current = parentId;
        var guard = 0;
        while (guard++ < 64 && byId.TryGetValue(current, out var entity))
        {
            if (entity.Id == childId)
                return true;
            if (CadEntityOwnership.ParentOf(entity) is not { } next)
                return false;
            current = next;
        }

        return false;
    }

    public static IReadOnlyList<Guid> Roots(CadDocument document, IEnumerable<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        var set = ids.ToHashSet();
        var roots = new List<Guid>();
        foreach (var id in ids.Distinct())
        {
            var entity = Find(document, id);
            if (entity is null)
                continue;
            var parent = CadEntityOwnership.ParentOf(entity);
            if (parent is null || !set.Contains(parent.Value))
                roots.Add(id);
        }

        return roots;
    }

    public static void Reparent(CadDocument document, IReadOnlyList<Guid> ids, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        if (parentId is { } parent && Find(document, parent) is null)
            throw new InvalidOperationException("The parent object was not found.");

        foreach (var id in Roots(document, ids))
        {
            if (parentId is { } pid && WouldCycle(document, id, pid))
                throw new InvalidOperationException("Cannot parent an object under itself or its child.");

            var entity = Find(document, id)
                ?? throw new InvalidOperationException("The object to move was not found.");
            var oldParent = CadEntityOwnership.ParentOf(entity);
            RemoveMember(document, oldParent, id);
            CadEntityOwnership.SetParent(entity, parentId);
            SetUserParent(entity, parentId is not null);
            AddMember(document, parentId, id);
        }
    }

    public static void Reorder(
        CadDocument document,
        IReadOnlyList<Guid> ids,
        Guid? parentId,
        Guid? beforeId)
    {
        Reparent(document, ids, parentId);
        var moving = Roots(document, ids)
            .Select(id => Find(document, id)!)
            .ToList();
        var siblings = Siblings(document, parentId);
        var rest = siblings.Where(entity => moving.All(item => item.Id != entity.Id)).ToList();
        var index = beforeId is { } before
            ? rest.FindIndex(entity => entity.Id == before)
            : rest.Count;
        if (index < 0)
            index = rest.Count;
        rest.InsertRange(index, moving);
        AssignOrder(rest);
    }

    public static void MoveOut(CadDocument document, IReadOnlyList<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        foreach (var id in Roots(document, ids))
        {
            var entity = Find(document, id);
            if (entity is null)
                continue;
            Guid? next = null;
            if (CadEntityOwnership.ParentOf(entity) is { } parentId
                && Find(document, parentId) is { } parent)
                next = CadEntityOwnership.ParentOf(parent);
            Reparent(document, [id], next);
        }
    }

    public static IReadOnlyList<CadEntity> Siblings(CadDocument document, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Entities
            .Where(entity => CadEntityOwnership.ParentOf(entity) == parentId)
            .OrderBy(entity => entity, Comparer<CadEntity>.Create(CadHierarchyOrder.Compare))
            .ToList();
    }

    public static IReadOnlyList<Guid> Descendants(CadDocument document, Guid id)
    {
        ArgumentNullException.ThrowIfNull(document);
        var result = new List<Guid>();
        Collect(document, id, result, []);
        return result;
    }

    public static Guid? CommonParent(CadDocument document, IReadOnlyList<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        Guid? parent = null;
        var first = true;
        foreach (var id in Roots(document, ids))
        {
            var entity = Find(document, id);
            if (entity is null)
                continue;
            var next = CadEntityOwnership.ParentOf(entity);
            if (first)
            {
                parent = next;
                first = false;
                continue;
            }

            if (parent != next)
                return null;
        }

        return parent;
    }

    private static void Collect(CadDocument document, Guid id, List<Guid> result, HashSet<Guid> seen)
    {
        if (!seen.Add(id))
            return;
        result.Add(id);
        foreach (var child in document.Entities.Where(entity => CadEntityOwnership.ParentOf(entity) == id))
            Collect(document, child.Id, result, seen);
    }

    private static void AssignOrder(IReadOnlyList<CadEntity> siblings)
    {
        for (var i = 0; i < siblings.Count; i++)
            siblings[i].Order = i;
    }

    private static void AddMember(CadDocument document, Guid? parentId, Guid childId)
    {
        if (parentId is not { } id || Find(document, id) is not { } parent)
            return;
        if (!string.Equals(parent.Kind, "group", StringComparison.OrdinalIgnoreCase))
            return;
        parent.MemberIds ??= [];
        if (!parent.MemberIds.Contains(childId))
            parent.MemberIds.Add(childId);
    }

    private static void RemoveMember(CadDocument document, Guid? parentId, Guid childId)
    {
        if (parentId is not { } id || Find(document, id) is not { MemberIds: { } members })
            return;
        members.Remove(childId);
    }

    public static bool HasUserParent(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.Properties is not null
            && entity.Properties.TryGetValue("objectsParent", out var flag)
            && flag.ValueKind is System.Text.Json.JsonValueKind.True;
    }

    private static void SetUserParent(CadEntity entity, bool userParent)
    {
        entity.Properties ??= new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (userParent)
            entity.Properties["objectsParent"] = System.Text.Json.JsonSerializer.SerializeToElement(true);
        else
            entity.Properties.Remove("objectsParent");
    }

    private static CadEntity? Find(CadDocument document, Guid id) =>
        document.Entities.FirstOrDefault(entity => entity.Id == id);
}
