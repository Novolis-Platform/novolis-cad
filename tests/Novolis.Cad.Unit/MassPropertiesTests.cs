using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class MassPropertiesTests
{
    [Test]
    public async Task SteelCube_ReportsVolumeMassAndSinksInFreshWater()
    {
        var session = CadSession.Create("cube");
        session.Add(Body.Box(1f, 1f, 1f, "cube"), "cube");
        session.Material("cube", "steel");

        var report = session.Measure("cube");
        await Assert.That(report.VolumeM3).IsEqualTo(1f).Within(0.02f);
        await Assert.That(report.AreaM2).IsEqualTo(6f).Within(0.05f);
        await Assert.That(report.MassKg).IsEqualTo(7850f).Within(160f);
        await Assert.That(report.WeightN).IsEqualTo(report.MassKg * CadMaterials.Gravity).Within(1f);
        await Assert.That(report.BuoyancyN).IsEqualTo(report.VolumeM3 * CadMaterials.FreshWaterDensity * CadMaterials.Gravity).Within(1f);
        await Assert.That(report.NetBuoyancyN).IsLessThan(0f);
        await Assert.That(report.Centroid[0]).IsEqualTo(0f).Within(0.02f);
        await Assert.That(report.Centroid[1]).IsEqualTo(0f).Within(0.02f);
        await Assert.That(report.Centroid[2]).IsEqualTo(0f).Within(0.02f);

        var body = session.Solid("cube");
        await Assert.That(body.Volume).IsEqualTo(1f).Within(0.02f);
        await Assert.That(body.Area).IsEqualTo(6f).Within(0.05f);
        await Assert.That(body.MassKg).IsEqualTo(7850f).Within(160f);
    }

    [Test]
    public async Task OakCube_FloatsInFreshWater()
    {
        var session = CadSession.Create("float");
        session.Add(Body.Box(1f, 1f, 1f, "block"), "block");
        session.Material("block", "oak");

        var report = session.Measure("block");
        await Assert.That(report.MassKg).IsEqualTo(700f).Within(20f);
        await Assert.That(report.NetBuoyancyN).IsGreaterThan(0f);
    }

    [Test]
    public async Task DensityProperty_OverridesNamedMaterial()
    {
        var session = CadSession.Create("override");
        session.Add(Body.Box(1f, 1f, 1f, "cube"), "cube");
        session.Material("cube", "steel");
        session.RequireRoot("cube").Properties = new Dictionary<string, JsonElement>
        {
            ["density"] = JsonSerializer.SerializeToElement(500f),
        };

        var report = session.Measure("cube");
        await Assert.That(report.DensityKgPerM3).IsEqualTo(500f).Within(1f);
        await Assert.That(report.MassKg).IsEqualTo(500f).Within(15f);
    }

    [Test]
    public async Task Bom_ListsPartsAndWritesCsv()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-bom-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var session = CadSession.Create("assembly");
            session.Add(Body.Box(1f, 1f, 1f, "steel"), "steel");
            session.Add(Body.Box(0.5f, 0.5f, 0.5f, "oak").Move(2f, 0f, 0f), "oak");
            session.Material("steel", "steel");
            session.Material("oak", "oak");
            session.RequireRoot("steel").Tags = ["hull"];
            session.RequireRoot("oak").Tags = ["fitout"];

            var bom = CadQuery.Bom(session.Document);
            await Assert.That(bom.Lines.Count).IsEqualTo(2);
            await Assert.That(bom.MassKg).IsGreaterThan(7800f);

            var hull = CadQuery.Bom(session.Document, new CadClassificationFilter { IncludeTags = ["hull"] });
            await Assert.That(hull.Lines.Count).IsEqualTo(1);
            await Assert.That(hull.Lines[0].Name).IsEqualTo("steel");

            var csv = Path.Combine(dir, "parts.csv");
            var json = Path.Combine(dir, "parts.json");
            session.ExportBom(csv);
            session.ExportBom(json);
            await Assert.That(File.ReadAllText(csv)).Contains("densityKgPerM3");
            await Assert.That(File.ReadAllText(csv)).Contains("steel");
            await Assert.That(File.ReadAllText(json)).Contains("\"massKg\"");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task PhysExport_UsesSteelMass()
    {
        var session = CadSession.Create("phys");
        session.Add(Body.Box(1f, 1f, 1f, "cube"), "cube");
        session.Material("cube", "steel");
        var phys = new CadPhysExporter().Build(session.Document);
        await Assert.That(phys.Colliders[0].Kind).IsEqualTo("box");
        await Assert.That(phys.Colliders[0].Body!.Mass).IsEqualTo(7850f).Within(1f);
    }

    [Test]
    public async Task PhysExport_UsesTriangleMeshForCutSolidAndStoredMesh()
    {
        var session = CadSession.Create("phys-mesh");
        var plate = Body.Box(0.080f, 0.060f, 0.010f, "plate");
        plate -= plate.Top.Extrude(Sketch.Circle(diameter: 0.008f), through: true);
        session.Add(plate, "plate");
        session.Material("plate", "steel");
        session.AddMesh(
            "scan",
            [new(0, 0, 0), new(0.1f, 0, 0), new(0, 0.1f, 0), new(0, 0, 0.1f)],
            [0, 1, 2, 0, 1, 3, 0, 2, 3, 1, 2, 3]);

        var phys = new CadPhysExporter().Build(session.Document);
        await Assert.That(phys.Colliders.Count).IsEqualTo(2);
        await Assert.That(phys.Colliders.All(c => c.Kind == "triangleMesh")).IsTrue();
        await Assert.That(phys.Colliders.All(c => c.MeshId is not null)).IsTrue();
        await Assert.That(phys.Meshes.Count).IsEqualTo(2);
        await Assert.That(phys.Meshes.All(m => m.Space == "world")).IsTrue();
        var plateCollider = phys.Colliders.Single(c =>
            session.Document.Entities.Any(e => e.Id == c.EntityId && e.Name == "plate"));
        await Assert.That(plateCollider.Body!.Mass).IsGreaterThan(0.3f);
        await Assert.That(plateCollider.Body.Mass).IsLessThan(0.45f);
    }
}
