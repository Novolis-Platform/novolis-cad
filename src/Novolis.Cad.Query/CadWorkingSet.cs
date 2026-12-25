using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Select, isolate, and commit a named working set without rewriting the parent document by hand.</summary>
public static class CadWorkingSet
{
    public const string IdsProperty = CadWorkFrame.IdsProperty;

    public static IReadOnlyList<CadEntity> Pick(CadDocument document, CadPick pick)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pick);
        if (pick.IsEmpty)
            throw new ArgumentException("Pick needs a name, kind, property, or classification.");

        var seeds = document.Entities.Where(entity => Matches(document, entity, pick)).ToList();
        if (seeds.Count == 0 && !string.IsNullOrWhiteSpace(pick.Name))
        {
            seeds = CadDocumentHierarchy.Members(document, pick.Name)
                .Where(entity => MatchesWithoutName(document, entity, pick))
                .ToList();
        }

        if (seeds.Count == 0)
            throw new InvalidOperationException("No entities matched the pick.");

        var ids = new HashSet<Guid>();
        var operands = CadSolidCopy.OperandIds(document);
        foreach (var seed in seeds)
            AddGraph(document, seed, ids, operands);

        if (pick.Related)
            ExpandRelated(document, ids, operands);

        return document.Entities.Where(entity => ids.Contains(entity.Id)).ToArray();
    }

    public static CadDocument Isolate(CadDocument document, CadPick pick, bool local = false)
    {
        var selected = Pick(document, pick);
        var spaceName = pick.Classification.IncludeSpaceNames.Count == 1
            ? pick.Classification.IncludeSpaceNames[0]
            : null;
        return CadWorkFrame.Isolate(
            document,
            selected.Select(entity => entity.Id),
            IsolatedName(document, pick),
            local,
            origin: null,
            spaceName,
            related: false);
    }

    public static void Commit(CadDocument parent, CadDocument isolated) =>
        CadWorkFrame.Commit(parent, isolated);

    private static bool Matches(CadDocument document, CadEntity entity, CadPick pick)
    {
        if (!string.IsNullOrWhiteSpace(pick.Name)
            && !string.Equals(entity.Name, pick.Name, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrWhiteSpace(pick.NameContains)
            && (entity.Name is null
                || !entity.Name.Contains(pick.NameContains, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (pick.Kind is { } kind && !CadEntityKinds.Is(entity, kind))
            return false;

        if (!string.IsNullOrWhiteSpace(pick.Property) && !MatchesProperty(entity, pick.Property, pick.PropertyValue))
            return false;

        if (!pick.Classification.IsEmpty && !CadClassificationQuery.Matches(document, entity, pick.Classification))
            return false;

        return true;
    }

    private static bool MatchesWithoutName(CadDocument document, CadEntity entity, CadPick pick)
    {
        if (!string.IsNullOrWhiteSpace(pick.NameContains)
            && (entity.Name is null
                || !entity.Name.Contains(pick.NameContains, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (pick.Kind is { } kind && !CadEntityKinds.Is(entity, kind))
            return false;

        if (!string.IsNullOrWhiteSpace(pick.Property) && !MatchesProperty(entity, pick.Property, pick.PropertyValue))
            return false;

        if (!pick.Classification.IsEmpty && !CadClassificationQuery.Matches(document, entity, pick.Classification))
            return false;

        return true;
    }

    private static bool MatchesProperty(CadEntity entity, string key, string? wanted)
    {
        if (entity.Properties is null || !entity.Properties.TryGetValue(key, out var value))
            return false;
        if (string.IsNullOrWhiteSpace(wanted))
            return true;

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
        return string.Equals(text, wanted, StringComparison.OrdinalIgnoreCase);
    }

    private static void AddGraph(CadDocument document, CadEntity seed, HashSet<Guid> ids, HashSet<Guid> operands)
    {
        ids.Add(seed.Id);
        if (!CadEntityKinds.IsSolid(seed) && seed.Kind is not "solid")
            return;

        var root = seed;
        if (operands.Contains(seed.Id))
        {
            foreach (var candidate in CadSolidCopy.Roots(document))
            {
                if (!CadSolidGraph.TryOrder(document, candidate.Id, out var order, out _))
                    continue;
                if (order.Any(node => node.Entity.Id == seed.Id))
                {
                    root = candidate;
                    break;
                }
            }
        }

        if (!CadSolidGraph.TryOrder(document, root.Id, out var graph, out _))
            return;
        foreach (var node in graph)
            ids.Add(node.Entity.Id);
    }

    private static void ExpandRelated(CadDocument document, HashSet<Guid> ids, HashSet<Guid> operands)
    {
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var entity in document.Entities)
            {
                if (ids.Contains(entity.Id))
                    continue;
                var parent = entity.ParentId ?? RelationshipParent(entity);
                if (parent is not { } parentId || !ids.Contains(parentId))
                    continue;
                AddGraph(document, entity, ids, operands);
                grew = true;
            }
        }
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

    private static string IsolatedName(CadDocument document, CadPick pick)
    {
        return pick.Name
            ?? pick.NameContains
            ?? pick.PropertyValue
            ?? pick.Property
            ?? (pick.Classification.IncludeSpaceNames.Count == 1 ? pick.Classification.IncludeSpaceNames[0] : null)
            ?? (pick.Classification.IncludeTags.Count == 1 ? pick.Classification.IncludeTags[0] : null)
            ?? "selection";
    }
}
