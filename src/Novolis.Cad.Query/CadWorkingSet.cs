using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Select, isolate, and commit a named working set without rewriting the parent document by hand.</summary>
public static class CadWorkingSet
{
    public const string IdsProperty = "workingSetIds";

    public static IReadOnlyList<CadEntity> Pick(CadDocument document, CadPick pick)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pick);
        if (pick.IsEmpty)
            throw new ArgumentException("Pick needs a name, kind, property, or classification.");

        var seeds = document.Entities.Where(entity => Matches(document, entity, pick)).ToList();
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

    public static CadDocument Isolate(CadDocument document, CadPick pick)
    {
        var selected = Pick(document, pick);
        var isolated = new CadDocument
        {
            Format = document.Format,
            SchemaVersion = document.SchemaVersion,
            Name = IsolatedName(document, pick),
            Generator = Clone(document.Generator),
            CreatedAt = DateTime.UtcNow.ToString("O"),
            ModifiedAt = DateTime.UtcNow.ToString("O"),
            UnitScaleMeters = document.UnitScaleMeters,
            LinearUnit = document.LinearUnit,
            AngleUnit = document.AngleUnit,
            CoordinateSystem = Clone(document.CoordinateSystem),
            Layers = document.Layers.Select(Clone).ToList(),
            Linetypes = document.Linetypes.Select(Clone).ToList(),
            Shapes = document.Shapes?.Select(Clone).ToList(),
            Camera = Clone(document.Camera),
            Entities = selected.Select(Clone).ToList(),
            Properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                [IdsProperty] = JsonSerializer.SerializeToElement(
                    selected.Select(entity => entity.Id).ToArray(),
                    CadJson.Options),
            },
        };
        CadVec.EnsureDefaultLayer(isolated);
        return isolated;
    }

    public static void Commit(CadDocument parent, CadDocument isolated)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(isolated);

        var original = ReadIds(isolated);
        var existing = parent.Entities.Select(e => e.Id).ToHashSet();
        if (original.Count == 0 || !original.IsSubsetOf(existing))
            throw new InvalidOperationException("Working set does not belong to this parent or its source entities have been removed.");

        // Check IDs and finish cloning before changing any part of the parent.
        var edits = new Dictionary<Guid, CadEntity>();
        foreach (var entity in isolated.Entities)
        {
            if (entity.Id == Guid.Empty || (existing.Contains(entity.Id) && !original.Contains(entity.Id))
                || !edits.TryAdd(entity.Id, Clone(entity)))
                throw new InvalidOperationException($"Invalid or conflicting working-set ID {entity.Id}.");
        }

        var layers = isolated.Layers.Where(l => parent.Layers.All(p => p.Id != l.Id)).Select(Clone).ToArray();
        var result = new List<CadEntity>();
        foreach (var entity in parent.Entities)
        {
            if (!original.Contains(entity.Id))
                result.Add(entity);
            else if (edits.Remove(entity.Id, out var replacement))
                result.Add(replacement);
        }

        result.AddRange(edits.Values);
        parent.Entities = result;
        parent.Layers.AddRange(layers);
        parent.ModifiedAt = DateTime.UtcNow.ToString("O");
    }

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

    private static HashSet<Guid> ReadIds(CadDocument isolated)
    {
        var ids = new HashSet<Guid>();
        if (isolated.Properties is null
            || !isolated.Properties.TryGetValue(IdsProperty, out var value)
            || value.ValueKind != JsonValueKind.Array)
            return ids;

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && Guid.TryParse(item.GetString(), out var id))
                ids.Add(id);
        }

        return ids;
    }

    private static string IsolatedName(CadDocument document, CadPick pick)
    {
        var label = pick.Name ?? pick.NameContains ?? pick.PropertyValue ?? pick.Property ?? "selection";
        return string.IsNullOrWhiteSpace(document.Name) ? label : document.Name + " / " + label;
    }

    private static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, CadJson.Options), CadJson.Options)
        ?? throw new InvalidOperationException("Failed to clone CAD data.");
}
