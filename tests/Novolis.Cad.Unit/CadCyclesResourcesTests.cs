using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadCyclesResourcesTests
{
    [Test]
    public async Task Translate_UsesCatalogFinishAndLampIntensity()
    {
        var session = CadSession.Create("lamp");
        session.Add(Body.Box(0.30f, 0.02f, 0.40f, "panel", [0.95f, 0.93f, 0.86f]), "panel");
        var panel = session.RequireRoot("panel");
        panel.Material = "diffuser";
        panel.Intensity = 48f;
        panel.LightType = "area";
        panel.Color = [0.2f, 0.4f, 0.9f];

        var shapes = new CadShapesDocument
        {
            Shapes =
            [
                new CadCatalogShape
                {
                    Name = "diffuser",
                    Extensions = new CadShapeExtensions
                    {
                        Material = new CadMaterialExtension
                        {
                            Preset = "diffuser",
                            Albedo = [0.95f, 0.93f, 0.86f],
                            Roughness = 0.31f,
                            Metalness = 0f,
                            Density = 1200f,
                            Emission = 5f,
                            Surface = "Frosted diffuser",
                        },
                    },
                },
            ],
        };
        CadMaterialLibrary.Bind(session.Document, shapes);

        var resources = CadCyclesResources.Translate(session.Document);
        await Assert.That(resources.Solids.Count).IsEqualTo(1);
        await Assert.That(resources.Lights.Count).IsEqualTo(1);
        await Assert.That(resources.Lights[0].Watts).IsEqualTo(48d);
        await Assert.That(resources.Lights[0].Tint.X).IsEqualTo(0.2f);
        await Assert.That(resources.Lights[0].Tint.Y).IsEqualTo(0.4f);
        await Assert.That(resources.Lights[0].Tint.Z).IsEqualTo(0.9f);
        var finish = resources.Finish(resources.Solids[0]);
        await Assert.That(finish.Emission).IsEqualTo(5d);
        await Assert.That(finish.Roughness).IsEqualTo((double)0.31f);
        await Assert.That(CadMaterials.DensityOf(session.Document, panel)).IsEqualTo(1200f);
    }

    [Test]
    public async Task Translate_GlassFinishKeepsTransmissionAndIor()
    {
        var session = CadSession.Create("glass");
        session.Add(Body.Box(0.20f, 0.20f, 0.20f, "pane", [0.64f, 0.77f, 0.82f]), "pane");
        session.RequireRoot("pane").Material = "Glass";
        CadMaterialLibrary.Bind(session.Document, null);

        var resources = CadCyclesResources.Translate(session.Document);
        var finish = resources.Finish(resources.Solids[0]);
        await Assert.That(finish.Transmission).IsGreaterThan(0.8d);
        await Assert.That(finish.Ior).IsGreaterThan(1.4d);
        await Assert.That(finish.Alpha).IsLessThan(0.4d);
    }

    [Test]
    public async Task Translate_BakesFaceDecalsIntoTheFinish()
    {
        var session = CadSession.Create("decal-finish");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f);
        var resources = CadCyclesResources.Translate(session.Document);
        var finish = resources.Finish(resources.Solids[0]);
        await Assert.That(finish.Texture).IsNotNull();
        await Assert.That(File.Exists(finish.Texture)).IsTrue();
        await Assert.That(finish.UV).IsNotNull();
        await Assert.That(finish.Decal).IsTrue();
    }

    [Test]
    public async Task Translate_AppliesEntityCoatingOverStockMaterial()
    {
        var session = CadSession.Create("coated-finish");
        session.Add(Body.Box(0.20f, 0.10f, 0.04f, "panel"), "panel");
        var entity = session.Document.Entities.Single(item => item.Name == "panel");
        entity.Material = "steel";
        entity.Coating = "hull-grey";
        CadMaterialLibrary.Bind(session.Document, null);
        CadMaterialLibrary.For(session.Document).EnsureCoating("hull-grey");

        var resources = CadCyclesResources.Translate(session.Document);
        var finish = resources.Finish(resources.Solids[0]);
        var shade = CadLook.Shade(session.Document, entity, System.Numerics.Vector3.UnitY);
        await Assert.That(finish.Surface).IsEqualTo(shade.Surface);
        await Assert.That(resources.Solids[0].Color.X).IsEqualTo(System.Math.Clamp(MathF.Round(shade.Albedo[0] * 255f), 0f, 255f));
    }
}
