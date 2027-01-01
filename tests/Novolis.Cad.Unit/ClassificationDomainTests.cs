using Novolis.Cad.Drawing;
using Novolis.Cad.Hierarchy;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Modeling;
using System.Numerics;

namespace Novolis.Cad.Unit;

public sealed class ClassificationDomainTests
{
    [Test]
    public async Task Sailboat_Cabin_KeepsOpenAndClosedHatches()
    {
        var doc = Load("classification-sailboat.cadjson");
        var selected = CadQuery.Select(doc, Space("CABIN"));
        var names = Names(selected);

        await Assert.That(names).Contains("CABIN");
        await Assert.That(names).Contains("COMPANIONWAY");
        await Assert.That(names).Contains("FOREHATCH");
        await Assert.That(names).Contains("BULKHEAD-CABIN-FOREPEAK");
        await Assert.That(names).Contains("BERTH");
        await Assert.That(names).DoesNotContain("COCKPIT");
        await Assert.That(names).DoesNotContain("MAST");
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "hatch")
            && CadClassification.HasTag(entity, "open"))).IsEqualTo(1);
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "hatch")
            && CadClassification.HasTag(entity, "closed"))).IsEqualTo(1);
    }

    [Test]
    public async Task Sailboat_CabinHatches_OnDeckLayerOnly()
    {
        var doc = Load("classification-sailboat.cadjson");
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["CABIN"],
            IncludeLayerNames = ["DECK"],
            IncludeTags = ["hatch"],
        });
        await Assert.That(Names(selected).OrderBy(name => name).ToArray()).IsEquivalentTo(["COMPANIONWAY"]);
    }

    [Test]
    public async Task Car_Cabin_KeepsOpenAndClosedDoors()
    {
        var doc = Load("classification-car.cadjson");
        var selected = CadQuery.Select(doc, Space("CABIN"));
        var names = Names(selected);

        await Assert.That(names).Contains("CABIN");
        await Assert.That(names).Contains("DRIVER-DOOR");
        await Assert.That(names).Contains("PASS-DOOR");
        await Assert.That(names).Contains("SEAT");
        await Assert.That(names).Contains("WINDSCREEN");
        await Assert.That(names).DoesNotContain("HOOD");
        await Assert.That(names).DoesNotContain("BOOT-LID");
        await Assert.That(names).DoesNotContain("ENGINE-BLOCK");
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "door")
            && CadClassification.HasTag(entity, "open"))).IsEqualTo(1);
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "door")
            && CadClassification.HasTag(entity, "closed"))).IsEqualTo(1);
    }

    [Test]
    public async Task Car_CabinDoors_OnBodyLayer()
    {
        var doc = Load("classification-car.cadjson");
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["CABIN"],
            IncludeLayerNames = ["BODY"],
            IncludeTags = ["door"],
        });
        await Assert.That(Names(selected).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["DRIVER-DOOR", "PASS-DOOR"]);
    }

    [Test]
    public async Task House_Stairwell_OnAllStoreysAndOneStorey()
    {
        var doc = Load("classification-house.cadjson");
        var all = CadQuery.Select(doc, Space("STAIR"));
        var allNames = Names(all);
        await Assert.That(all.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(2);
        await Assert.That(allNames).Contains("STAIR-DOOR-L0");
        await Assert.That(allNames).Contains("BED-DOOR");
        await Assert.That(allNames).Contains("STAIR-TREAD-L0");
        await Assert.That(allNames).Contains("STAIR-TREAD-L1");
        await Assert.That(allNames).DoesNotContain("FRONT-DOOR");
        await Assert.That(allNames).DoesNotContain("LIVING-WINDOW");

        var ground = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
        });
        var groundNames = Names(ground);
        await Assert.That(ground.Count(entity => entity.Kind == "space" && entity.Name == "STAIR")).IsEqualTo(1);
        await Assert.That(groundNames).Contains("STAIR-DOOR-L0");
        await Assert.That(groundNames).Contains("STAIR-TREAD-L0");
        await Assert.That(groundNames).DoesNotContain("BED-DOOR");
        await Assert.That(groundNames).DoesNotContain("STAIR-TREAD-L1");
    }

    [Test]
    public async Task House_UpperStoreyWindows()
    {
        var doc = Load("classification-house.cadjson");
        var selected = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeLayerNames = ["L1"],
            IncludeTags = ["window"],
        });
        await Assert.That(Names(selected).OrderBy(name => name).ToArray()).IsEquivalentTo(["BED-WINDOW"]);
    }

    [Test]
    public async Task Apartment_UnitA_KeepsOpenAndClosedDoorsAcrossStoreys()
    {
        var doc = Load("classification-apartment.cadjson");
        var selected = CadQuery.Select(doc, Space("UNIT-A"));
        var names = Names(selected);

        await Assert.That(selected.Count(entity => entity.Kind == "space" && entity.Name == "UNIT-A")).IsEqualTo(2);
        await Assert.That(names).Contains("UNIT-A-DOOR-L1");
        await Assert.That(names).Contains("UNIT-A-DOOR-L2");
        await Assert.That(names).DoesNotContain("UNIT-B-DOOR-L1");
        await Assert.That(names).DoesNotContain("STAIR-DOOR-L1");
        await Assert.That(selected.Any(entity => entity.Name == "CORRIDOR")).IsFalse();
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "door")
            && CadClassification.HasTag(entity, "open"))).IsEqualTo(1);
        await Assert.That(selected.Count(entity =>
            CadClassification.HasTag(entity, "door")
            && CadClassification.HasTag(entity, "closed"))).IsEqualTo(1);
    }

    [Test]
    public async Task Apartment_UnitA_OnOneStorey_AndCirculation()
    {
        var doc = Load("classification-apartment.cadjson");
        var unit = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["UNIT-A"],
            IncludeLayerNames = ["L2"],
            IncludeTags = ["door"],
        });
        await Assert.That(Names(unit).OrderBy(name => name).ToArray()).IsEquivalentTo(["UNIT-A-DOOR-L2"]);

        var circulation = CadQuery.Select(doc, new CadClassificationFilter
        {
            IncludeSpaceNames = ["CORRIDOR", "STAIR"],
            IncludeLayerNames = ["L1"],
        });
        var names = Names(circulation);
        await Assert.That(names).Contains("CORRIDOR");
        await Assert.That(names).Contains("STAIR");
        await Assert.That(names).Contains("UNIT-A-DOOR-L1");
        await Assert.That(names).Contains("UNIT-B-DOOR-L1");
        await Assert.That(names).Contains("STAIR-DOOR-L1");
        await Assert.That(names).DoesNotContain("UNIT-A");
        await Assert.That(names).DoesNotContain("STAIR-DOOR-L2");
    }

    [Test]
    public async Task Drawing_And_Scene_IsolateApartmentUnit()
    {
        var doc = Load("classification-apartment.cadjson");
        var filter = new CadClassificationFilter
        {
            IncludeSpaceNames = ["UNIT-A"],
            IncludeLayerNames = ["L1"],
        };
        var selected = CadQuery.Select(doc, filter);
        var selectedIds = selected.Select(entity => entity.Id).ToHashSet();

        var registry = RegisterAll(doc);
        var drawing = UniversalDrawingEngine.Render(
            new DrawingRequest(
                "DOC",
                [new DrawingViewDefinition("A", DrawingViewKind.Orthographic, StandardViewOrientation.PlanSternLeft)],
                new DrawingReferenceSet(DrawingReferenceFlags.None),
                new DimensionPolicy(DimensionPolicyKind.OverallExtents),
                Classification: filter),
            doc,
            registry);
        await Assert.That(drawing.Manifest.GeometrySourceIds.ToHashSet().SetEquals(selectedIds)).IsTrue();
        await Assert.That(drawing.Manifest.GeometrySourceIds.Count).IsGreaterThan(0);

        await Assert.That(selected.Any(entity => entity.Name == "UNIT-A-DOOR-L1")).IsTrue();
        var scene = CadSceneBridge.ToSceneDocument(doc, new CadSceneBridgeOptions { Classification = filter });
        var meshNames = scene.Nodes.OfType<MeshNode>().Select(node => node.Name).ToHashSet(StringComparer.Ordinal);
        await Assert.That(meshNames).Contains("UNIT-A");
        await Assert.That(meshNames).DoesNotContain("UNIT-A-DOOR-L1");
        await Assert.That(meshNames).DoesNotContain("UNIT-B");
        await Assert.That(meshNames).DoesNotContain("UNIT-A-DOOR-L2");
    }

    [Test]
    public async Task Stairwell_DrawingSceneAndPreview_IsolateOneLayer()
    {
        var doc = Load("classification.cadjson");
        var filter = new CadClassificationFilter
        {
            IncludeSpaceNames = ["STAIR"],
            IncludeLayerNames = ["L0"],
        };
        var selected = CadQuery.Select(doc, filter);
        var selectedIds = selected.Select(entity => entity.Id).ToHashSet();
        var registry = RegisterAll(doc);

        var drawing = UniversalDrawingEngine.Render(
            new DrawingRequest(
                "DOC",
                [new DrawingViewDefinition("A", DrawingViewKind.Orthographic, StandardViewOrientation.PlanSternLeft)],
                new DrawingReferenceSet(DrawingReferenceFlags.None),
                new DimensionPolicy(DimensionPolicyKind.OverallExtents),
                Classification: filter),
            doc,
            registry);
        await Assert.That(drawing.Manifest.GeometrySourceIds.ToHashSet().SetEquals(selectedIds)).IsTrue();

        await Assert.That(selected.Any(entity => entity.Name == "OPEN-STAIR-CORR-L0")).IsTrue();
        var scene = CadSceneBridge.ToSceneDocument(doc, new CadSceneBridgeOptions { Classification = filter });
        var meshNames = scene.Nodes.OfType<MeshNode>().Select(node => node.Name).ToHashSet(StringComparer.Ordinal);
        await Assert.That(meshNames).Contains("STAIR");
        await Assert.That(meshNames).DoesNotContain("OPEN-STAIR-CORR-L0");
        await Assert.That(meshNames).Contains("W-STAIR-CORR-L0");
        await Assert.That(meshNames).DoesNotContain("OPEN-STAIR-CORR-L1");
        await Assert.That(meshNames).DoesNotContain("CORR");

        var preview = CadStlWriter.Collect(doc, classification: filter);
        await Assert.That(preview.TriangleCount).IsGreaterThan(0);
        await Assert.That(preview.Vertices.Min(vertex => vertex.Y)).IsGreaterThan(-0.2f);
        await Assert.That(preview.Vertices.Max(vertex => vertex.Y)).IsLessThan(3.4f);
    }

    private static CadClassificationFilter Space(string name) => new() { IncludeSpaceNames = [name] };

    private static HashSet<string> Names(IEnumerable<CadEntity> entities) =>
        entities.Select(entity => entity.Name!).ToHashSet(StringComparer.Ordinal);

    private static CadDocument Load(string fixture) =>
        CadQuery.Load(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));

    private static CadHierarchyRegistry RegisterAll(CadDocument doc)
    {
        var registry = new CadHierarchyRegistry { RootId = "DOC" };
        registry.RegisterAssembly(new CadHierarchyAssembly(AssemblyId.Of("DOC"), "Document"));
        foreach (var entity in doc.Entities)
        {
            registry.RegisterPart(new CadHierarchyPart(
                PartId.Of(entity.Name ?? entity.Id.ToString("N")),
                AssemblyId.Of("DOC"),
                entity.Name ?? entity.Kind,
                EntityId: entity.Id));
        }

        return registry;
    }
}
