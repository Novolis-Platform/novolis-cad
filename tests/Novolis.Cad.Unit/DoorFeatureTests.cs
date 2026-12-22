using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Blueprint;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;

namespace Novolis.Cad.Unit;

public sealed class DoorFeatureTests
{
    [Test]
    public async Task ClassicDoor_OneLeafSwingsNinetyDegrees()
    {
        var door = CadDoors.Classic("ENTRY", new Vector3(0, 0, 0), new Vector3(0.9f, 0, 0));
        CadDoors.Validate(door);
        await Assert.That(door.OpeningType).IsEqualTo("door");
        await Assert.That(door.Leaves!.Count).IsEqualTo(1);

        var leaf = door.Leaves[0];
        await Assert.That(leaf.Hand).IsEqualTo("left");
        await Assert.That(leaf.Swing.Axis[1]).IsEqualTo(1f);
        await Assert.That(leaf.Swing.MinDegrees).IsEqualTo(0f);
        await Assert.That(leaf.Swing.MaxDegrees).IsEqualTo(90f);

        var closed = CadLeafPose.Corners(leaf, 0f);
        await Assert.That(closed[4].X).IsEqualTo(0.9f).Within(1e-4f);
        await Assert.That(closed[4].Z).IsEqualTo(0f).Within(1e-4f);

        CadDoors.SetDegrees(door, 90f);
        var open = CadLeafPose.Corners(leaf);
        var travel = open[4] - CadVec.To(leaf.Hinge);
        await Assert.That(Vector3.Dot(Vector3.Normalize(travel), CadVec.To(leaf.Swing.Direction))).IsGreaterThan(0.95f);
        await Assert.That(MathF.Abs(open[4].Y)).IsLessThan(0.05f);

        CadDoors.SetDegrees(door, 140f);
        await Assert.That(leaf.Swing.Degrees).IsEqualTo(90f);

        var mesh = CadOpeningTessellator.TryTessellate(door);
        await Assert.That(mesh).IsNotNull();
        await Assert.That(mesh!.TriangleCount).IsEqualTo(12);

        var json = JsonSerializer.Serialize(door, CadJson.Options);
        var loaded = JsonSerializer.Deserialize<CadEntity>(json, CadJson.Options);
        await Assert.That(loaded!.Leaves!.Count).IsEqualTo(1);
        await Assert.That(loaded.Leaves[0].Swing.MaxDegrees).IsEqualTo(90f);
        await Assert.That(json).Contains("\"leaves\"");
        await Assert.That(json).Contains("\"maxDegrees\"");
    }

    [Test]
    public async Task FrenchDoor_TwoLeavesSwingOpposite()
    {
        var door = CadDoors.French("PATIO", new Vector3(0, 0, 0), new Vector3(1.6f, 0, 0));
        CadDoors.Validate(door);
        await Assert.That(door.Leaves!.Count).IsEqualTo(2);
        await Assert.That(door.Leaves[0].Hand).IsEqualTo("left");
        await Assert.That(door.Leaves[1].Hand).IsEqualTo("right");

        CadDoors.SetDegrees(door, 90f, 0);
        CadDoors.SetDegrees(door, 90f, 1);
        var left = CadLeafPose.Corners(door.Leaves[0]);
        var right = CadLeafPose.Corners(door.Leaves[1]);
        var leftTravel = left[4] - CadVec.To(door.Leaves[0].Hinge);
        var rightTravel = right[4] - CadVec.To(door.Leaves[1].Hinge);
        await Assert.That(Vector3.Dot(Vector3.Normalize(leftTravel), CadVec.To(door.Leaves[0].Swing.Direction))).IsGreaterThan(0.95f);
        await Assert.That(Vector3.Dot(Vector3.Normalize(rightTravel), CadVec.To(door.Leaves[1].Swing.Direction))).IsGreaterThan(0.95f);
        await Assert.That(MathF.Sign(leftTravel.Z)).IsEqualTo(MathF.Sign(rightTravel.Z));

        var mesh = CadOpeningTessellator.TryTessellate(door);
        await Assert.That(mesh!.TriangleCount).IsEqualTo(24);
    }

    [Test]
    public async Task BradleyRearRamp_BottomHingeDropsOutward()
    {
        var ramp = CadDoors.BradleyRearRamp("RAMP", new Vector3(-1.1f, 0, -3.2f), new Vector3(1.1f, 0, -3.2f));
        CadDoors.Validate(ramp);
        await Assert.That(ramp.OpeningType).IsEqualTo("ramp");
        await Assert.That(ramp.Leaves!.Count).IsEqualTo(1);

        var leaf = ramp.Leaves[0];
        await Assert.That(leaf.Hand).IsEqualTo("bottom");
        await Assert.That(MathF.Abs(leaf.Swing.Axis[1])).IsLessThan(1e-4f);
        await Assert.That(leaf.Height).IsEqualTo(1.68f);
        await Assert.That(leaf.Swing.MaxDegrees).IsEqualTo(90f);

        var closed = CadLeafPose.Corners(leaf, 0f);
        await Assert.That(closed[2].Y).IsEqualTo(1.68f).Within(1e-3f);

        CadDoors.SetDegrees(ramp, 90f);
        var open = CadLeafPose.Corners(leaf);
        await Assert.That(open[2].Y).IsLessThan(0.08f);
        var travel = open[2] - CadVec.To(leaf.Hinge);
        await Assert.That(Vector3.Dot(Vector3.Normalize(new Vector3(travel.X, 0, travel.Z)), CadVec.To(leaf.Swing.Direction))).IsGreaterThan(0.95f);

        var mesh = CadOpeningTessellator.TryTessellate(ramp);
        await Assert.That(mesh!.TriangleCount).IsEqualTo(12);

        var doc = new CadDocument { Name = "bradley" };
        CadVec.EnsureDefaultLayer(doc);
        ramp.LayerId = doc.Layers[0].Id;
        doc.Entities.Add(new CadEntity
        {
            Kind = "wall",
            Name = "HULL-AFT",
            LayerId = doc.Layers[0].Id,
            A = [-1.4f, 0, -3.2f],
            B = [1.4f, 0, -3.2f],
            Thickness = 0.08f,
            Height = 1.8f,
        });
        doc.Entities.Add(ramp);
        var blueprint = CadBlueprintProjector.FromCadDocument(doc);
        await Assert.That(blueprint.Openings.Single().Leaves!.Count).IsEqualTo(1);
        await Assert.That(blueprint.Openings.Single().Kind).IsEqualTo("ramp");
        var svg = CadBlueprintSheetSvg.ToMarkup(blueprint, blueprint.Sheets[0]);
        await Assert.That(svg).Contains("<svg");
    }
}
