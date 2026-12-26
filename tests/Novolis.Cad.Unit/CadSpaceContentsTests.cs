using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadSpaceContentsTests
{
    [Test]
    public async Task ContentsOfSpace_KeepsMembersAndVolumeSolids()
    {
        var space = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "space",
            Name = "ROOM",
            Height = 3.2f,
            Points = [CadVec.Xyz(-4, 4.4f, 19.5f), CadVec.Xyz(4, 4.4f, 30.5f)],
        };
        var member = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "tagged-chair",
            Center = CadVec.Xyz(20, 1, 0),
            HalfExtents = CadVec.Xyz(0.3f, 0.3f, 0.3f),
            SpaceIds = [space.Id],
        };
        var inside = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "untagged-console",
            Center = CadVec.Xyz(0, 5.2f, 25),
            HalfExtents = CadVec.Xyz(0.4f, 0.4f, 0.4f),
        };
        var child = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "console-button",
            Center = CadVec.Xyz(0.1f, 5.5f, 25),
            HalfExtents = CadVec.Xyz(0.05f, 0.05f, 0.05f),
            ParentId = inside.Id,
        };
        var hull = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "hull-plate",
            Center = CadVec.Xyz(0, 5.2f, 25),
            HalfExtents = CadVec.Xyz(20f, 4f, 30f),
        };
        var outside = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "cabin-bunk",
            Center = CadVec.Xyz(0, 5.2f, 8),
            HalfExtents = CadVec.Xyz(0.4f, 0.3f, 0.8f),
        };
        var bar = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "passing-bar",
            Center = CadVec.Xyz(0, 5.2f, 25),
            HalfExtents = CadVec.Xyz(0.08f, 0.08f, 3.2f),
        };
        var plate = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "floor-plate",
            Center = CadVec.Xyz(0, 4.5f, 25),
            HalfExtents = CadVec.Xyz(1.6f, 0.02f, 2.4f),
        };
        var document = new CadDocument { Entities = [space, member, inside, child, hull, outside, bar, plate] };

        var ids = CadClassification.ContentsOfSpace(document, space);
        await Assert.That(ids.Contains(space.Id)).IsTrue();
        await Assert.That(ids.Contains(member.Id)).IsTrue();
        await Assert.That(ids.Contains(inside.Id)).IsTrue();
        await Assert.That(ids.Contains(child.Id)).IsTrue();
        await Assert.That(ids.Contains(hull.Id)).IsFalse();
        await Assert.That(ids.Contains(outside.Id)).IsFalse();
        await Assert.That(ids.Contains(bar.Id)).IsFalse();
        await Assert.That(ids.Contains(plate.Id)).IsTrue();
    }
}
