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

    [Test]
    public async Task ContentsOfSpace_DoesNotPullNeighbourRoomsThroughSharedStructure()
    {
        var room = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "space",
            Name = "BRIDGE",
            Height = 3.2f,
            Points = [CadVec.Xyz(-4, 4.4f, 19.5f), CadVec.Xyz(4, 4.4f, 30.5f)],
        };
        var lounge = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "space",
            Name = "LOUNGE",
            Height = 3.2f,
            Points = [CadVec.Xyz(-4, 8f, 19.5f), CadVec.Xyz(4, 8f, 30.5f)],
        };
        var bulkhead = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "shared-bulkhead",
            Center = CadVec.Xyz(0, 6f, 19.5f),
            HalfExtents = CadVec.Xyz(4f, 1.6f, 0.08f),
            SpaceIds = [room.Id, lounge.Id],
        };
        var loungeWall = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "lounge-wall",
            Center = CadVec.Xyz(0, 9.6f, 22f),
            HalfExtents = CadVec.Xyz(3.8f, 1.5f, 0.08f),
            SpaceIds = [lounge.Id],
            ParentId = bulkhead.Id,
        };
        var roomHandle = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "bridge-handle",
            Center = CadVec.Xyz(0.2f, 5.4f, 19.6f),
            HalfExtents = CadVec.Xyz(0.04f, 0.04f, 0.04f),
            ParentId = bulkhead.Id,
        };
        var deckAbove = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "deck-above",
            Center = CadVec.Xyz(0, 7.99f, 25f),
            HalfExtents = CadVec.Xyz(3.9f, 0.02f, 5.4f),
        };
        var loungeStore = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "lounge-store",
            Center = CadVec.Xyz(1.2f, 8.6f, 25f),
            HalfExtents = CadVec.Xyz(0.4f, 0.4f, 0.4f),
            SpaceIds = [lounge.Id],
            ParentId = deckAbove.Id,
        };
        var document = new CadDocument
        {
            Entities = [room, lounge, bulkhead, loungeWall, roomHandle, deckAbove, loungeStore],
        };

        var ids = CadClassification.ContentsOfSpace(document, room);
        await Assert.That(ids.Contains(room.Id)).IsTrue();
        await Assert.That(ids.Contains(bulkhead.Id)).IsTrue();
        await Assert.That(ids.Contains(roomHandle.Id)).IsTrue();
        await Assert.That(ids.Contains(lounge.Id)).IsFalse();
        await Assert.That(ids.Contains(loungeWall.Id)).IsFalse();
        await Assert.That(ids.Contains(deckAbove.Id)).IsFalse();
        await Assert.That(ids.Contains(loungeStore.Id)).IsFalse();
    }

    [Test]
    public async Task RefreshMembership_CachesWholeObjectsInsideTheVolume()
    {
        var space = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "space",
            Name = "BRIDGE",
            Height = 3.2f,
            Points = [CadVec.Xyz(-4, 4.4f, 19.5f), CadVec.Xyz(4, 4.4f, 19.5f), CadVec.Xyz(4, 4.4f, 30.5f), CadVec.Xyz(-4, 4.4f, 30.5f)],
        };
        var chair = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "captain-chair",
            Points = [CadVec.Xyz(0, 5.2f, 25), CadVec.Xyz(0.3f, 0.4f, 0.3f)],
        };
        var hull = new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "ext-oml-hull",
            Points = [CadVec.Xyz(0, 5.2f, 25), CadVec.Xyz(20f, 4f, 30f)],
        };
        var document = new CadDocument { Entities = [space, chair, hull] };

        CadClassification.RefreshMembership(document);
        await Assert.That(chair.SpaceIds).Contains(space.Id);
        await Assert.That(hull.SpaceIds is null || hull.SpaceIds.Count == 0).IsTrue();
        await Assert.That(space.SpaceIds).Contains(space.Id);
    }
}
