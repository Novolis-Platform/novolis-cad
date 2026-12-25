using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Builds the document tree from <c>properties.semanticRegistry</c>,
/// <see cref="CadEntity.ParentId"/>, spaces, and layers.
/// </summary>
public static class CadDocumentHierarchy
{
    public const string DocumentId = "document";
    public const string SpacesId = "spaces";
    public const string LayersId = "layers";
    public const string UnclassifiedId = "unclassified";

    public static bool TryReadRegistry(CadDocument document, out CadSemanticRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(document);
        registry = new CadSemanticRegistry();
        if (document.Properties is null
            || !document.Properties.TryGetValue(CadSemanticRegistry.DocumentPropertyKey, out var element))
            return false;

        var parsed = element.Deserialize<CadSemanticRegistry>(CadJson.Options);
        if (parsed is null)
            return false;
        registry = parsed;
        return registry.Assemblies.Count > 0 || registry.Parts.Count > 0;
    }

    public static CadHierarchyNode Build(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var placed = new HashSet<Guid>();
        var byId = document.Entities.ToDictionary(entity => entity.Id);
        var byName = new Dictionary<string, CadEntity>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in document.Entities)
        {
            if (!string.IsNullOrWhiteSpace(entity.Name) && !byName.ContainsKey(entity.Name))
                byName[entity.Name] = entity;
        }

        var root = new CadHierarchyNode
        {
            Id = DocumentId,
            Name = string.IsNullOrWhiteSpace(document.Name) ? "Document" : document.Name,
            Kind = "document",
        };

        if (TryReadRegistry(document, out var registry))
            root.Children.Add(BuildRegistry(registry, byId, byName, placed));

        root.Children.Add(BuildSpaces(document, placed));
        root.Children.Add(BuildParentLinks(document, placed));
        root.Children.Add(BuildLayers(document, placed));

        CollectIds(root);
        root.Children.RemoveAll(child => child.Children.Count == 0 && child.EntityIds.Count == 0);
        return root;
    }

    public static CadHierarchyNode? Find(CadDocument document, string nameOrId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(nameOrId))
            return null;
        return Find(Build(document), nameOrId.Trim());
    }

    public static IReadOnlyList<CadEntity> Members(CadDocument document, string nameOrId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var node = Find(document, nameOrId);
        if (node is null)
            return [];
        var ids = node.EntityIds.ToHashSet();
        return document.Entities.Where(entity => ids.Contains(entity.Id)).ToArray();
    }

    public static float? LevelFloorElevation(CadDocument document, int level = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        var floors = document.Entities
            .Where(entity =>
                string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)
                && entity.Level == level
                && entity.Points is { Count: > 0 }
                && entity.Points[0] is { Length: >= 3 })
            .Select(entity => entity.Points![0][1])
            .OrderBy(y => y)
            .ToArray();
        if (floors.Length == 0)
            return null;
        return floors[floors.Length / 2];
    }

    /// <summary>Stacked level whose space floor is nearest <paramref name="elevation"/>.</summary>
    public static int LevelIndexFromElevation(CadDocument document, float elevation)
    {
        ArgumentNullException.ThrowIfNull(document);
        var bestLevel = CadVec.LevelFromElevation(elevation);
        var bestDelta = float.MaxValue;
        foreach (var level in document.Entities
                     .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                     .Select(entity => entity.Level)
                     .Distinct())
        {
            if (LevelFloorElevation(document, level) is not { } floor)
                continue;
            var delta = MathF.Abs(floor - elevation);
            if (delta >= bestDelta)
                continue;
            bestDelta = delta;
            bestLevel = level;
        }

        return bestLevel;
    }

    private static CadHierarchyNode BuildRegistry(
        CadSemanticRegistry registry,
        IReadOnlyDictionary<Guid, CadEntity> byId,
        IReadOnlyDictionary<string, CadEntity> byName,
        HashSet<Guid> placed)
    {
        var assemblies = registry.Assemblies
            .Where(assembly => !string.IsNullOrWhiteSpace(assembly.Id))
            .GroupBy(assembly => assembly.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var partsByAssembly = registry.Parts
            .Where(part => !string.IsNullOrWhiteSpace(part.Id))
            .GroupBy(part => part.AssemblyId ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        var roots = assemblies.Values
            .Where(assembly =>
                string.IsNullOrWhiteSpace(assembly.ParentId)
                || !assemblies.ContainsKey(assembly.ParentId))
            .OrderBy(assembly => Display(assembly.DisplayName, assembly.Id), StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (roots.Count == 1)
            return BuildAssembly(roots[0], assemblies, partsByAssembly, byId, byName, placed);

        var group = new CadHierarchyNode
        {
            Id = "assemblies",
            Name = "Assemblies",
            Kind = "group",
        };
        foreach (var assembly in roots)
            group.Children.Add(BuildAssembly(assembly, assemblies, partsByAssembly, byId, byName, placed));
        return group;
    }

    private static CadHierarchyNode BuildAssembly(
        CadSemanticAssembly assembly,
        IReadOnlyDictionary<string, CadSemanticAssembly> assemblies,
        IReadOnlyDictionary<string, List<CadSemanticPart>> partsByAssembly,
        IReadOnlyDictionary<Guid, CadEntity> byId,
        IReadOnlyDictionary<string, CadEntity> byName,
        HashSet<Guid> placed)
    {
        var node = new CadHierarchyNode
        {
            Id = assembly.Id,
            Name = Display(assembly.DisplayName, assembly.Id),
            Kind = "assembly",
        };

        foreach (var child in assemblies.Values
                     .Where(candidate =>
                         string.Equals(candidate.ParentId, assembly.Id, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(candidate => Display(candidate.DisplayName, candidate.Id), StringComparer.OrdinalIgnoreCase))
        {
            node.Children.Add(BuildAssembly(child, assemblies, partsByAssembly, byId, byName, placed));
        }

        if (partsByAssembly.TryGetValue(assembly.Id, out var parts))
        {
            foreach (var part in parts.OrderBy(candidate => Display(candidate.DisplayName, candidate.Id), StringComparer.OrdinalIgnoreCase))
            {
                var entity = ResolvePart(part, byId, byName);
                if (entity is not null)
                    placed.Add(entity.Id);
                node.Children.Add(new CadHierarchyNode
                {
                    Id = part.Id,
                    Name = Display(part.DisplayName, part.Id),
                    Kind = "part",
                    EntityId = entity?.Id,
                    EntityIds = entity is null ? [] : [entity.Id],
                });
            }
        }

        return node;
    }

    private static CadHierarchyNode BuildSpaces(CadDocument document, HashSet<Guid> placed)
    {
        var spaces = new CadHierarchyNode
        {
            Id = SpacesId,
            Name = "Spaces",
            Kind = "group",
        };

        foreach (var space in document.Entities
                     .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                     .OrderBy(entity => entity.Level)
                     .ThenBy(entity => entity.Name ?? entity.Id.ToString("N"), StringComparer.OrdinalIgnoreCase))
        {
            placed.Add(space.Id);
            var members = CadClassificationQuery.Select(
                document,
                new CadClassificationFilter { IncludeSpaceIds = [space.Id] });
            var node = new CadHierarchyNode
            {
                Id = "space:" + space.Id.ToString("N"),
                Name = SpaceLabel(space),
                Kind = "space",
                EntityId = space.Id,
                EntityIds = members.Select(entity => entity.Id).Distinct().ToList(),
            };
            if (!node.EntityIds.Contains(space.Id))
                node.EntityIds.Insert(0, space.Id);

            foreach (var member in members
                         .Where(entity => entity.Id != space.Id)
                         .OrderBy(entity => entity.Name ?? entity.Kind, StringComparer.OrdinalIgnoreCase))
            {
                node.Children.Add(EntityNode(member));
            }

            spaces.Children.Add(node);
        }

        return spaces;
    }

    private static CadHierarchyNode BuildParentLinks(CadDocument document, HashSet<Guid> placed)
    {
        var group = new CadHierarchyNode
        {
            Id = "parents",
            Name = "Assemblies by parent",
            Kind = "group",
        };

        var children = document.Entities
            .Where(entity => entity.ParentId is { } parent && document.Entities.Any(candidate => candidate.Id == parent))
            .GroupBy(entity => entity.ParentId!.Value)
            .ToDictionary(items => items.Key, items => items.ToList());

        foreach (var parent in document.Entities
                     .Where(entity => children.ContainsKey(entity.Id) && !placed.Contains(entity.Id))
                     .OrderBy(entity => entity.Name ?? entity.Kind, StringComparer.OrdinalIgnoreCase))
        {
            group.Children.Add(BuildParentNode(parent, children, placed));
        }

        return group;
    }

    private static CadHierarchyNode BuildParentNode(
        CadEntity entity,
        IReadOnlyDictionary<Guid, List<CadEntity>> children,
        HashSet<Guid> placed)
    {
        placed.Add(entity.Id);
        var node = EntityNode(entity);
        node = new CadHierarchyNode
        {
            Id = node.Id,
            Name = node.Name,
            Kind = children.ContainsKey(entity.Id) ? "assembly" : "entity",
            EntityId = entity.Id,
            EntityIds = [entity.Id],
        };
        if (!children.TryGetValue(entity.Id, out var kids))
            return node;
        foreach (var child in kids.OrderBy(candidate => candidate.Name ?? candidate.Kind, StringComparer.OrdinalIgnoreCase))
            node.Children.Add(BuildParentNode(child, children, placed));
        return node;
    }

    private static CadHierarchyNode BuildLayers(CadDocument document, HashSet<Guid> placed)
    {
        var layers = new CadHierarchyNode
        {
            Id = LayersId,
            Name = "Layers",
            Kind = "group",
        };

        var remaining = document.Entities.Where(entity => !placed.Contains(entity.Id)).ToList();
        foreach (var layer in document.Layers.OrderBy(layer => layer.Name, StringComparer.OrdinalIgnoreCase))
        {
            var members = remaining.Where(entity => entity.LayerId == layer.Id).ToList();
            if (members.Count == 0)
                continue;
            var node = new CadHierarchyNode
            {
                Id = "layer:" + layer.Id.ToString("N"),
                Name = string.IsNullOrWhiteSpace(layer.Name) ? layer.Id.ToString("N") : layer.Name,
                Kind = "layer",
            };
            foreach (var entity in members.OrderBy(candidate => candidate.Name ?? candidate.Kind, StringComparer.OrdinalIgnoreCase))
            {
                placed.Add(entity.Id);
                node.Children.Add(EntityNode(entity));
            }

            layers.Children.Add(node);
        }

        var leftover = remaining.Where(entity => !placed.Contains(entity.Id)).ToList();
        if (leftover.Count > 0)
        {
            var unclassified = new CadHierarchyNode
            {
                Id = UnclassifiedId,
                Name = "Unclassified",
                Kind = "group",
            };
            foreach (var entity in leftover.OrderBy(candidate => candidate.Name ?? candidate.Kind, StringComparer.OrdinalIgnoreCase))
            {
                placed.Add(entity.Id);
                unclassified.Children.Add(EntityNode(entity));
            }

            layers.Children.Add(unclassified);
        }

        return layers;
    }

    private static CadHierarchyNode EntityNode(CadEntity entity) => new()
    {
        Id = entity.Id.ToString("N"),
        Name = string.IsNullOrWhiteSpace(entity.Name) ? entity.Kind : entity.Name,
        Kind = string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase) ? "space" : "entity",
        EntityId = entity.Id,
        EntityIds = [entity.Id],
    };

    private static CadEntity? ResolvePart(
        CadSemanticPart part,
        IReadOnlyDictionary<Guid, CadEntity> byId,
        IReadOnlyDictionary<string, CadEntity> byName)
    {
        if (part.EntityId is { } id && byId.TryGetValue(id, out var byEntity))
            return byEntity;
        if (!string.IsNullOrWhiteSpace(part.DisplayName) && byName.TryGetValue(part.DisplayName, out var byDisplay))
            return byDisplay;
        if (!string.IsNullOrWhiteSpace(part.Id) && byName.TryGetValue(part.Id, out var byPart))
            return byPart;
        return null;
    }

    private static CadHierarchyNode? Find(CadHierarchyNode node, string nameOrId)
    {
        if (string.Equals(node.Id, nameOrId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(node.Name, nameOrId, StringComparison.OrdinalIgnoreCase))
            return node;
        foreach (var child in node.Children)
        {
            var hit = Find(child, nameOrId);
            if (hit is not null)
                return hit;
        }

        return null;
    }

    private static void CollectIds(CadHierarchyNode node)
    {
        foreach (var child in node.Children)
            CollectIds(child);

        if (node.EntityId is { } id && !node.EntityIds.Contains(id))
            node.EntityIds.Add(id);
        foreach (var child in node.Children)
        {
            foreach (var entityId in child.EntityIds)
            {
                if (!node.EntityIds.Contains(entityId))
                    node.EntityIds.Add(entityId);
            }
        }
    }

    private static string Display(string? name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name;

    private static string SpaceLabel(CadEntity space)
    {
        var name = string.IsNullOrWhiteSpace(space.Name) ? "space" : space.Name;
        return space.Level == 0 ? name : $"{name}  level {space.Level}";
    }
}
