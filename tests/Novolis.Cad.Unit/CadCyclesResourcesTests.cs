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
}
