using System.Text.Json;
using Novolis.Cad.Hierarchy;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Visibility;

namespace Novolis.Cad.Unit;

public sealed class ClassificationFeatureTests
{
    [Test]
    public async Task Cadjson_RoundTrip_PreservesLayersSpacesAndTags()
    {
        var loaded = CadQuery.Load(FixturePath());
        await Assert.That(loaded.Layers.Select(layer => layer.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["L-1", "L0", "L1"]);
        await Assert.That(loaded.Entities.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(3);
        await Assert.That(loaded.Entities.Count(entity => CadClassification.HasTag(entity, "opening"))).IsEqualTo(7);

        var json = JsonSerializer.Serialize(loaded, CadJson.Options);
        var roundTrip = JsonSerializer.Deserialize<CadDocument>(json, CadJson.Options);
        await Assert.That(roundTrip).IsNotNull();
        var opening = roundTrip!.Entities.Single(entity => entity.Name == "SHUT-STAIR-STORE-L0");
        await Assert.That(opening.Tags).Contains("opening");
        await Assert.That(opening.Tags).Contains("closed");
        await Assert.That(opening.SpaceIds!.Count).IsEqualTo(2);
        await Assert.That(opening.LayerId).IsEqualTo(roundTrip.Layers.Single(layer => layer.Name == "L0").Id);
        await Assert.That(roundTrip.Entities.Single(entity => entity.Name == "BEAM-CORR-L0").Tags).Contains("beam");
    }

    [Test]
    public async Task Stairwell_WithOpenAndClosedOpenings_OnAllLayers()
    {
        var doc = LoadFixture();
        var selected = CadQuery.Select(doc, new CadClassificationFilter { IncludeSpaceNames = ["STAIR"] });
        var names = selected.Select(entity => entity.Name).ToHashSet(StringComparer.Ordinal);

        await Assert.That(selected.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(3);
        await Assert.That(names).Contains("OPEN-STAIR-CORR-L-1");
        await Assert.That(names).Contains("SHUT-STAIR-STORE-L-1");
        await Assert.That(names).Contains("OPEN-STAIR-CORR-L0");
        await Assert.That(names).Contains("SHUT-STAIR-STORE-L0");
        await Assert.That(names).Contains("OPEN-STAIR-CORR-L1");
        await Assert.That(names).Contains("SHUT-STAIR-STORE-L1");
        await Assert.That(names).Contains("W-STAIR-CORR-L0");
        await Assert.That(names).Contains("STAIR-TREAD-L0");
        await Assert.That(names).DoesNotContain("OPEN-CORR-CABIN-L0");
        await Assert.That(names).DoesNotContain("BEAM-CORR-L0");
        await Assert.That(selected.Any(entity => entity.Name == "CORR")).IsFalse();
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "opening")
            && CadClassification.HasTag(entity, "open"))).IsEqualTo(3);
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "opening")
            && CadClassification.HasTag(entity, "closed"))).IsEqualTo(3);
    }

    [Test]
    public async Task Stairwell_WithOpenAndClosedOpenings_OnOneLayer()
    {
        var doc = LoadFixture();
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
        });
        var names = selected.Select(entity => entity.Name).ToHashSet(StringComparer.Ordinal);
        var layerId = doc.Layers.Single(layer => layer.Name == "L0").Id;

        await Assert.That(selected.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(1);
        await Assert.That(names).Contains("OPEN-STAIR-CORR-L0");
        await Assert.That(names).Contains("SHUT-STAIR-STORE-L0");
        await Assert.That(names).DoesNotContain("OPEN-STAIR-CORR-L-1");
        await Assert.That(names).DoesNotContain("SHUT-STAIR-STORE-L1");
        await Assert.That(selected.All(entity => entity.LayerId == layerId)).IsTrue();
    }

    [Test]
    public async Task StairwellOpeningsOnly_OnOneLayer()
    {
        var doc = LoadFixture();
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
            IncludeTags = ["opening"],
        });
        await Assert.That(selected.Count).IsEqualTo(2);
        await Assert.That(selected.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["OPEN-STAIR-CORR-L0", "SHUT-STAIR-STORE-L0"]);
    }

    [Test]
    public async Task Tags_IncludeAndExclude()
    {
        var doc = LoadFixture();
        var openings = CadQuery.Select(doc, new CadClassificationFilter { IncludeTags = ["opening"] });
        await Assert.That(openings.Count).IsEqualTo(7);

        var beams = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeTags = ["beam", "opening"],
            ExcludeTags = ["opening"],
        });
        await Assert.That(beams.Count).IsEqualTo(1);
        await Assert.That(beams[0].Name).IsEqualTo("BEAM-CORR-L0");
    }

    [Test]
    public async Task Visibility_ClassificationCombinesWithHierarchy()
    {
        var doc = LoadFixture();
        var registry = new CadHierarchyRegistry { RootId = "ROOT" };
        registry.RegisterAssembly(new CadHierarchyAssembly(AssemblyId.Of("ROOT"), "Root"));
        var vis = new HierarchyVisibilityService();
        vis.BindHierarchy(registry, doc);
        vis.SetClassificationFilter(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
        });

        var open = doc.Entities.Single(entity => entity.Name == "OPEN-STAIR-CORR-L0");
        var otherLayer = doc.Entities.Single(entity => entity.Name == "OPEN-STAIR-CORR-L1");
        var beam = doc.Entities.Single(entity => entity.Name == "BEAM-CORR-L0");
        await Assert.That(vis.IsEntityEffectivelyVisible(open.Id)).IsTrue();
        await Assert.That(vis.IsEntityEffectivelyVisible(otherLayer.Id)).IsFalse();
        await Assert.That(vis.IsEntityEffectivelyVisible(beam.Id)).IsFalse();
    }

    private static CadDocument LoadFixture() => CadQuery.Load(FixturePath());

    private static string FixturePath() =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "classification.cadjson");
}
