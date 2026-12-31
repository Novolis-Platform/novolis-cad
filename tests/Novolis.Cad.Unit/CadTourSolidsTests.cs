using Novolis.Cad.Primitives;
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

    [Test]
    public async Task Remaining_KeepsHullMeshAndDropsShellPlates()
    {
        var document = new CadDocument { Name = "mesh-preview-tour" };
        var hull = new CadEntity
        {
            Kind = "mesh",
            Name = "ext-oml-hull",
            MeshVertices =
            [
                CadVec.Xyz(-0.5f, 0f, -0.5f),
                CadVec.Xyz(0.5f, 0f, -0.5f),
                CadVec.Xyz(0f, 0.8f, 0.5f),
            ],
            MeshIndices = [0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("outer hull (manufacturer OML)"),
            },
        };
        var panel = new CadEntity
        {
            Kind = "box",
            Name = "shell-panel-s0-e0",
            Center = [0f, 0.4f, 0f],
            HalfExtents = [0.45f, 0.4f, 0.45f],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["cadPartKind"] = System.Text.Json.JsonSerializer.SerializeToElement("ShellPanel"),
            },
        };
        document.Entities.Add(hull);
        document.Entities.Add(panel);

        var whole = CadTourSolids.Remaining(document);
        await Assert.That(whole.Select(solid => solid.EntityId)).Contains(hull.Id);
        await Assert.That(whole.Any(solid => solid.EntityId == panel.Id)).IsFalse();

        var isolated = CadTourSolids.Remaining(document, panel.Id);
        await Assert.That(isolated.Count).IsEqualTo(1);
        await Assert.That(isolated[0].EntityId).IsEqualTo(panel.Id);

        hull.Visible = false;
        var frame = new CadEntity
        {
            Kind = "box",
            Name = "FRAME-F0",
            Center = [0f, 0.4f, 0f],
            HalfExtents = [0.05f, 0.4f, 0.4f],
        };
        document.Entities.Add(frame);
        var hidden = CadTourSolids.Remaining(document);
        await Assert.That(hidden.Any(solid => solid.EntityId == panel.Id)).IsFalse();
        await Assert.That(hidden.Any(solid => solid.EntityId == frame.Id)).IsTrue();
    }

    [Test]
    public async Task Remaining_DrawsLookBearingShellPanelsInsteadOfTheHullProxy()
    {
        var document = new CadDocument { Name = "look-overlays" };
        var hull = new CadEntity
        {
            Kind = "mesh",
            Name = "ext-oml-hull",
            Material = "hull-steel",
            MeshVertices =
            [
                CadVec.Xyz(-0.5f, 0f, -0.5f),
                CadVec.Xyz(0.5f, 0f, -0.5f),
                CadVec.Xyz(0f, 0.8f, 0.5f),
            ],
            MeshIndices = [0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("outer hull (manufacturer OML)"),
            },
        };
        var panel = new CadEntity
        {
            Kind = "box",
            Name = "shell-panel-s0-e0",
            Center = [0f, 0.4f, 0f],
            HalfExtents = [0.45f, 0.4f, 0.45f],
            Coating = "hull-grey",
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["cadPartKind"] = System.Text.Json.JsonSerializer.SerializeToElement("ShellPanel"),
            },
        };
        document.Entities.Add(hull);
        document.Entities.Add(panel);

        var whole = CadTourSolids.Remaining(document);
        await Assert.That(whole.Any(solid => solid.EntityId == panel.Id)).IsTrue();
        await Assert.That(whole.Any(solid => solid.EntityId == hull.Id)).IsFalse();
    }

    [Test]
    public async Task Remaining_DrawsTheHullWhenTheHullCarriesTheLook()
    {
        var document = new CadDocument { Name = "hull-look" };
        var hull = new CadEntity
        {
            Kind = "mesh",
            Name = "ext-oml-hull",
            Coating = "hull-grey",
            MeshVertices =
            [
                CadVec.Xyz(-0.5f, 0f, -0.5f),
                CadVec.Xyz(0.5f, 0f, -0.5f),
                CadVec.Xyz(0f, 0.8f, 0.5f),
            ],
            MeshIndices = [0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("outer hull (manufacturer OML)"),
            },
        };
        var panel = new CadEntity
        {
            Kind = "box",
            Name = "shell-panel-s0-e0",
            Center = [0f, 0.4f, 0f],
            HalfExtents = [0.45f, 0.4f, 0.45f],
            Coating = "hull-grey",
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["cadPartKind"] = System.Text.Json.JsonSerializer.SerializeToElement("ShellPanel"),
            },
        };
        var mould = new CadEntity
        {
            Kind = "mesh",
            Name = "int-iml-hull",
            MeshVertices =
            [
                CadVec.Xyz(-0.4f, 0.05f, -0.4f),
                CadVec.Xyz(0.4f, 0.05f, -0.4f),
                CadVec.Xyz(0f, 0.7f, 0.4f),
            ],
            MeshIndices = [0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("inner mold line — interiors nest inside this"),
            },
        };
        document.Entities.Add(hull);
        document.Entities.Add(panel);
        document.Entities.Add(mould);

        var whole = CadTourSolids.Remaining(document);
        await Assert.That(whole.Any(solid => solid.EntityId == hull.Id)).IsTrue();
        await Assert.That(whole.Any(solid => solid.EntityId == mould.Id)).IsTrue();
        await Assert.That(whole.Any(solid => solid.EntityId == panel.Id)).IsFalse();

        var isolated = CadTourSolids.Remaining(document, panel.Id);
        await Assert.That(isolated.Count).IsEqualTo(1);
        await Assert.That(isolated[0].EntityId).IsEqualTo(panel.Id);
    }

    [Test]
    public async Task Remaining_DrawsVisualFinishThatCarriesAMaterial()
    {
        var document = new CadDocument { Name = "finish-material" };
        var hull = new CadEntity
        {
            Kind = "mesh",
            Name = "ext-oml-hull",
            MeshVertices =
            [
                CadVec.Xyz(-0.5f, 0f, -0.5f),
                CadVec.Xyz(0.5f, 0f, -0.5f),
                CadVec.Xyz(0f, 0.8f, 0.5f),
            ],
            MeshIndices = [0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("outer hull (manufacturer OML)"),
            },
        };
        var finish = new CadEntity
        {
            Kind = "box",
            Name = "ENG2 Wall finish seam fastener",
            Center = [0f, 0.4f, 0f],
            HalfExtents = [0.04f, 0.04f, 0.01f],
            Material = "anodized-aluminum",
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["role"] = System.Text.Json.JsonSerializer.SerializeToElement("visual-finish"),
            },
        };
        document.Entities.Add(hull);
        document.Entities.Add(finish);

        var whole = CadTourSolids.Remaining(document);
        await Assert.That(whole.Any(solid => solid.EntityId == finish.Id)).IsTrue();
        await Assert.That(whole.Any(solid => solid.EntityId == hull.Id)).IsFalse();
    }

    [Test]
    public async Task Remaining_DropsSpaceVolumesUnlessIsolated()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate", [0.72f, 0.74f, 0.76f]);
        var space = new CadEntity
        {
            Kind = "space",
            Name = "FUEL",
            Level = 0,
            Height = 2.4f,
            Points = [CadVec.Xz(0, 0), CadVec.Xz(4, 0), CadVec.Xz(4, 3), CadVec.Xz(0, 3)],
        };
        plate.Document.Entities.Add(space);

        var whole = CadTourSolids.Remaining(plate.Document);
        await Assert.That(whole.Any(solid => solid.EntityId == space.Id)).IsFalse();
        await Assert.That(whole.Count).IsEqualTo(1);

        var isolated = CadTourSolids.Remaining(plate.Document, space.Id);
        await Assert.That(isolated.Count).IsEqualTo(1);
        await Assert.That(isolated[0].EntityId).IsEqualTo(space.Id);
    }

    [Test]
    public async Task Remaining_ClipsSolidsAtTheOverheadPlane()
    {
        var wall = Body.Box(0.20f, 0.08f, 2.40f, "bulkhead", [0.72f, 0.74f, 0.76f]);
        var open = CadTourSolids.Remaining(wall.Document).Single();
        var clipped = CadTourSolids.Remaining(wall.Document, clipY: 1.0f).Single();
        await Assert.That(open.Vertices.Max(vertex => vertex.Y)).IsGreaterThan(1.1f);
        await Assert.That(clipped.Vertices.Max(vertex => vertex.Y)).IsLessThanOrEqualTo(1.0f + 1e-3f);
        await Assert.That(clipped.Vertices.Min(vertex => vertex.Y)).IsLessThan(0.2f);
    }
}
