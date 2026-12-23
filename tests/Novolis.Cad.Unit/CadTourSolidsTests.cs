using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.Rendering;

namespace Novolis.Cad.Unit;

public sealed class CadTourSolidsTests
{
    [Test]
    public async Task Remaining_KeepsHoledPlateAndDropsCutters()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate", [0.72f, 0.74f, 0.76f]);
        plate = plate.Top.Hole(0.008f);
        var solids = CadTourSolids.Remaining(plate.Document);
        await Assert.That(solids.Count).IsEqualTo(1);
        await Assert.That(solids[0].Indices.Length).IsGreaterThan(12);
        await Assert.That(solids[0].Color.X).IsEqualTo(184f).Within(1f);
        await Assert.That(plate.Document.Entities.Any(entity => entity.Id == solids[0].EntityId)).IsTrue();

        var scene = CadWalkthrough.Scene(plate.Document, (_, _) => 0xA4B7C0);
        await Assert.That(scene.Any(solid => solid.EntityId == solids[0].EntityId)).IsFalse();
    }

    [Test]
    public async Task DefaultRig_KeepsCamerasOutsideClipAndScalesLights()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        plate = plate.Top.Hole(0.008f);
        var solids = CadTourSolids.Remaining(plate.Document);
        var views = CadStillRig.DefaultViews(solids);
        var lights = CadStillRig.DefaultLights(solids);
        await Assert.That(views.Select(view => view.Name).ToArray()).IsEquivalentTo(["iso", "front", "top"]);
        await Assert.That(views.All(view => view.Eye != view.Target)).IsTrue();
        await Assert.That(views.All(view => (view.Eye - view.Target).Length() > 0.025f)).IsTrue();
        await Assert.That(lights.Length).IsEqualTo(2);
        await Assert.That(lights[0].Watts).IsGreaterThanOrEqualTo(3);
        await Assert.That(lights[0].Watts).IsLessThan(20);
        await Assert.That(CadStillRig.ParsePreset("Hero")).IsEqualTo(RenderPreset.Hero);
        await Assert.That(() => CadStillRig.ParsePreset("ultra")).Throws<ArgumentException>();
        await Assert.That(() => CadStillRig.DefaultViews(solids, ["side"])).Throws<ArgumentException>();
    }
}
