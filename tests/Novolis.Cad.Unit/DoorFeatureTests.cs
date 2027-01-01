using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Blueprint;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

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
        await Assert.That(door.Properties!["clearWidth"].GetDouble()).IsEqualTo(0.9).Within(0.0001);
        await Assert.That(door.Properties["clearHeight"].GetDouble()).IsEqualTo(2.1).Within(0.0001);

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

    [Test]
    public async Task SingleSlidingDoor_LeafParksBesideOpening()
    {
        var door = CadDoors.Sliding("POCKET", new Vector3(0, 0, 0), new Vector3(1.0f, 0, 0), hand: "left");
        CadDoors.Validate(door);
        await Assert.That(door.OpeningType).IsEqualTo("sliding");
        await Assert.That(door.Leaves!.Count).IsEqualTo(1);
        await Assert.That(door.Leaves[0].Swing.IsSlide).IsTrue();
        await Assert.That(door.Leaves[0].Swing.TravelMeters).IsEqualTo(1.0f);

        var closed = CadLeafPose.Corners(door.Leaves[0], percent: 0f);
        await Assert.That(closed[0].X).IsEqualTo(0f).Within(1e-4f);

        CadDoors.SetPercent(door, 100f);
        var open = CadLeafPose.Corners(door.Leaves[0]);
        await Assert.That(open[0].X).IsEqualTo(-1.0f).Within(1e-4f);
        await Assert.That(open[4].X).IsEqualTo(0f).Within(1e-4f);

        CadDoors.SetPercent(door, 140f);
        await Assert.That(door.Leaves[0].Swing.Percent).IsEqualTo(100f);

        var mesh = CadOpeningTessellator.TryTessellate(door);
        await Assert.That(mesh!.TriangleCount).IsEqualTo(12);
    }

    [Test]
    public async Task DoubleSlidingDoor_LeavesParkOpposite()
    {
        var door = CadDoors.DoubleSliding("PATIO-SLIDE", new Vector3(0, 0, 0), new Vector3(2.0f, 0, 0));
        CadDoors.Validate(door);
        await Assert.That(door.Leaves!.Count).IsEqualTo(2);

        CadDoors.SetPercent(door, 100f, 0);
        CadDoors.SetPercent(door, 100f, 1);
        var left = CadLeafPose.Corners(door.Leaves[0]);
        var right = CadLeafPose.Corners(door.Leaves[1]);
        await Assert.That(left[0].X).IsEqualTo(-1.0f).Within(1e-4f);
        await Assert.That(right[0].X).IsEqualTo(2.0f).Within(1e-4f);
        await Assert.That(left[4].X).IsLessThan(0.05f);
        await Assert.That(right[4].X).IsGreaterThan(1.95f);

        var mesh = CadOpeningTessellator.TryTessellate(door);
        await Assert.That(mesh!.TriangleCount).IsEqualTo(24);
    }

    [Test]
    public async Task Elevator_TravelPercentMovesCarBetweenStops()
    {
        var elevator = CadElevators.Shaft(
            "LIFT",
            [new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(2, 0, 2), new Vector3(0, 0, 2)],
            minY: 0f,
            maxY: 9f,
            percent: 0f);
        CadElevators.Validate(elevator);
        await Assert.That(elevator.Travel!.Position()).IsEqualTo(0f).Within(1e-4f);

        CadElevators.SetPercent(elevator, 50f);
        await Assert.That(elevator.Travel.Percent).IsEqualTo(50f);
        await Assert.That(elevator.Travel.Position()).IsEqualTo(4.5f).Within(1e-4f);
        await Assert.That(elevator.Center![1]).IsEqualTo(4.5f).Within(1e-4f);

        CadElevators.SetPercent(elevator, 140f);
        await Assert.That(elevator.Travel.Percent).IsEqualTo(100f);
        await Assert.That(elevator.Travel.Position()).IsEqualTo(9f).Within(1e-4f);

        var mesh = CadElevatorTessellator.TryTessellate(elevator);
        await Assert.That(mesh).IsNotNull();
        await Assert.That(mesh!.Vertices.Min(v => v.Y)).IsEqualTo(9f).Within(1e-3f);

        var json = JsonSerializer.Serialize(elevator, CadJson.Options);
        var loaded = JsonSerializer.Deserialize<CadEntity>(json, CadJson.Options);
        await Assert.That(loaded!.Travel!.Percent).IsEqualTo(100f);
        await Assert.That(json).Contains("\"travel\"");
        await Assert.That(json).Contains("\"percent\"");
    }

    [Test]
    public async Task Opening_PoseUsesFootprintAndMoveKeepsClearSize()
    {
        var door = CadDoors.Classic("ENTRY", new Vector3(0, 0, 0), new Vector3(0.9f, 0, 0));
        await Assert.That(CadWorkFrame.TryPose(door, out var pose)).IsTrue();
        await Assert.That(pose[0]).IsEqualTo(0.45f).Within(0.03f);
        await Assert.That(CadDoors.TryClearSize(door, out var width, out var height)).IsTrue();
        await Assert.That(width).IsEqualTo(0.9f).Within(1e-4f);
        await Assert.That(height).IsEqualTo(2.1f).Within(1e-4f);

        CadVec.TranslateEntity(door, 1f, 0.2f, -0.5f);
        await Assert.That(CadWorkFrame.TryPose(door, out var moved)).IsTrue();
        await Assert.That(moved[0]).IsEqualTo(pose[0] + 1f).Within(1e-4f);
        await Assert.That(moved[1]).IsEqualTo(pose[1] + 0.2f).Within(1e-4f);
        await Assert.That(moved[2]).IsEqualTo(pose[2] - 0.5f).Within(1e-4f);
        await Assert.That(door.Leaves![0].Hinge[0]).IsEqualTo(1f).Within(1e-4f);

        await Assert.That(CadFeatureAuthoring.TrySetSize(door, "clearwidth", 1.2f)).IsTrue();
        await Assert.That(CadDoors.TryClearSize(door, out var wider, out _)).IsTrue();
        await Assert.That(wider).IsEqualTo(1.2f).Within(1e-4f);
        await Assert.That(CadFeatureAuthoring.TrySetSize(door, "clearheight", 2.0f)).IsTrue();
        await Assert.That(CadDoors.TryClearSize(door, out _, out var shorter)).IsTrue();
        await Assert.That(shorter).IsEqualTo(2.0f).Within(1e-4f);
    }

    [Test]
    public async Task LeaflessHatch_EnsureLeavesMakesAnOperableLid()
    {
        var hatch = new CadEntity
        {
            Kind = "opening",
            Name = "FOREHATCH",
            OpeningType = "hatch",
            Height = 0.8f,
            Thickness = 0.04f,
            Tags = ["opening", "hatch", "closed"],
            Footprint = [[0.8f, 0f, 4.0f], [1.4f, 0f, 4.0f], [1.4f, 0f, 4.15f], [0.8f, 0f, 4.15f]],
        };

        await Assert.That(CadDoors.EnsureLeaves(hatch)).IsTrue();
        await Assert.That(hatch.Leaves!.Count).IsEqualTo(1);
        await Assert.That(CadDoors.OpenPercent(hatch.Leaves[0])).IsEqualTo(0f);
        CadDoors.SetOpenPercent(hatch, 100f);
        await Assert.That(CadDoors.OpenPercent(hatch.Leaves[0])).IsEqualTo(100f);
        await Assert.That(CadOpeningTessellator.TryTessellate(hatch)).IsNotNull();
    }
}
