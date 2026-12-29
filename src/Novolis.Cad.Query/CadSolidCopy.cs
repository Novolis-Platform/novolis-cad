using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Copy or drop a reachable solid graph inside a document.</summary>
internal static class CadSolidCopy
{
    public static HashSet<Guid> OperandIds(CadDocument document) =>
        CadConsumedOperands.Collect(document);

    public static List<CadEntity> Roots(CadDocument document)
    {
        var consumed = OperandIds(document);
        return document.Entities
            .Where(entity => (CadKinds.IsSolid(entity) || CadMannequin.Is(entity)) && !consumed.Contains(entity.Id))
            .ToList();
    }

    public static CadEntity RequireRoot(CadDocument document, string name)
    {
        var matches = document.Entities
            .Where(entity => string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0)
            throw new InvalidOperationException($"No entity named '{name}'.");

        var consumed = OperandIds(document);
        var roots = matches.Where(entity => CadKinds.IsSolid(entity) && !consumed.Contains(entity.Id)).ToList();
        if (roots.Count == 1)
            return roots[0];
        if (roots.Count > 1)
            throw new InvalidOperationException($"More than one root solid is named '{name}'.");

        var model = matches.FirstOrDefault(CadImportedModel.Is);
        if (model is not null)
            return model;

        var figure = matches.FirstOrDefault(CadMannequin.Is);
        if (figure is not null)
            return figure;

        var solid = matches.FirstOrDefault(CadKinds.IsSolid);
        if (solid is null)
            throw new InvalidOperationException($"Entity '{name}' is not a solid.");

        foreach (var root in Roots(document))
        {
            if (!CadSolidGraph.TryOrder(document, root.Id, out var order, out _))
                continue;
            if (order.Any(node => node.Entity.Id == solid.Id))
                return root;
        }

        throw new InvalidOperationException($"Solid '{name}' is not a root. Select the owning boolean.");
    }

    public static void RemoveGraph(CadDocument document, Guid rootId)
    {
        var entity = document.Entities.FirstOrDefault(item => item.Id == rootId);
        if (entity is not null && CadMannequin.Is(entity))
        {
            document.Entities.Remove(entity);
            return;
        }

        var order = CadSolidGraph.RequireOrder(document, rootId);
        var ids = order.Select(node => node.Entity.Id).ToHashSet();
        document.Entities.RemoveAll(entity => ids.Contains(entity.Id));
    }

    public static Guid Import(CadDocument document, CadDocument source, Guid rootId)
    {
        var order = CadSolidGraph.RequireOrder(source, rootId);
        var ids = order.ToDictionary(node => node.Entity.Id, _ => Guid.NewGuid());
        var staged = new List<CadEntity>(order.Count);
        foreach (var (entity, left, right) in order)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(entity, CadJson.Options);
            var clone = JsonSerializer.Deserialize<CadEntity>(bytes, CadJson.Options)
                        ?? throw new InvalidOperationException($"Failed to clone solid {entity.Id}.");
            clone.Id = ids[entity.Id];
            clone.LayerId = null;
            clone.ParentId = entity.ParentId is { } parent && ids.ContainsKey(parent) ? ids[parent] : null;
            clone.LeftId = clone.TargetId = left is { } a ? ids[a] : Remap(ids, entity.TargetId ?? entity.LeftId);
            clone.RightId = clone.CutterId = right is { } b ? ids[b] : Remap(ids, entity.CutterId ?? entity.RightId);
            clone.SourceId = Remap(ids, entity.SourceId);
            if (entity.MemberIds is not null)
                clone.MemberIds = entity.MemberIds.Select(id => ids.TryGetValue(id, out var mapped) ? mapped : id).ToList();
            if (clone.Name is { } name)
                clone.Name = NextName(document, name, staged);
            staged.Add(clone);
        }

        var layer = CadVec.EnsureDefaultLayer(document);
        foreach (var clone in staged)
        {
            clone.LayerId = layer;
            document.Entities.Add(clone);
        }

        return ids[rootId];
    }

    private static Guid? Remap(Dictionary<Guid, Guid> ids, Guid? id) =>
        id is { } value && ids.TryGetValue(value, out var mapped) ? mapped : id;

    public static string NextName(CadDocument document, string name, List<CadEntity>? staged = null)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in document.Entities)
            if (entity.Name is { } existing)
                used.Add(existing);
        if (staged is not null)
        {
            foreach (var entity in staged)
                if (entity.Name is { } existing)
                    used.Add(existing);
        }

        if (used.Add(name))
            return name;
        var suffix = 2;
        while (!used.Add($"{name}_{suffix}"))
            suffix++;
        return $"{name}_{suffix}";
    }
}
