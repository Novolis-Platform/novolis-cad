using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;

namespace Novolis.Cad.Unit;

public sealed class CadMaterialLibraryTests
{
    [Test]
    public async Task EvaluateMeshRgb_UsesAlbedoAndLambertOnly()
    {
        var material = new CadResolvedMaterial
        {
            Albedo = [0.8f, 0.4f, 0.2f],
            Roughness = 0.04f,
            Metalness = 1f,
            Coat = 1f,
            Sheen = 1f,
            Transmission = 0.9f,
        };
        CadMaterialShade.EvaluateMeshRgb(material, Vector3.UnitY, Vector3.UnitY, out var r, out var g, out var b);
        await Assert.That(r).IsEqualTo(0.8f);
        await Assert.That(g).IsEqualTo(0.4f);
        await Assert.That(b).IsEqualTo(0.2f);

        CadMaterialShade.EvaluateRgb(material, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, out var pr, out var pg, out var pb);
        await Assert.That(pr).IsNotEqualTo(r);
        _ = pg;
        _ = pb;
    }

    [Test]
    public async Task Resolve_SteelPreset_HasMetalFinish()
    {
        var document = new CadDocument();
        var entity = new CadEntity { Kind = "box", Material = "Steel" };
        var resolved = CadMaterialLibrary.For(document).Resolve(entity);
        await Assert.That(resolved.Name).IsEqualTo("Steel");
        await Assert.That(resolved.Metalness).IsGreaterThan(0.8f);
        await Assert.That(resolved.Roughness).IsLessThan(0.35f);
        await Assert.That(resolved.Density).IsEqualTo(7850f);
        await Assert.That(resolved.RecipeId).IsEqualTo("cad.stock.steel");
    }

    [Test]
    public async Task Resolve_PlasticAndAluminum_Differ()
    {
        var document = new CadDocument();
        var library = CadMaterialLibrary.For(document);
        var plastic = library.Resolve(new CadEntity { Material = "Plastic" });
        var aluminum = library.Resolve(new CadEntity { Material = "Aluminum" });
        await Assert.That(plastic.Metalness).IsLessThan(0.1f);
        await Assert.That(aluminum.Metalness).IsGreaterThan(0.8f);
        await Assert.That(plastic.Albedo[2]).IsGreaterThan(plastic.Albedo[0]);
    }

    [Test]
    public async Task Resolve_IndustrialYellow_IsPaintNotMetal()
    {
        var document = new CadDocument();
        var yellow = CadMaterialLibrary.For(document).Resolve(new CadEntity { Material = "Industrial-yellow" });
        await Assert.That(yellow.Metalness).IsLessThan(0.2f);
        await Assert.That(yellow.Albedo[0]).IsGreaterThan(0.85f);
        await Assert.That(yellow.Albedo[1]).IsGreaterThan(0.65f);
        await Assert.That(yellow.Density).IsEqualTo(0f);
        await Assert.That(yellow.CoatingRecipeId).IsEqualTo("cad.coating.industrial-yellow");
    }

    [Test]
    public async Task Resolve_CatalogOverridesPreset()
    {
        var document = new CadDocument();
        CadMaterialLibrary.Bind(document, new CadShapesDocument
        {
            Shapes =
            [
                new CadCatalogShape
                {
                    Name = "Steel",
                    Extensions = new CadShapeExtensions
                    {
                        Material = new CadMaterialExtension
                        {
                            Preset = "Steel",
                            Albedo = [0.1f, 0.2f, 0.3f],
                            Roughness = 0.11f,
                            Metalness = 0.22f,
                            Density = 7000f,
                        },
                    },
                },
            ],
        });
        var resolved = CadMaterialLibrary.For(document).Resolve(new CadEntity { Material = "Steel" });
        await Assert.That(resolved.Albedo[0]).IsEqualTo(0.1f);
        await Assert.That(resolved.Roughness).IsEqualTo(0.11f);
        await Assert.That(resolved.Metalness).IsEqualTo(0.22f);
        await Assert.That(resolved.Density).IsEqualTo(7000f);
    }

    [Test]
    public async Task Resolve_CatalogCoating_KeepsStockDensity()
    {
        var document = new CadDocument();
        CadMaterialLibrary.Bind(document, new CadShapesDocument
        {
            Coatings =
            [
                new CadCatalogCoating
                {
                    Name = "warning-yellow",
                    Albedo = [0.96f, 0.68f, 0.04f],
                    Roughness = 0.34f,
                    Metalness = 0.18f,
                    Coat = 0.14f,
                    Surface = "Warning yellow safety finish",
                },
            ],
        });
        var resolved = CadMaterialLibrary.For(document).Resolve(new CadEntity
        {
            Material = "steel",
            Coating = "warning-yellow",
        });
        await Assert.That(resolved.Name).IsEqualTo("Steel");
        await Assert.That(resolved.Density).IsEqualTo(7850f);
        await Assert.That(resolved.Albedo[0]).IsGreaterThan(0.9f);
        await Assert.That(resolved.Metalness).IsLessThan(0.3f);
    }

    [Test]
    public async Task Resolve_StainlessWithYellowCoating_KeepsStockDensity()
    {
        var document = new CadDocument();
        var resolved = CadMaterialLibrary.For(document).Resolve(new CadEntity
        {
            Material = "Stainless",
            Coating = "Industrial-yellow",
        });
        await Assert.That(resolved.Name).IsEqualTo("Stainless");
        await Assert.That(resolved.Density).IsEqualTo(8000f);
        await Assert.That(resolved.Albedo[0]).IsGreaterThan(0.85f);
        await Assert.That(resolved.Metalness).IsLessThan(0.2f);
    }

    [Test]
    public async Task Resolve_EntityFinishOverride_Wins()
    {
        var document = new CadDocument();
        var entity = new CadEntity { Kind = "box", Material = "Steel" };
        CadMaterialLibrary.SetFinishOverride(entity, "roughness", 0.91f);
        var resolved = CadMaterialLibrary.For(document).Resolve(entity);
        await Assert.That(resolved.Roughness).IsEqualTo(0.91f);
        await Assert.That(resolved.Metalness).IsGreaterThan(0.8f);
    }

    [Test]
    public async Task Resolve_GlassPreset_IsTransmissive()
    {
        var document = new CadDocument();
        var glass = CadMaterialLibrary.For(document).Resolve(new CadEntity { Material = "Glass" });
        await Assert.That(glass.Transmission).IsGreaterThan(0.8f);
        await Assert.That(glass.Alpha).IsLessThan(0.4f);
        await Assert.That(glass.Ior).IsGreaterThan(1.4f);
    }

    [Test]
    public async Task Resolve_CustomFinishOverrides_DriveAnyMaterial()
    {
        var document = new CadDocument();
        var entity = new CadEntity { Kind = "box", Material = "Yard-ceramic" };
        CadMaterialLibrary.For(document).Ensure("Yard-ceramic");
        CadMaterialLibrary.SetFinishOverride(entity, "albedoR", 0.82f);
        CadMaterialLibrary.SetFinishOverride(entity, "albedoG", 0.74f);
        CadMaterialLibrary.SetFinishOverride(entity, "albedoB", 0.61f);
        CadMaterialLibrary.SetFinishOverride(entity, "roughness", 0.33f);
        CadMaterialLibrary.SetFinishOverride(entity, "metalness", 0.04f);
        CadMaterialLibrary.SetFinishOverride(entity, "coat", 0.55f);
        CadMaterialLibrary.SetFinishOverride(entity, "transmission", 0.12f);
        CadMaterialLibrary.SetFinishOverride(entity, "ior", 1.47f);
        CadMaterialLibrary.SetFinishOverride(entity, "alpha", 0.88f);
        var resolved = CadMaterialLibrary.For(document).Resolve(entity);
        await Assert.That(resolved.Albedo[0]).IsEqualTo(0.82f);
        await Assert.That(resolved.Coat).IsEqualTo(0.55f);
        await Assert.That(resolved.Transmission).IsEqualTo(0.12f);
        await Assert.That(resolved.Ior).IsEqualTo(1.47f);
        await Assert.That(resolved.Alpha).IsEqualTo(0.88f);
    }

    [Test]
    public async Task SaveSidecar_RoundTripsAssignedPreset()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-mat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "part.cadjson");
        try
        {
            var document = new CadDocument { Name = "part" };
            CadMaterialLibrary.Bind(document, null);
            CadMaterialLibrary.For(document).Ensure("Steel");
            CadDocumentFile.Save(document, path);
            var sidecar = Path.Combine(root, "part.cadshapejson");
            await Assert.That(File.Exists(sidecar)).IsTrue();
            var opened = CadDocumentFile.Open(path);
            await Assert.That(CadMaterialLibrary.For(opened).Names()).Contains("Steel");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }

    [Test]
    public async Task Save_WritesNamedEmptyShapeSidecar()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-mat-empty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "part.cadjson");
        try
        {
            var document = new CadDocument { Name = "Untitled", ShapesDocument = "draft.cadshapejson" };
            CadMaterialLibrary.Bind(document, null);
            CadDocumentFile.Save(document, path);
            var sidecar = Path.Combine(root, "part.cadshapejson");
            await Assert.That(File.Exists(sidecar)).IsTrue();
            await Assert.That(document.ShapesDocument).IsEqualTo("part.cadshapejson");
            var opened = CadDocumentFile.Open(path);
            await Assert.That(opened.ShapesDocument).IsEqualTo("part.cadshapejson");
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }

    [Test]
    public async Task SceneBridge_Steel_UsesResolvedFinish()
    {
        var cad = new CadDocument { Name = "Mats" };
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Block",
            Center = [0, 0.5f, 0],
            HalfExtents = [0.5f, 0.5f, 0.5f],
            Material = "Steel",
        });
        var scene = CadSceneBridge.ToSceneDocument(cad);
        var material = scene.Nodes.OfType<MaterialNode>().First(node => node.Name == "Steel");
        await Assert.That(material.Metallic).IsGreaterThan(0.8f);
        await Assert.That(material.Roughness).IsLessThan(0.35f);
        await Assert.That(material.Color[0]).IsGreaterThan(0.5f);
    }

    [Test]
    public async Task Preview_SteelAndPlastic_WriteDistinctStills()
    {
        var root = Path.Combine(Path.GetTempPath(), "novolis-mat-preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var steel = BoxDoc("Steel");
            var plastic = BoxDoc("Plastic");
            var steelPath = Path.Combine(root, "steel.png");
            var plasticPath = Path.Combine(root, "plastic.png");
            CadPreview.WritePng(steel, steelPath, new CadView().Orbit(35).Elevation(25).Size(160, 120));
            CadPreview.WritePng(plastic, plasticPath, new CadView().Orbit(35).Elevation(25).Size(160, 120));
            await Assert.That(File.ReadAllBytes(steelPath).SequenceEqual(File.ReadAllBytes(plasticPath))).IsFalse();
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* ignore */ }
        }
    }

    private static CadDocument BoxDoc(string material)
    {
        var document = new CadDocument();
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Block",
            Center = [0, 0.5f, 0],
            HalfExtents = [0.5f, 0.5f, 0.5f],
            Material = material,
        });
        return document;
    }
}
