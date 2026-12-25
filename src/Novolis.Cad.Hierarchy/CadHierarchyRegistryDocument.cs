using Novolis.Cad.Primitives;

namespace Novolis.Cad.Hierarchy;

public sealed partial class CadHierarchyRegistry
{
    /// <summary>Builds a registry from document hierarchy, spaces, parents, and layers.</summary>
    public static CadHierarchyRegistry FromDocument(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var registry = new CadHierarchyRegistry();
        var tree = CadDocumentHierarchy.Build(document);
        registry.RootId = tree.Id;
        RegisterNode(registry, tree, parent: null);
        return registry;
    }

    private static void RegisterNode(CadHierarchyRegistry registry, CadHierarchyNode node, string? parent)
    {
        if (node.Kind is "part" or "entity")
        {
            var assembly = parent ?? registry.RootId;
            registry.RegisterPart(new CadHierarchyPart(
                PartId.Of(node.Id),
                AssemblyId.Of(assembly),
                node.Name,
                node.EntityId));
            foreach (var entityId in node.EntityIds)
                registry.AttachEntity(node.Id, entityId);
            return;
        }

        registry.RegisterAssembly(new CadHierarchyAssembly(
            AssemblyId.Of(node.Id),
            node.Name,
            parent is null ? null : AssemblyId.Of(parent)));
        foreach (var entityId in node.EntityIds)
            registry.AttachEntity(node.Id, entityId);

        foreach (var child in node.Children)
            RegisterNode(registry, child, node.Id);
    }
}
