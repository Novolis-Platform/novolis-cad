using System.Security.Cryptography;
using System.Text;
using Novolis.Cad.Primitives;
using Novolis.Modeling;

namespace Novolis.Cad.SceneBridge;

/// <summary>
/// Nests bridged scene nodes under CAD ownership groups so the Object Manager
/// can show a Cinema 4D-style tree instead of a flat mesh dump.
/// </summary>
internal static class CadSceneHierarchy
{
    public static void Apply(SceneDocument doc, CadDocument cad, Guid rootId)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(cad);

        var present = doc.Nodes.Select(node => node.Id).ToHashSet();
        var placed = new HashSet<Guid>();
        var hierarchy = CadDocumentHierarchy.Build(cad);
        Place(doc, hierarchy, rootId, present, placed, documentRoot: true);

        var groups = doc.Nodes.OfType<GroupNode>().Count(group => group.Id != rootId);
        if (groups == 0)
            GroupByLayer(doc, cad, rootId);

        CollectLeftovers(doc, rootId);
        Folderize(doc, rootId, "Materials", node => node is MaterialNode);
        Folderize(doc, rootId, "Lights", node => node is LightNode);
        Folderize(doc, rootId, "Cameras", node => node is CameraNode);
    }

    public static Guid GroupId(string hierarchyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hierarchyId);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("novolis.cad.scene.group:" + hierarchyId));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static void Place(
        SceneDocument doc,
        CadHierarchyNode node,
        Guid parentId,
        HashSet<Guid> present,
        HashSet<Guid> placed,
        bool documentRoot)
    {
        if (node.EntityId is { } entityId && present.Contains(entityId) && doc.Find(entityId) is { } entityNode)
        {
            entityNode.ParentId = parentId;
            placed.Add(entityId);
            foreach (var child in node.Children)
                Place(doc, child, entityId, present, placed, documentRoot: false);
            return;
        }

        if (documentRoot || node.Kind is "document")
        {
            foreach (var child in node.Children)
                Place(doc, child, parentId, present, placed, documentRoot: false);
            PlaceMembers(doc, node, parentId, present, placed);
            return;
        }

        if (!HasPresentContent(node, present))
            return;

        var group = EnsureGroup(doc, parentId, node.Id, node.Name);
        foreach (var child in node.Children)
            Place(doc, child, group.Id, present, placed, documentRoot: false);
        PlaceMembers(doc, node, group.Id, present, placed);
    }

    private static void PlaceMembers(
        SceneDocument doc,
        CadHierarchyNode node,
        Guid parentId,
        HashSet<Guid> present,
        HashSet<Guid> placed)
    {
        foreach (var id in node.EntityIds)
        {
            if (!present.Contains(id) || placed.Contains(id) || doc.Find(id) is not { } member)
                continue;
            member.ParentId = parentId;
            placed.Add(id);
        }
    }

    private static bool HasPresentContent(CadHierarchyNode node, HashSet<Guid> present)
    {
        if (node.EntityId is { } id && present.Contains(id))
            return true;
        if (node.EntityIds.Any(present.Contains))
            return true;
        return node.Children.Any(child => HasPresentContent(child, present));
    }

    private static void GroupByLayer(SceneDocument doc, CadDocument cad, Guid rootId)
    {
        var layers = cad.Layers.ToDictionary(layer => layer.Id);
        var buckets = new Dictionary<string, List<SceneNode>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mesh in doc.Nodes.OfType<MeshNode>().Where(node => node.ParentId == rootId))
        {
            var entity = cad.Entities.FirstOrDefault(candidate => candidate.Id == mesh.Id);
            var name = "Unclassified";
            if (entity?.LayerId is { } layerId && layers.TryGetValue(layerId, out var layer)
                && !string.IsNullOrWhiteSpace(layer.Name))
            {
                name = layer.Name;
            }

            if (!buckets.TryGetValue(name, out var list))
            {
                list = [];
                buckets[name] = list;
            }

            list.Add(mesh);
        }

        if (buckets.Count <= 1)
            return;

        foreach (var (name, members) in buckets.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            var group = EnsureGroup(doc, rootId, "layer:" + name, name);
            foreach (var member in members)
                member.ParentId = group.Id;
        }
    }

    private static void CollectLeftovers(SceneDocument doc, Guid rootId)
    {
        var leftovers = doc.Nodes
            .Where(node => node.ParentId == rootId && node is MeshNode or GeneratorNode or ModifierNode or NullNode)
            .ToList();
        if (leftovers.Count == 0)
            return;
        if (!doc.Nodes.OfType<GroupNode>().Any(group => group.ParentId == rootId && group.Name is not "Materials" and not "Lights" and not "Cameras"))
            return;

        var group = EnsureGroup(doc, rootId, "unclassified", "Unclassified");
        foreach (var node in leftovers)
            node.ParentId = group.Id;
    }

    private static void Folderize(SceneDocument doc, Guid rootId, string name, Func<SceneNode, bool> match)
    {
        var members = doc.Nodes.Where(node => match(node) && node.ParentId == rootId).ToList();
        if (members.Count == 0)
            return;
        var group = EnsureGroup(doc, rootId, "folder:" + name, name);
        foreach (var member in members)
            member.ParentId = group.Id;
    }

    private static GroupNode EnsureGroup(SceneDocument doc, Guid parentId, string hierarchyId, string name)
    {
        var id = GroupId(hierarchyId);
        if (doc.Find(id) is GroupNode existing)
        {
            existing.Name = string.IsNullOrWhiteSpace(name) ? existing.Name : name;
            existing.ParentId = parentId;
            return existing;
        }

        var group = new GroupNode
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(name) ? "Group" : name,
            ParentId = parentId,
        };
        doc.Nodes.Add(group);
        return group;
    }
}
