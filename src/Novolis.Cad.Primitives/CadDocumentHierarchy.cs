using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Builds the ownership tree from <c>properties.semanticRegistry</c>,
/// <see cref="CadEntity.ParentId"/>, and <c>properties.physicalRelationship.parent</c>.
/// Spaces, layers, and tags are independent classification axes and are resolved
/// by <see cref="Find(CadDocument, string)"/>, not nested here.
/// </summary>
public static class CadDocumentHierarchy
{
    public const string DocumentId = "document";
    public const string SpacesId = "spaces";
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

        CadSemanticRegistry? registry = null;
        CadHierarchyNode? registryRoot = null;
        if (TryReadRegistry(document, out var parsed))
        {
            registry = parsed;
            registryRoot = BuildRegistry(parsed, byId, byName, placed);
            root.Children.Add(registryRoot);
        }

        var nest = registryRoot is { Kind: "assembly" } ? registryRoot : root;
        PlaceRemaining(document, nest, registry, placed, byId);
        if (registry is null)
            GroupCrowdedHosts(nest, byId);
        else
            HoldUnplacedLeftovers(nest, byId);

        NestByOwnership(root, byId);
        NestByNameFamily(root);
        if (registry is not null)
            GroupRegistryHosts(nest, document, byId);
        CollectIds(root);
        PruneEmpty(root);
        return root;
    }

    /// <summary>Named spaces as a classification axis. Members are not nested under the space.</summary>
    public static IReadOnlyList<CadHierarchyNode> Spaces(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return BuildSpaces(document, []).Children;
    }

    /// <summary>Named layers as a classification axis.</summary>
    public static IReadOnlyList<CadHierarchyNode> Layers(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Layers
            .OrderBy(layer => layer.Name switch
            {
                CadClassificationAxes.HullLayerName => "0",
                CadClassificationAxes.DeckMinusOne => "1",
                CadClassificationAxes.DeckZero => "2",
                CadClassificationAxes.DeckPlusOne => "3",
                _ => "9" + layer.Name,
            }, StringComparer.OrdinalIgnoreCase)
            .Select(layer => new CadHierarchyNode
            {
                Id = "layer:" + layer.Id.ToString("N"),
                Name = string.IsNullOrWhiteSpace(layer.Name) ? layer.Id.ToString("N") : layer.Name,
                Kind = "layer",
                EntityIds = document.Entities.Where(entity => entity.LayerId == layer.Id).Select(entity => entity.Id).ToList(),
            })
            .ToArray();
    }

    /// <summary>Distinct tags as a classification axis.</summary>
    public static IReadOnlyList<CadHierarchyNode> Tags(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Entities
            .SelectMany(entity => entity.Tags ?? [])
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .Select(tag => new CadHierarchyNode
            {
                Id = "tag:" + tag,
                Name = tag,
                Kind = "tag",
                EntityIds = document.Entities
                    .Where(entity => CadClassification.HasTag(entity, tag))
                    .Select(entity => entity.Id)
                    .ToList(),
            })
            .ToArray();
    }

    public static CadHierarchyNode? Find(CadDocument document, string nameOrId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(nameOrId))
            return null;
        var key = nameOrId.Trim();
        var treeHit = Find(Build(document), key);
        if (treeHit is not null && treeHit.Kind is not "entity" and not "space")
            return treeHit;
        return FindAxis(Spaces(document), key)
            ?? FindAxis(Layers(document), key)
            ?? FindAxis(Tags(document), key)
            ?? treeHit;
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

    /// <summary>Y just under the ceiling of spaces on <paramref name="level"/>, for a sliced-top view.</summary>
    public static float? SliceElevation(CadDocument document, int level = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (LevelFloorElevation(document, level) is not { } floor)
            return null;

        var heights = document.Entities
            .Where(entity =>
                string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)
                && entity.Level == level
                && entity.Height > 0.4f)
            .Select(entity => entity.Height)
            .OrderBy(height => height)
            .ToArray();
        var room = heights.Length == 0 ? 2.6f : heights[heights.Length / 2];
        if (room > 3.4f)
            room = 2.8f;
        return floor + room * 0.92f;
    }

    /// <summary>Cutting plane through the visible solid height, used when spaces do not define a ceiling.</summary>
    public static float? SliceThroughModel(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var min = float.PositiveInfinity;
        var max = float.NegativeInfinity;
        foreach (var entity in document.Entities)
        {
            if (!entity.Visible || string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var point in CadVec.EnumerateWorldPoints(entity))
            {
                if (point.Y < min)
                    min = point.Y;
                if (point.Y > max)
                    max = point.Y;
            }
        }

        if (float.IsInfinity(min) || max - min < 1e-4f)
            return null;
        return min + (max - min) * 0.72f;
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
                if (entity is not null && !placed.Add(entity.Id))
                    continue;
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
                Name = CadClassificationAxes.UniqueSpaceName(document, space),
                Kind = "space",
                EntityId = space.Id,
                EntityIds = members.Select(entity => entity.Id).Distinct().ToList(),
            };
            if (!node.EntityIds.Contains(space.Id))
                node.EntityIds.Insert(0, space.Id);

            spaces.Children.Add(node);
        }

        return spaces;
    }

    private static void HoldUnplacedLeftovers(CadHierarchyNode nest, IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var leftovers = nest.Children
            .Where(child => child.Kind != "assembly")
            .ToList();
        if (leftovers.Count == 0)
            return;

        nest.Children.RemoveAll(child => child.Kind != "assembly");
        var unplaced = new CadHierarchyNode
        {
            Id = nest.Id + ":unplaced",
            Name = "Unplaced",
            Kind = "group",
        };
        unplaced.Children.AddRange(leftovers);
        nest.Children.Add(unplaced);
        GroupCrowdedHosts(unplaced, byId);
    }

    private static void NestByNameFamily(CadHierarchyNode node)
    {
        var parents = node.Children
            .Where(child => child.EntityId is not null && child.Name.Length >= 6)
            .OrderByDescending(child => child.Name.Length)
            .ToList();
        foreach (var parent in parents)
        {
            foreach (var child in node.Children.ToList())
            {
                if (ReferenceEquals(child, parent) || child.EntityId is null)
                    continue;
                if (!IsNameFamilyChild(parent.Name, child.Name))
                    continue;
                node.Children.Remove(child);
                parent.Children.Add(child);
            }
        }

        foreach (var child in node.Children)
            NestByNameFamily(child);
    }

    private static bool IsNameFamilyChild(string parent, string child) =>
        child.StartsWith(parent + "-", StringComparison.OrdinalIgnoreCase)
        || child.StartsWith(parent + " ", StringComparison.OrdinalIgnoreCase);

    private static void GroupRegistryHosts(
        CadHierarchyNode node,
        CadDocument document,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        foreach (var child in node.Children.ToList())
            GroupRegistryHosts(child, document, byId);

        var authored = node.Children
            .Where(child => child.Kind == "assembly" && child.EntityId is null)
            .ToList();
        var rest = node.Children
            .Where(child => child.Kind != "assembly" || child.EntityId is not null)
            .ToList();
        if (rest.Count <= 32)
            return;

        var groups = SplitRegistryCrowded(rest, document, byId);
        if (groups.Count <= 1)
            return;

        node.Children.Clear();
        node.Children.AddRange(authored);
        foreach (var group in groups)
        {
            var bucket = new CadHierarchyNode
            {
                Id = node.Id + ":" + group.Key,
                Name = group.Key,
                Kind = "group",
            };
            bucket.Children.AddRange(group.Children);
            node.Children.Add(bucket);
            GroupRegistryHosts(bucket, document, byId);
        }
    }

    private static List<(string Key, List<CadHierarchyNode> Children)> SplitRegistryCrowded(
        IReadOnlyList<CadHierarchyNode> rest,
        CadDocument document,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        _ = byId;
        var spaceNames = SpaceNameSet(document);
        for (var depth = 1; depth <= 8; depth++)
        {
            var tokenDepth = depth;
            var byName = Bucket(rest, child => FamilyToken(child.Name, tokenDepth, spaceNames));
            if (byName.Count > 1 && byName.Count(group => group.Children.Count == 1) * 2 <= byName.Count)
                return byName;
        }

        return ChunkByName(rest, 32);
    }

    private static HashSet<string> SpaceNameSet(CadDocument document) =>
        document.Entities
            .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            .Select(entity => entity.Name ?? "")
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static string FamilyToken(string? name, int depth, HashSet<string>? spaceNames = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Parts";
        var tokens = name.Split([' ', '-', '_', '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return name;
        var start = 0;
        if (tokens[0].Equals("outfit", StringComparison.OrdinalIgnoreCase)
            || tokens[0].Equals("mount", StringComparison.OrdinalIgnoreCase))
        {
            start = tokens.Length > 1 && tokens[1].Equals("outfit", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
        }

        while (spaceNames is not null && start < tokens.Length && IsSpaceFamilyToken(tokens, start, spaceNames))
            start++;
        var kept = tokens
            .Skip(start)
            .Where((token, index) => spaceNames is null || !IsSpaceFamilyToken(tokens, start + index, spaceNames))
            .Where(token => !token.Equals("LIGHTING", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (kept.Length == 0)
            kept = tokens;
        var take = System.Math.Min(depth, kept.Length);
        return string.Join(" ", kept.Take(take));
    }

    private static bool IsSpaceFamilyToken(string[] tokens, int start, HashSet<string> spaceNames)
    {
        var token = tokens[start];
        if (spaceNames.Contains(token))
            return true;
        if (start > 0 && spaceNames.Contains(tokens[start - 1] + "_" + token))
            return true;
        if (start + 1 < tokens.Length && spaceNames.Contains(token + "_" + tokens[start + 1]))
            return true;
        if (spaceNames.Any(name =>
                name.StartsWith(token + "_", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(token + "-", StringComparison.OrdinalIgnoreCase)))
            return true;
        return start > 0
            && int.TryParse(token, out _)
            && IsSpaceFamilyToken(tokens, start - 1, spaceNames);
    }

    private static void GroupCrowdedHosts(CadHierarchyNode node, IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        foreach (var child in node.Children.ToList())
            GroupCrowdedHosts(child, byId);

        var authored = node.Children
            .Where(child => child.Kind == "assembly" && child.EntityId is null)
            .ToList();
        var rest = node.Children
            .Where(child => child.Kind != "assembly" || child.EntityId is not null)
            .ToList();
        if (rest.Count <= 32)
            return;

        var groups = SplitCrowded(rest, byId);
        if (groups.Count <= 1)
            return;

        node.Children.Clear();
        node.Children.AddRange(authored);
        foreach (var group in groups)
        {
            var bucket = new CadHierarchyNode
            {
                Id = node.Id + ":" + group.Key,
                Name = group.Key,
                Kind = "group",
            };
            bucket.Children.AddRange(group.Children);
            node.Children.Add(bucket);
            GroupCrowdedHosts(bucket, byId);
        }
    }

    private static List<(string Key, List<CadHierarchyNode> Children)> SplitCrowded(
        IReadOnlyList<CadHierarchyNode> rest,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var sharedRoles = SharedRoles(rest, byId);
        var byRole = Bucket(rest, child => GroupLabel(child, byId, sharedRoles));
        if (byRole.Count > 1)
            return byRole;

        for (var depth = 1; depth <= 8; depth++)
        {
            var tokenDepth = depth;
            var byName = Bucket(rest, child => NameToken(child.Name, tokenDepth));
            if (byName.Count > 1)
                return byName;
        }

        return ChunkByName(rest, 32);
    }

    private static List<(string Key, List<CadHierarchyNode> Children)> Bucket(
        IReadOnlyList<CadHierarchyNode> rest,
        Func<CadHierarchyNode, string> keyOf) =>
        rest
            .GroupBy(keyOf, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.Key, group.OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase).ToList()))
            .ToList();

    private static string NameToken(string? name, int depth)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Parts";
        var tokens = name.Split([' ', '-', '_', '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return name;
        var take = System.Math.Min(depth, tokens.Length);
        return string.Join(" ", tokens.Take(take));
    }

    private static List<(string Key, List<CadHierarchyNode> Children)> ChunkByName(
        IReadOnlyList<CadHierarchyNode> rest,
        int size)
    {
        var ordered = rest.OrderBy(child => child.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var groups = new List<(string Key, List<CadHierarchyNode> Children)>();
        for (var start = 0; start < ordered.Count; start += size)
        {
            var slice = ordered.Skip(start).Take(size).ToList();
            var first = slice[0].Name;
            var last = slice[^1].Name;
            var key = string.Equals(first, last, StringComparison.OrdinalIgnoreCase)
                ? first
                : first + " … " + last;
            groups.Add((key, slice));
        }

        return groups;
    }

    private static HashSet<string> SharedRoles(
        IReadOnlyList<CadHierarchyNode> nodes,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            var role = RoleOfNode(node, byId);
            if (string.IsNullOrWhiteSpace(role))
                continue;
            counts[role] = counts.GetValueOrDefault(role) + 1;
        }

        return counts.Where(pair => pair.Value > 1).Select(pair => pair.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string GroupLabel(
        CadHierarchyNode node,
        IReadOnlyDictionary<Guid, CadEntity> byId,
        HashSet<string> sharedRoles)
    {
        var role = RoleOfNode(node, byId);
        if (!string.IsNullOrWhiteSpace(role) && sharedRoles.Contains(role))
            return role;
        if (node.EntityId is { } id && byId.TryGetValue(id, out var entity) && !string.IsNullOrWhiteSpace(entity.Kind))
            return entity.Kind;
        return string.IsNullOrWhiteSpace(node.Kind) ? "Parts" : node.Kind;
    }

    private static string RoleOfNode(CadHierarchyNode node, IReadOnlyDictionary<Guid, CadEntity> byId) =>
        node.EntityId is { } id && byId.TryGetValue(id, out var entity) ? RoleOf(entity) : "";

    private static void PlaceRemaining(
        CadDocument document,
        CadHierarchyNode nest,
        CadSemanticRegistry? registry,
        HashSet<Guid> placed,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var pending = document.Entities
            .Where(entity => !placed.Contains(entity.Id) && !IsSpace(entity))
            .ToList();
        if (pending.Count == 0)
            return;

        var owner = OwnerAssemblies(nest);
        var registered = owner.Keys.ToHashSet();
        var nodes = new Dictionary<Guid, CadHierarchyNode>();
        IndexEntityNodes(nest, nodes);
        var instanceHost = InstanceHost(document, nest, registry, byId);
        foreach (var entity in pending)
            owner[entity.Id] = ResolveHost(entity, nest, registry, owner, registered, instanceHost, byId, []);

        var pendingIds = pending.Select(entity => entity.Id).ToHashSet();
        var children = ChildMap(document, pendingIds, owner);
        foreach (var (memberId, instanceNode) in instanceHost)
        {
            if (instanceNode.EntityId != memberId)
                continue;
            placed.Add(memberId);
            nodes[memberId] = instanceNode;
            if (!children.TryGetValue(memberId, out var members))
                continue;
            foreach (var child in members.OrderBy(candidate => candidate, Comparer<CadEntity>.Create(CadHierarchyOrder.Compare)))
            {
                if (placed.Contains(child.Id))
                    continue;
                var childNode = BuildParentNode(child, children, placed);
                instanceNode.Children.Add(childNode);
                IndexEntityNodes(childNode, nodes);
            }
        }

        foreach (var entity in pending.OrderBy(candidate => candidate, Comparer<CadEntity>.Create(CadHierarchyOrder.Compare)))
        {
            if (placed.Contains(entity.Id) || !IsForestRoot(entity, pendingIds, owner))
                continue;
            var node = BuildParentNode(entity, children, placed);
            nodes[entity.Id] = node;
            IndexEntityNodes(node, nodes);
            var parentId = CadEntityOwnership.ParentOf(entity);
            if (parentId is { } parent
                && owner.TryGetValue(entity.Id, out var host)
                && owner.TryGetValue(parent, out var parentHost)
                && ReferenceEquals(host, parentHost)
                && nodes.TryGetValue(parent, out var parentNode))
            {
                parentNode.Children.Add(node);
                continue;
            }

            (owner.TryGetValue(entity.Id, out var fallback) ? fallback : nest).Children.Add(node);
        }
    }

    private static bool IsForestRoot(
        CadEntity entity,
        HashSet<Guid> pendingIds,
        IReadOnlyDictionary<Guid, CadHierarchyNode> owner)
    {
        var parent = CadEntityOwnership.ParentOf(entity);
        if (parent is null || !pendingIds.Contains(parent.Value))
            return true;
        return !owner.TryGetValue(entity.Id, out var host)
            || !owner.TryGetValue(parent.Value, out var parentHost)
            || !ReferenceEquals(host, parentHost);
    }

    private static Dictionary<Guid, CadHierarchyNode> OwnerAssemblies(CadHierarchyNode nest)
    {
        var owner = new Dictionary<Guid, CadHierarchyNode>();
        WalkOwners(nest, nest, owner);
        return owner;
    }

    private static void WalkOwners(
        CadHierarchyNode node,
        CadHierarchyNode assembly,
        Dictionary<Guid, CadHierarchyNode> owner)
    {
        var next = node.Kind == "assembly" ? node : assembly;
        if (node.EntityId is { } id)
            owner[id] = next;
        foreach (var child in node.Children)
            WalkOwners(child, next, owner);
    }

    private static void IndexEntityNodes(CadHierarchyNode node, Dictionary<Guid, CadHierarchyNode> nodes)
    {
        if (node.EntityId is { } id)
            nodes[id] = node;
        foreach (var child in node.Children)
            IndexEntityNodes(child, nodes);
    }

    private static Dictionary<Guid, CadHierarchyNode> InstanceHost(
        CadDocument document,
        CadHierarchyNode nest,
        CadSemanticRegistry? registry,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var map = new Dictionary<Guid, CadHierarchyNode>();
        if (document.Instances is not { Count: > 0 })
            return map;

        var definitions = (document.Definitions ?? [])
            .GroupBy(definition => definition.Id)
            .ToDictionary(group => group.Key, group => group.First());
        foreach (var instance in document.Instances.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
        {
            definitions.TryGetValue(instance.DefinitionId, out var definition);
            CadEntity? rootEntity = null;
            Guid? rootId = null;
            if (instance.RootMember is { } root && instance.Members.TryGetValue(root, out var resolvedRoot))
            {
                rootId = resolvedRoot;
                byId.TryGetValue(resolvedRoot, out rootEntity);
            }

            var host = HostForInstance(instance, definition, rootEntity, nest, registry, byId);
            var node = new CadHierarchyNode
            {
                Id = "instance:" + instance.Id.ToString("N"),
                Name = string.IsNullOrWhiteSpace(instance.Name) ? "Instance" : instance.Name,
                Kind = "assembly",
            };
            host.Children.Add(node);
            if (rootId is { } entityId)
            {
                node = new CadHierarchyNode
                {
                    Id = node.Id,
                    Name = node.Name,
                    Kind = "assembly",
                    EntityId = entityId,
                    EntityIds = [entityId],
                };
                host.Children[^1] = node;
            }

            foreach (var memberId in instance.Members.Values)
                map[memberId] = node;
        }

        return map;
    }

    private static CadHierarchyNode HostForInstance(
        CadInstance instance,
        CadDefinition? definition,
        CadEntity? root,
        CadHierarchyNode nest,
        CadSemanticRegistry? registry,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        if (registry is null)
            return nest;

        var label = $"{instance.Name} {definition?.Name}";
        var role = root is null ? "" : RoleOf(root);
        var rootName = root?.Name ?? "";
        if (ContainsAny(label, "Command chair", "Pilot station", "Owner lock")
            && FindAssembly(nest, registry, "Bridge fit-out", "FIT-BRIDGE", "Habitability and interior") is { } bridge)
            return bridge;
        if (IsLoadedCargo(role, label) || IsLoadedCargo(role, rootName))
            return LoadedCargoHost(nest, registry);
        if (IsHoldCatwalk(role, label) || IsHoldCatwalk(role, rootName))
            return HoldCatwalkHost(nest, registry);
        if (IsPalletJack(label) || IsPalletJack(rootName))
            return CargoLogisticsHost(nest, registry);
        if (IsCargoHandling(role, label) || IsCargoHandling(role, rootName))
            return CargoHandlingHost(nest, registry);
        if (root is not null && HostFor(root, nest, registry, byId) is { } matched)
            return matched;
        return nest;
    }

    private static CadHierarchyNode ResolveHost(
        CadEntity entity,
        CadHierarchyNode nest,
        CadSemanticRegistry? registry,
        IReadOnlyDictionary<Guid, CadHierarchyNode> owner,
        HashSet<Guid> registered,
        IReadOnlyDictionary<Guid, CadHierarchyNode> instanceHost,
        IReadOnlyDictionary<Guid, CadEntity> byId,
        HashSet<Guid> visiting)
    {
        if (owner.TryGetValue(entity.Id, out var known) && !registered.Contains(entity.Id))
            return known;
        if (instanceHost.TryGetValue(entity.Id, out var instance))
            return instance;
        if (HostFor(entity, nest, registry, byId) is { } matched)
        {
            if (matched.Kind == "assembly"
                && string.Equals(matched.Id, StructureId(nest, registry), StringComparison.OrdinalIgnoreCase)
                && RegisteredAncestor(entity, owner, registered, byId) is { } structureHost)
                return structureHost;
            return matched;
        }

        if (CadEntityOwnership.ParentOf(entity) is { } parent
            && byId.TryGetValue(parent, out var parentEntity)
            && visiting.Add(entity.Id))
        {
            if (registered.Contains(parent) && owner.TryGetValue(parent, out var registeredHost))
                return registeredHost;
            var inherited = ResolveHost(parentEntity, nest, registry, owner, registered, instanceHost, byId, visiting);
            visiting.Remove(entity.Id);
            return inherited;
        }

        return RegisteredAncestor(entity, owner, registered, byId) ?? nest;
    }

    private static string? StructureId(CadHierarchyNode nest, CadSemanticRegistry? registry)
    {
        if (registry is null)
            return null;
        return FindAssembly(nest, registry, "PhysicalStructure", "Physical structure")?.Id;
    }

    private static CadHierarchyNode? RegisteredAncestor(
        CadEntity entity,
        IReadOnlyDictionary<Guid, CadHierarchyNode> owner,
        HashSet<Guid> registered,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var current = entity;
        var guard = 0;
        while (guard++ < 32 && CadEntityOwnership.ParentOf(current) is { } parent && byId.TryGetValue(parent, out var next))
        {
            if (registered.Contains(parent) && owner.TryGetValue(parent, out var host))
                return host;
            current = next;
        }

        return null;
    }

    private static Dictionary<Guid, List<CadEntity>> ChildMap(
        CadDocument document,
        HashSet<Guid> pendingIds,
        IReadOnlyDictionary<Guid, CadHierarchyNode> owner)
    {
        return document.Entities
            .Where(entity => pendingIds.Contains(entity.Id))
            .Select(entity => (Entity: entity, Parent: CadEntityOwnership.ParentOf(entity)))
            .Where(item =>
                item.Parent is { } parent
                && pendingIds.Contains(parent)
                && owner.TryGetValue(item.Entity.Id, out var host)
                && owner.TryGetValue(parent, out var parentHost)
                && ReferenceEquals(host, parentHost))
            .GroupBy(item => item.Parent!.Value)
            .ToDictionary(items => items.Key, items => items.Select(item => item.Entity).ToList());
    }

    private static CadHierarchyNode? HostFor(
        CadEntity entity,
        CadHierarchyNode nest,
        CadSemanticRegistry? registry,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        _ = byId;
        if (registry is null)
            return nest;

        var role = RoleOf(entity);
        var kind = entity.Kind.ToLowerInvariant();
        var name = entity.Name ?? "";
        if (IsClosure(role, kind, name))
            return FindAssembly(nest, registry, "Closures", "Access and closures", "Hatches, doors and airlocks");
        if (IsPartition(role, kind, name))
            return FindAssembly(nest, registry, "PartitionGroup", "Partitions");
        if (IsLoadedCargo(role, name))
            return LoadedCargoHost(nest, registry);
        if (IsHoldCatwalk(role, name) || HasFlag(entity, "cargoCatwalk"))
            return HoldCatwalkHost(nest, registry);
        if (IsPalletJack(name))
            return CargoLogisticsHost(nest, registry);
        if (IsCargoHandling(role, name) || HasFlag(entity, "cargoRigging"))
            return CargoHandlingHost(nest, registry);
        if (IsEngineering(role, name))
            return FindAssembly(nest, registry, "Engineering fit-out", "ENG2 drive", "Machinery", "Engineering systems", "Machinery and equipment");
        if (IsOutfit(role, name))
            return OutfitHost(nest, registry, name);
        if (CadClassificationAxes.OwnerToken(name, FallbackOwnerTokens) is { } leftover
            && FindAssembly(nest, registry, CadClassificationAxes.OwnerDisplayName(leftover), CadClassificationAxes.OwnerAssemblyId(leftover)) is { } owned)
            return owned;
        if (kind is "reference" or "pressurevolume" || ContainsAny(role, "reference", "clearance"))
            return FindAssembly(nest, registry, "ReferenceGeometry", "Reference geometry");
        if (ContainsAny(role, "structure", "frame") || ContainsAny(name, "frame-", "deck-", "D3", "shell-", "ext-", "int-"))
            return FindAssembly(nest, registry, "Hull and decks", "PhysicalStructure", "Physical structure");
        return MatchRegistryText(entity, nest, registry);
    }

    private static CadHierarchyNode? MatchRegistryText(
        CadEntity entity,
        CadHierarchyNode nest,
        CadSemanticRegistry registry)
    {
        var text = $"{RoleOf(entity)} {entity.Name} {entity.Kind}";
        CadHierarchyNode? best = null;
        var bestLength = 0;
        foreach (var assembly in registry.Assemblies)
        {
            foreach (var token in new[] { assembly.Kind, assembly.DisplayName })
            {
                if (string.IsNullOrWhiteSpace(token) || token.Length < 4 || token.Length <= bestLength)
                    continue;
                if (!text.Contains(token, StringComparison.OrdinalIgnoreCase))
                    continue;
                var node = FindById(nest, assembly.Id);
                if (node is null)
                    continue;
                best = node;
                bestLength = token.Length;
            }
        }

        return best;
    }

    private static CadHierarchyNode LoadedCargoHost(CadHierarchyNode nest, CadSemanticRegistry registry) =>
        FindAssembly(nest, registry, "CargoStack")
        ?? FindAssembly(nest, registry, "Cargo and logistics")
        ?? nest;

    private static CadHierarchyNode CargoLogisticsHost(CadHierarchyNode nest, CadSemanticRegistry registry) =>
        FindAssembly(nest, registry, "Cargo and logistics")
        ?? nest;

    private static CadHierarchyNode HoldCatwalkHost(CadHierarchyNode nest, CadSemanticRegistry registry) =>
        EnsureChild(CargoLogisticsHost(nest, registry), "hold-catwalks", "Hold catwalks");

    private static CadHierarchyNode CargoHandlingHost(CadHierarchyNode nest, CadSemanticRegistry registry) =>
        EnsureChild(CargoLogisticsHost(nest, registry), "cargo-handling", "Cargo handling");

    private static CadHierarchyNode EnsureChild(CadHierarchyNode parent, string id, string name)
    {
        foreach (var child in parent.Children)
        {
            if (string.Equals(child.Id, id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
                return child;
        }

        var node = new CadHierarchyNode
        {
            Id = id,
            Name = name,
            Kind = "assembly",
        };
        parent.Children.Add(node);
        return node;
    }

    private static bool IsLoadedCargo(string role, string name) =>
        ContainsAny(role, "stowed", "freight", "loaded-cargo", "loaded cargo")
        || name.StartsWith("C40", StringComparison.OrdinalIgnoreCase)
        || ContainsAny(name, "freight container", "freight-container");

    private static bool IsHoldCatwalk(string role, string name) =>
        ContainsAny(role, "cargo-catwalk")
        || ContainsAny(name, "cargo-catwalk");

    private static bool IsPalletJack(string name) =>
        ContainsAny(name, "pallet-jack", "pallet jack");

    private static bool IsCargoHandling(string role, string name) =>
        ContainsAny(role, "goods-only", "cargo-rigging", "hold-rigging", "cargo handling")
        || ContainsAny(name, "pallet-lift", "hold-rigging", "cargo-winch");

    private static bool HasFlag(CadEntity entity, string key) =>
        entity.Properties is not null
        && entity.Properties.TryGetValue(key, out var value)
        && value.ValueKind is JsonValueKind.True;

    private static CadHierarchyNode? FindAssembly(
        CadHierarchyNode nest,
        CadSemanticRegistry registry,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            if (MatchAssembly(nest, registry, assembly =>
                    string.Equals(assembly.Kind, key, StringComparison.OrdinalIgnoreCase)) is { } byKind)
                return byKind;
            if (MatchAssembly(nest, registry, assembly =>
                    string.Equals(assembly.DisplayName, key, StringComparison.OrdinalIgnoreCase)) is { } byName)
                return byName;
            if (MatchAssembly(
                    nest,
                    registry,
                    assembly => string.Equals(assembly.System, key, StringComparison.OrdinalIgnoreCase),
                    preferHost: true) is { } bySystem)
                return bySystem;
        }

        return null;
    }

    private static CadHierarchyNode? MatchAssembly(
        CadHierarchyNode nest,
        CadSemanticRegistry registry,
        Func<CadSemanticAssembly, bool> match,
        bool preferHost = false)
    {
        CadSemanticAssembly? chosen = null;
        foreach (var assembly in registry.Assemblies)
        {
            if (!match(assembly) || FindById(nest, assembly.Id) is null)
                continue;
            if (!preferHost)
                return FindById(nest, assembly.Id);
            if (chosen is null
                || (HasChildAssembly(registry, assembly) && !HasChildAssembly(registry, chosen)))
                chosen = assembly;
        }

        return chosen is null ? null : FindById(nest, chosen.Id);
    }

    private static bool HasChildAssembly(CadSemanticRegistry registry, CadSemanticAssembly assembly) =>
        registry.Assemblies.Any(candidate =>
            string.Equals(candidate.ParentId, assembly.Id, StringComparison.OrdinalIgnoreCase));

    private static bool IsClosure(string role, string kind, string name) =>
        kind is "opening" or "airlock"
        || ContainsAny(role, "hinge", "hatch", "closure", "jamb", "gasket", "door", "airlock")
        || ContainsAny(name, "hatch", "airlock", "gasket", "door", "pressure-leaf", "pressure leaf")
        || IsDoorHardware(name);

    private static bool IsDoorHardware(string name)
    {
        if (name.Length < 4 || name[0] is not ('D' or 'd') || !char.IsDigit(name[1]))
            return false;
        var dash = name.IndexOf('-');
        return dash > 1
            && dash + 2 < name.Length
            && name[dash + 1] is 'P' or 'S' or 'p' or 's'
            && name[dash + 2] == '-';
    }

    private static bool IsPartition(string role, string kind, string name) =>
        kind is "wall"
        || name.StartsWith("w-", StringComparison.OrdinalIgnoreCase)
        || ContainsAny(name, "partition")
        || ContainsAny(role, "partition")
        || (ContainsAny(role, "wall")
            && !name.StartsWith("mount-outfit-", StringComparison.OrdinalIgnoreCase));

    private static bool IsEngineering(string role, string name) =>
        ContainsAny(role, "engineering", "technical", "machinery", "system", "visual-finish", "visual-refit")
        || name.StartsWith("ENG", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("sys-", StringComparison.OrdinalIgnoreCase)
        || ContainsAny(name, "outfit-ENG", "-ENG-", "ENG2", "outfit-FUEL");

    private static bool IsOutfit(string role, string name) =>
        ContainsAny(role, "outfit", "plinth", "furniture", "luminaire", "civilian", "arrangement", "fitout", "liner")
        || name.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("mount-outfit-", StringComparison.OrdinalIgnoreCase);

    private static CadHierarchyNode? OutfitHost(
        CadHierarchyNode nest,
        CadSemanticRegistry registry,
        string name)
    {
        var spaceNames = registry.Assemblies
            .Select(assembly => assembly.Id.StartsWith("FIT-", StringComparison.OrdinalIgnoreCase)
                ? assembly.Id["FIT-".Length..]
                : "")
            .Where(token => token.Length > 0)
            .ToArray();
        var token = CadClassificationAxes.OwnerToken(name, spaceNames.Length > 0 ? spaceNames : FallbackOwnerTokens);
        if (token is not null
            && FindAssembly(nest, registry, CadClassificationAxes.OwnerDisplayName(token), CadClassificationAxes.OwnerAssemblyId(token)) is { } owned)
            return owned;
        if (ContainsAny(name, "outfit-ENG", "-ENG-", "ENG2", "outfit-FUEL"))
            return FindAssembly(nest, registry, "Engineering fit-out", "ENG2 drive", "Machinery", "Engineering systems", "Machinery and equipment");
        if (ContainsAny(name, "outfit-HOLD", "-HOLD-"))
            return CargoLogisticsHost(nest, registry);
        if (ContainsAny(name, "AIRLOCK", "outfit-ACCESS", "STAIRS_", "ELEV_"))
            return FindAssembly(nest, registry, "Closures", "Access and closures", "Hatches, doors and airlocks");
        return FindAssembly(nest, registry, "Interior fit-out", "Habitability and interior", "Interior")
            ?? nest;
    }

    private static readonly string[] FallbackOwnerTokens =
    [
        "BRIDGE", "LOUNGE", "GALLEY", "INFIRMARY", "ENG", "FUEL", "HOLD",
        "CORR_P", "CORR_S", "STAIRS_P", "ELEV_S", "ACCESS", "CROSSING",
        "STORE_P1", "UTILITY_M1", "CREW_1", "CREW_2", "CREW_3", "CREW_4", "CREW_5",
        "PAX_1", "PAX_2", "PAX_3", "PAX_4", "PAX_5",
        "AIRLOCK_A_port", "AIRLOCK_A_stbd", "AIRLOCK_B_port", "AIRLOCK_B_stbd",
    ];

    private static CadHierarchyNode? FindById(CadHierarchyNode node, string id)
    {
        if (string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase))
            return node;
        foreach (var child in node.Children)
        {
            var hit = FindById(child, id);
            if (hit is not null)
                return hit;
        }

        return null;
    }

    private static string RoleOf(CadEntity entity)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("role", out var role)
            || role.ValueKind != JsonValueKind.String)
            return "";
        return role.GetString() ?? "";
    }

    private static bool ContainsAny(string text, params string[] keys) =>
        keys.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase));

    private static bool IsSpace(CadEntity entity) =>
        string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase);

    private static CadHierarchyNode BuildParentNode(
        CadEntity entity,
        IReadOnlyDictionary<Guid, List<CadEntity>> children,
        HashSet<Guid> placed)
    {
        placed.Add(entity.Id);
        var node = new CadHierarchyNode
        {
            Id = entity.Id.ToString("N"),
            Name = string.IsNullOrWhiteSpace(entity.Name) ? entity.Kind : entity.Name,
            Kind = children.ContainsKey(entity.Id) ? "assembly" : "entity",
            EntityId = entity.Id,
            EntityIds = [entity.Id],
        };
        if (!children.TryGetValue(entity.Id, out var kids))
            return node;
        foreach (var child in kids.OrderBy(candidate => candidate, Comparer<CadEntity>.Create(CadHierarchyOrder.Compare)))
        {
            if (placed.Contains(child.Id))
                continue;
            node.Children.Add(BuildParentNode(child, children, placed));
        }
        return node;
    }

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

    private static CadHierarchyNode? FindAxis(IReadOnlyList<CadHierarchyNode> axis, string nameOrId) =>
        axis.FirstOrDefault(node =>
            string.Equals(node.Id, nameOrId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(node.Name, nameOrId, StringComparison.OrdinalIgnoreCase)
            || node.Id.EndsWith(nameOrId, StringComparison.OrdinalIgnoreCase));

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

    private static void NestByOwnership(
        CadHierarchyNode root,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        var nodes = new Dictionary<Guid, CadHierarchyNode>();
        IndexEntityNodes(root, nodes);
        foreach (var entity in byId.Values)
        {
            if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                continue;
            if (CadEntityOwnership.ParentOf(entity) is not { } parentId)
                continue;
            if (!nodes.TryGetValue(entity.Id, out var child) || !nodes.TryGetValue(parentId, out var parent))
                continue;
            if (ReferenceEquals(child, parent) || ContainsNode(child, parent))
                continue;
            if (parent.Children.Contains(child))
                continue;
            if (!CadHierarchyEdit.HasUserParent(entity) && !SameAssembly(root, child, parent))
                continue;
            Detach(root, child);
            parent.Children.Add(child);
        }

        SortOwnedChildren(root, byId);
    }

    private static void SortOwnedChildren(
        CadHierarchyNode node,
        IReadOnlyDictionary<Guid, CadEntity> byId)
    {
        if (node.Children.Count > 1
            && node.Children.All(child => child.EntityId is { } id && byId.ContainsKey(id)))
        {
            node.Children.Sort((left, right) =>
                CadHierarchyOrder.Compare(byId[left.EntityId!.Value], byId[right.EntityId!.Value]));
        }

        foreach (var child in node.Children)
            SortOwnedChildren(child, byId);
    }

    private static bool SameAssembly(CadHierarchyNode root, CadHierarchyNode left, CadHierarchyNode right)
    {
        var leftHost = AssemblyOf(root, left);
        var rightHost = AssemblyOf(root, right);
        return leftHost is null || rightHost is null || ReferenceEquals(leftHost, rightHost);
    }

    private static CadHierarchyNode? AssemblyOf(CadHierarchyNode root, CadHierarchyNode node)
    {
        var path = new List<CadHierarchyNode>();
        if (!FindNodePath(root, node, path))
            return null;
        for (var i = path.Count - 1; i >= 0; i--)
        {
            if (path[i].Kind == "assembly")
                return path[i];
        }

        return null;
    }

    private static bool FindNodePath(CadHierarchyNode current, CadHierarchyNode target, List<CadHierarchyNode> path)
    {
        path.Add(current);
        if (ReferenceEquals(current, target))
            return true;
        foreach (var child in current.Children)
        {
            if (FindNodePath(child, target, path))
                return true;
        }

        path.RemoveAt(path.Count - 1);
        return false;
    }

    private static bool ContainsNode(CadHierarchyNode root, CadHierarchyNode candidate)
    {
        foreach (var child in root.Children)
        {
            if (ReferenceEquals(child, candidate) || ContainsNode(child, candidate))
                return true;
        }

        return false;
    }

    private static void Detach(CadHierarchyNode root, CadHierarchyNode child)
    {
        if (root.Children.Remove(child))
            return;
        foreach (var node in root.Children)
            Detach(node, child);
    }

    private static void CollectIds(CadHierarchyNode node)
    {
        foreach (var child in node.Children)
            CollectIds(child);

        var seen = new HashSet<Guid>(node.EntityIds);
        var ordered = new List<Guid>(node.EntityIds);
        if (node.EntityId is { } id && seen.Add(id))
            ordered.Add(id);
        foreach (var child in node.Children)
        {
            foreach (var entityId in child.EntityIds)
            {
                if (seen.Add(entityId))
                    ordered.Add(entityId);
            }
        }

        node.EntityIds.Clear();
        node.EntityIds.AddRange(ordered);
    }

    private static void PruneEmpty(CadHierarchyNode node)
    {
        foreach (var child in node.Children)
            PruneEmpty(child);
        node.Children.RemoveAll(child => child.Children.Count == 0 && child.EntityIds.Count == 0);
    }

    private static string Display(string? name, string fallback) =>
        string.IsNullOrWhiteSpace(name) ? fallback : name;

    private static string SpaceLabel(CadEntity space)
    {
        var name = string.IsNullOrWhiteSpace(space.Name) ? "space" : space.Name;
        return name;
    }
}
