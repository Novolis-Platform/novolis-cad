using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadHierarchyEditTests
{
    [Test]
    public async Task Reparent_NestsChildAndRejectsCycle()
    {
        var parent = Box("Crate");
        var child = Box("Lid");
        var document = Document(parent, child);

        CadHierarchyEdit.Reparent(document, [child.Id], parent.Id);
        await Assert.That(CadEntityOwnership.ParentOf(child)).IsEqualTo(parent.Id);

        var tree = CadDocumentHierarchy.Build(document);
        var crate = Find(tree, parent.Id);
        await Assert.That(crate).IsNotNull();
        await Assert.That(crate!.Children.Any(node => node.EntityId == child.Id)).IsTrue();

        await Assert.That(() => CadHierarchyEdit.Reparent(document, [parent.Id], child.Id))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Reorder_WritesSiblingOrder()
    {
        var a = Box("A");
        var b = Box("B");
        var c = Box("C");
        var document = Document(a, b, c);

        CadHierarchyEdit.Reorder(document, [c.Id], parentId: null, beforeId: a.Id);
        await Assert.That(c.Order).IsEqualTo(0);
        await Assert.That(a.Order).IsEqualTo(1);
        await Assert.That(b.Order).IsEqualTo(2);

        var names = CadDocumentHierarchy.Build(document).Children
            .Select(node => node.Name)
            .ToList();
        await Assert.That(names[0]).IsEqualTo("C");
        await Assert.That(names[1]).IsEqualTo("A");
    }

    [Test]
    public async Task MoveOut_LiftsChildToGrandparent()
    {
        var root = Box("Root");
        var group = Box("Group");
        var child = Box("Part");
        var document = Document(root, group, child);
        CadHierarchyEdit.Reparent(document, [group.Id], root.Id);
        CadHierarchyEdit.Reparent(document, [child.Id], group.Id);

        CadHierarchyEdit.MoveOut(document, [child.Id]);
        await Assert.That(CadEntityOwnership.ParentOf(child)).IsEqualTo(root.Id);
    }

    private static CadDocument Document(params CadEntity[] entities)
    {
        var document = new CadDocument { Name = "Hierarchy" };
        CadVec.EnsureDefaultLayer(document);
        foreach (var entity in entities)
            document.Entities.Add(entity.WithLayer(document));
        return document;
    }

    private static CadEntity Box(string name) => new()
    {
        Kind = "box",
        Name = name,
        Center = [0f, 0.5f, 0f],
        HalfExtents = [0.2f, 0.2f, 0.2f],
    };

    private static CadHierarchyNode? Find(CadHierarchyNode node, Guid id)
    {
        if (node.EntityId == id)
            return node;
        foreach (var child in node.Children)
        {
            if (Find(child, id) is { } match)
                return match;
        }

        return null;
    }
}
