using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge.Tessellation;

namespace Novolis.Cad.Unit;

public sealed class CadStatesTests
{
    [Test]
    public async Task DoorOpenPercent_ClampsToSweepAndPosesLeaf()
    {
        var doc = Document();
        var door = CadDoors.Classic("ENTRY", new Vector3(0, 0, 0), new Vector3(0.9f, 0, 0), maxDegrees: 90f);
        door.LayerId = doc.Layers[0].Id;
        doc.Entities.Add(door);

        var written = CadStates.Set(doc, door, CadStateKind.Open, 50f);
        await Assert.That(written).IsEqualTo(50f);
        await Assert.That(door.Leaves![0].Swing.Degrees).IsEqualTo(45f);
        await Assert.That(CadStates.Get(doc, door, CadStateKind.Open)).IsEqualTo(50f);

        CadStates.Set(doc, door, CadStateKind.Open, 140f);
        await Assert.That(door.Leaves[0].Swing.Degrees).IsEqualTo(90f);
        await Assert.That(MathF.Abs(CadLeafPose.Corners(door.Leaves[0])[4].Z)).IsGreaterThan(0.5f);
        await Assert.That(CadOpeningTessellator.TryTessellate(door)).IsNotNull();
        await Assert.That(CadStates.Require(doc, door, CadStateKind.Open).Kind).IsEqualTo(CadStateKind.Open);
    }

    [Test]
    public async Task SlidingDoor_UsesSlidePercent()
    {
        var doc = Document();
        var door = CadDoors.Sliding("POCKET", new Vector3(0, 0, 0), new Vector3(1.0f, 0, 0));
        door.LayerId = doc.Layers[0].Id;
        doc.Entities.Add(door);

        CadStates.Set(doc, door, CadStateKind.Slide, 25f);
        await Assert.That(door.Leaves![0].Swing.Percent).IsEqualTo(25f);
        CadStates.Set(doc, door, CadStateKind.Slide, -10f);
        await Assert.That(door.Leaves[0].Swing.Percent).IsEqualTo(0f);
    }

    [Test]
    public async Task ElevatorLightSpaceFillAndNamedStates_RoundTrip()
    {
        var doc = Document();
        var elevator = CadElevators.Shaft("LIFT", [new(0, 0, 0), new(2, 0, 0), new(2, 0, 2), new(0, 0, 2)], 0f, 6f);
        elevator.LayerId = doc.Layers[0].Id;
        var lamp = new CadEntity
        {
            Kind = CadEntityKinds.ToSchema(CadEntityKind.Light),
            Name = "BAY-LAMP",
            LayerId = doc.Layers[0].Id,
            Intensity = 40f,
            Properties = new() { [CadStateProperties.ToSchema(CadStateProperty.IntensityMax)] = JsonSerializer.SerializeToElement(80f) },
        };
        var space = new CadEntity
        {
            Kind = CadEntityKinds.ToSchema(CadEntityKind.Space),
            Name = "BAY",
            LayerId = doc.Layers[0].Id,
            Points = [[0, 0, 0], [4, 0, 0], [4, 0, 4], [0, 0, 4]],
            Height = 3f,
        };
        var itemA = Member("BAY-ITEM-A", space.Id, doc.Layers[0].Id);
        var itemB = Member("BAY-ITEM-B", space.Id, doc.Layers[0].Id);
        doc.Entities.AddRange([elevator, lamp, space, itemA, itemB]);

        CadStates.Set(doc, elevator, CadStateKind.Travel, 50f);
        await Assert.That(elevator.Travel!.Percent).IsEqualTo(50f);
        await Assert.That(elevator.Travel.Position()).IsEqualTo(3f);

        CadStates.Set(doc, lamp, CadStateKind.Dim, 25f);
        await Assert.That(lamp.Intensity).IsEqualTo(20f);
        CadStates.Set(doc, lamp, CadStateKind.Intensity, 200f);
        await Assert.That(lamp.Intensity).IsEqualTo(80f);
        CadStates.SetRgb(doc, lamp, 0.2f, 1.4f, -0.1f);
        await Assert.That(lamp.Color![0]).IsEqualTo(0.2f);
        await Assert.That(lamp.Color[1]).IsEqualTo(1f);
        await Assert.That(lamp.Color[2]).IsEqualTo(0f);
        await Assert.That(CadStates.Get(doc, lamp, CadColorChannel.Red)).IsEqualTo(0.2f);

        CadStates.Set(doc, space, CadStateKind.Fill, 50f);
        await Assert.That(itemA.Visible).IsTrue();
        await Assert.That(itemB.Visible).IsFalse();

        CadStates.Capture(doc, "half-bay");
        CadStates.Set(doc, space, CadStateKind.Fill, 100f);
        CadStates.Set(doc, elevator, CadStateKind.Travel, 100f);
        CadStates.Apply(doc, "half-bay");
        await Assert.That(elevator.Travel.Percent).IsEqualTo(50f);
        await Assert.That(itemB.Visible).IsFalse();
        await Assert.That(doc.States!.Current).IsEqualTo("half-bay");

        var json = JsonSerializer.Serialize(doc, CadJson.Options);
        var loaded = JsonSerializer.Deserialize<CadDocument>(json, CadJson.Options)!;
        await Assert.That(loaded.States!.Named!.ContainsKey("half-bay")).IsTrue();
        CadStates.Validate(loaded);
    }

    [Test]
    public async Task AuthoredLimitsAndMannequinPose_StayInsideRange()
    {
        var doc = Document();
        var door = CadDoors.Classic("ENTRY", new Vector3(0, 0, 0), new Vector3(0.9f, 0, 0), maxDegrees: 90f);
        door.LayerId = doc.Layers[0].Id;
        doc.Entities.Add(door);
        var figure = CadMannequinAuthoring.Add(doc, "Pilot");
        doc.States = new CadDocumentStates
        {
            Limits =
            [
                new CadStateLimit { Id = CadStates.Id(doc, door, CadStateKind.Open), Max = 40f },
            ],
        };

        CadStates.Set(doc, door, CadStateKind.Open, 100f);
        await Assert.That(CadStates.Get(doc, door, CadStateKind.Open)).IsEqualTo(40f);
        await Assert.That(door.Leaves![0].Swing.Degrees).IsEqualTo(36f);

        CadStates.Set(doc, figure, CadMannequinPose.Sit);
        await Assert.That(CadMannequin.PoseOf(figure)).IsEqualTo(CadMannequinPose.Sit);
        CadStates.Set(doc, figure, CadMannequinJoint.LeftKnee, 400f);
        var (min, max) = CadMannequinLimits.Range(CadMannequinJoint.LeftKnee);
        await Assert.That(CadMannequinAngles.FromEntity(figure)[CadMannequinJoint.LeftKnee]).IsEqualTo(max);
        CadStates.Set(doc, figure, CadMannequinJoint.LeftKnee, min - 20f);
        await Assert.That(CadMannequinAngles.FromEntity(figure)[CadMannequinJoint.LeftKnee]).IsEqualTo(min);
        CadStates.Set(doc, figure, CadStateKind.Height, 0.1f);
        await Assert.That(CadMannequin.HeightOf(figure)).IsEqualTo(CadMannequin.MinHeightMeters);
        CadStates.Validate(doc);
    }

    [Test]
    public async Task LeaflessHatchAndLuminaire_AreDiscoverableStates()
    {
        var doc = Document();
        var hatch = new CadEntity
        {
            Kind = "opening",
            Name = "FOREHATCH",
            OpeningType = "hatch",
            Height = 0.8f,
            LayerId = doc.Layers[0].Id,
            Tags = ["opening", "hatch", "closed"],
            Footprint = [[0.8f, 0f, 4.0f], [1.4f, 0f, 4.0f], [1.4f, 0f, 4.15f], [0.8f, 0f, 4.15f]],
        };
        var lamp = new CadEntity
        {
            Kind = CadEntityKinds.ToSchema(CadEntityKind.Box),
            Name = "outfit-ACCESS-light-1",
            LayerId = doc.Layers[0].Id,
            Intensity = 0f,
            Center = [0f, 2f, 0f],
            HalfExtents = [0.16f, 0.035f, 0.12f],
            Properties = new() { ["fitoutFunction"] = JsonSerializer.SerializeToElement("access trunk luminaire") },
        };
        doc.Entities.AddRange([hatch, lamp]);

        var hatchChannel = CadStates.Discover(doc).Single(channel => channel.Kind == CadStateKind.Open);
        await Assert.That(hatchChannel.Value).IsEqualTo(0f);
        CadStates.Set(doc, hatchChannel.Id, 100f);
        await Assert.That(hatch.Leaves!.Count).IsEqualTo(1);
        await Assert.That(CadDoors.OpenPercent(hatch.Leaves[0])).IsEqualTo(100f);

        var intensity = CadStates.Discover(doc).Single(channel => channel.Kind == CadStateKind.Intensity && channel.EntityId == lamp.Id);
        CadStates.Set(doc, intensity.Id, 40f);
        await Assert.That(lamp.Intensity).IsEqualTo(40f);
    }

    [Test]
    public async Task Session_SetStateTouchesDocument()
    {
        var session = CadSession.Create("states");
        var door = CadDoors.Classic("ENTRY", new Vector3(0, 0, 0), new Vector3(0.9f, 0, 0));
        door.LayerId = session.Document.Layers[0].Id;
        session.Document.Entities.Add(door);
        session.SetState(door, CadStateKind.Open, 100f);
        await Assert.That(door.Leaves![0].Swing.Degrees).IsEqualTo(90f);
        await Assert.That(session.States().Any(channel => channel.Kind == CadStateKind.Open)).IsTrue();
    }

    private static CadDocument Document()
    {
        var doc = new CadDocument { Name = "states" };
        CadVec.EnsureDefaultLayer(doc);
        return doc;
    }

    private static CadEntity Member(string name, Guid spaceId, Guid layerId) => new()
    {
        Kind = CadEntityKinds.ToSchema(CadEntityKind.Box),
        Name = name,
        LayerId = layerId,
        SpaceIds = [spaceId],
        Center = [1f, 0.5f, 1f],
        HalfExtents = [0.4f, 0.5f, 0.4f],
    };
}
