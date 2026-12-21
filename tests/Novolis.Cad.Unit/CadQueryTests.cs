using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge.Tessellation;

namespace Novolis.Cad.Unit;

public sealed class CadQueryTests
{
    [Test]
    public async Task PlateHole_WritesBooleanSubtractAndTopFace()
    {
        var plate = CadModel.Workplane("XZ")
            .Box(0.080f, 0.010f, 0.060f)
            .Faces(">Y");

        await Assert.That(plate.Origin.Y).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(plate.Selector).IsEqualTo(">Y");

        var solid = plate.Workplane().Hole(0.008f);
        var doc = solid.Document;
        await Assert.That(doc.Entities.Any(e => e.Kind == "box")).IsTrue();
        await Assert.That(doc.Entities.Any(e => e.Kind == "cylinder")).IsTrue();
        var boolean = doc.Entities.Single(e => e.Kind == "boolean");
        await Assert.That(boolean.Operation).IsEqualTo("subtract");

        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-query-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cadPath = Path.Combine(dir, "plate.cadjson");
            var stlPath = Path.Combine(dir, "plate.stl");
            solid.Save(cadPath);
            solid.ExportStl(stlPath);

            var loaded = CadQuery.Load(cadPath);
            await Assert.That(loaded.Entities.Count).IsEqualTo(doc.Entities.Count);
            var describe = CadQuery.Describe(loaded);
            await Assert.That(describe).Contains("boolean=1");
            var bounds = CadQuery.Bounds(loaded);
            await Assert.That(bounds.Size.X).IsEqualTo(0.080f).Within(1e-4f);
            await Assert.That(File.ReadAllText(stlPath)).Contains("facet normal");
            await Assert.That(CadStlWriter.Collect(loaded).TriangleCount).IsGreaterThan(0);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task RectExtrude_BecomesBox()
    {
        var model = CadModel.Workplane("XZ").Rect(0.04f, 0.02f).Extrude(0.01f);
        var box = model.Document.Entities.Single(e => e.Kind == "box");
        await Assert.That(box.HalfExtents![0]).IsEqualTo(0.02f).Within(1e-5f);
        await Assert.That(box.HalfExtents[1]).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(box.HalfExtents[2]).IsEqualTo(0.01f).Within(1e-5f);
    }

    [Test]
    public async Task CircleExtrude_BecomesCylinder()
    {
        var model = CadModel.Workplane("XY").Circle(0.01f).Extrude(0.02f);
        var cyl = model.Document.Entities.Single(e => e.Kind == "cylinder");
        await Assert.That(cyl.Radius).IsEqualTo(0.01f);
        await Assert.That(cyl.Height).IsEqualTo(0.02f);
    }

    [Test]
    public async Task ConeAndWedge_Tessellate()
    {
        var cone = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "cone",
            Center = [0, 0, 0],
            Radius = 1,
            Height = 2,
        });
        var wedge = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "wedge",
            Center = [0, 0, 0],
            HalfExtents = [1, 0.5f, 0.25f],
        });
        await Assert.That(cone).IsNotNull();
        await Assert.That(cone!.TriangleCount).IsGreaterThan(10);
        await Assert.That(wedge).IsNotNull();
        await Assert.That(wedge!.TriangleCount).IsGreaterThan(4);
    }

    [Test]
    public async Task CadScript_Run_WritesOutputs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-script-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            var stl = Path.Combine(dir, "plate.stl");
            var code = CadScript.Run(
                ["--out", cad, "--stl", stl],
                () => CadModel.Workplane("XZ").Box(0.08f, 0.01f, 0.06f).Model);
            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.Exists(cad)).IsTrue();
            await Assert.That(File.Exists(stl)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
