using Novolis.Cad.Hierarchy;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Visibility;

namespace Novolis.Cad.Unit;

public sealed class ClassificationGapTests
{
    [Test]
    public async Task SharedOpening_StaysWhenNeighborSpaceIsExcluded()
    {
        var doc = LoadStairwell();
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            ExcludeSpaceNames = ["CORR"],
        });
        var names = Names(selected);

        await Assert.That(names).Contains("OPEN-STAIR-CORR-L0");
        await Assert.That(names).Contains("W-STAIR-CORR-L0");
        await Assert.That(names).DoesNotContain("CORR");
        await Assert.That(names).DoesNotContain("BEAM-CORR-L0");
        await Assert.That(selected.Any(entity => entity.Name == "STAIR")).IsTrue();
    }

    [Test]
    public async Task ExcludeSpace_WithoutInclude_HidesAnythingTouchingThatSpace()
    {
        var doc = LoadStairwell();
        var selected = CadQuery.Select(doc, new CadClassificationFilter { ExcludeSpaceNames = ["CORR"] });
        var names = Names(selected);

        await Assert.That(names).DoesNotContain("CORR");
        await Assert.That(names).DoesNotContain("OPEN-STAIR-CORR-L0");
        await Assert.That(names).DoesNotContain("BEAM-CORR-L0");
        await Assert.That(names).Contains("STAIR");
        await Assert.That(names).Contains("SHUT-STAIR-STORE-L0");
    }

    [Test]
    public async Task ExcludeLayer_And_RequireAllTags_And_SpaceOr()
    {
        var doc = LoadStairwell();
        var withoutUpper = CadQuery.Select(doc, new CadClassificationFilter { ExcludeLayerNames = ["L1"] });
        await Assert.That(withoutUpper.Any(entity => entity.Name == "OPEN-STAIR-CORR-L1")).IsFalse();
        await Assert.That(withoutUpper.Any(entity => entity.Name == "OPEN-STAIR-CORR-L0")).IsTrue();

        var closedOpenings = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeTags = ["opening", "closed"],
            RequireAllIncludeTags = true,
        });
        await Assert.That(closedOpenings.Count).IsEqualTo(3);
        await Assert.That(closedOpenings.All(entity => CadClassification.HasTag(entity, "closed"))).IsTrue();

        var either = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR", "CABIN"],
            IncludeLayerNames = ["L0"],
        });
        var names = Names(either);
        await Assert.That(names).Contains("STAIR");
        await Assert.That(names).Contains("CABIN");
        await Assert.That(names).Contains("OPEN-CORR-CABIN-L0");
        await Assert.That(names).Contains("OPEN-STAIR-CORR-L0");
    }

    [Test]
    public async Task NamesAreCaseInsensitive_UnknownNamesSelectNothing_IdsWork()
    {
        var doc = LoadStairwell();
        var byCase = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["stair"],
            IncludeLayerNames = ["l0"],
        });
        await Assert.That(byCase.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(1);

        var unknown = CadQuery.Select(doc, new CadClassificationFilter { IncludeSpaceNames = ["NO-SUCH-SPACE"] });
        await Assert.That(unknown.Count).IsEqualTo(0);

        var layer = doc.Layers.Single(item => item.Name == "L0");
        var stair = doc.Entities.Single(entity => entity.Kind == "space" && entity.Name == "STAIR" && entity.LayerId == layer.Id);
        var byId = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceIds = [stair.Id],
            IncludeLayerIds = [layer.Id],
        });
        await Assert.That(byId.All(entity => entity.LayerId == layer.Id)).IsTrue();
        await Assert.That(byId.Any(entity => entity.Id == stair.Id)).IsTrue();
    }

    [Test]
    public async Task UnspacedEntity_IsOutWhenASpaceIsIncluded()
    {
        var boat = CadQuery.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classification-sailboat.cadjson"));
        var cabin = CadQuery.Select(boat, new CadClassificationFilter { IncludeSpaceNames = ["CABIN"] });
        await Assert.That(cabin.Any(entity => entity.Name == "MAST")).IsFalse();

        var spars = CadQuery.Select(boat, new CadClassificationFilter { IncludeTags = ["spar"] });
        await Assert.That(spars.Select(entity => entity.Name!).ToArray()).IsEquivalentTo(["MAST"]);
    }

    [Test]
    public async Task RevealClassification_And_HiddenHierarchy_AndTogether()
    {
        var doc = LoadStairwell();
        var open = doc.Entities.Single(entity => entity.Name == "OPEN-STAIR-CORR-L0");
        var shut = doc.Entities.Single(entity => entity.Name == "SHUT-STAIR-STORE-L0");
        var registry = new CadHierarchyRegistry { RootId = "ROOT" };
        registry.RegisterAssembly(new CadHierarchyAssembly(AssemblyId.Of("ROOT"), "Root"));
        registry.RegisterPart(new CadHierarchyPart(PartId.Of("OPEN"), AssemblyId.Of("ROOT"), "Open", EntityId: open.Id));
        registry.RegisterPart(new CadHierarchyPart(PartId.Of("SHUT"), AssemblyId.Of("ROOT"), "Shut", EntityId: shut.Id));

        var vis = new HierarchyVisibilityService();
        vis.BindHierarchy(registry, doc);
        vis.RevealClassification(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
            IncludeTags = ["opening"],
        });
        vis.SetLocal("SHUT", LocalVisibility.Hidden, recordUndo: false);

        await Assert.That(vis.IsEntityEffectivelyVisible(open.Id)).IsTrue();
        await Assert.That(vis.IsEntityEffectivelyVisible(shut.Id)).IsFalse();
        await Assert.That(vis.IsEntityEffectivelyVisible(
            doc.Entities.Single(entity => entity.Name == "BEAM-CORR-L0").Id)).IsFalse();
    }

    [Test]
    public async Task DomainFixtures_RoundTripLayersSpacesAndTags()
    {
        foreach (var fixture in new[]
                 {
                     "classification-sailboat.cadjson",
                     "classification-car.cadjson",
                     "classification-house.cadjson",
                     "classification-apartment.cadjson",
                 })
        {
            var loaded = CadQuery.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
            await Assert.That(loaded.Layers.Count).IsGreaterThan(1);
            await Assert.That(loaded.Entities.Any(entity => entity.Kind == "space")).IsTrue();
            await Assert.That(loaded.Entities.Any(entity => entity.SpaceIds is { Count: > 0 })).IsTrue();
            await Assert.That(loaded.Entities.Any(entity => entity.Tags is { Count: > 0 })).IsTrue();
        }
    }

    private static CadDocument LoadStairwell() =>
        CadQuery.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classification.cadjson"));

    private static HashSet<string> Names(IEnumerable<CadEntity> entities) =>
        entities.Select(entity => entity.Name!).ToHashSet(StringComparer.Ordinal);
}
