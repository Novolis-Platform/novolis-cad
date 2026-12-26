using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadWorkingSetTests
{
    [Test]
    public async Task IsolateMoveHoleAndCommit_KeepsPlinthIdentity()
    {
        var ship = CadSession.Create("ship");
        ship.Add(Body.Box(2.0f, 2.0f, 0.2f, "dais").Move(0f, 0f, 0f), "dais");
        ship.Add(Body.Box(0.45f, 0.40f, 0.33f, "plinth").Move(0f, 0.265f, 0f), "plinth");
        ship.Add(Body.Box(0.90f, 0.80f, 0.08f, "seat").Move(0f, 0.470f, 0f), "seat");

        var plinth = ship.RequireRoot("plinth");
        var plinthId = plinth.Id;
        plinth.LayerId = ship.Document.Layers[0].Id;
        plinth.Material = "gunmetal";
        plinth.Properties = new Dictionary<string, JsonElement>
        {
            ["role"] = JsonSerializer.SerializeToElement("plinth"),
            ["fabPartId"] = JsonSerializer.SerializeToElement("P-PLINTH"),
            ["physicalRelationship"] = JsonSerializer.SerializeToElement(new
            {
                parent = ship.RequireRoot("dais").Id,
                relation = "assembly bearing",
                offsetM = new[] { 0f, 0.189f, 0f },
            }),
        };
        var seat = ship.RequireRoot("seat");
        seat.Properties = new Dictionary<string, JsonElement>
        {
            ["physicalRelationship"] = JsonSerializer.SerializeToElement(new
            {
                parent = plinthId,
                relation = "assembly bearing",
                offsetM = new[] { 0f, 0.205f, 0f },
            }),
        };

        var pick = CadPick.Named("plinth");
        await Assert.That(ship.Pick(pick).Select(entity => entity.Name!).ToArray()).IsEquivalentTo(["plinth"]);

        var related = ship.Pick(CadPick.Named("plinth").WithRelated());
        await Assert.That(related.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["plinth", "seat"]);

        var work = ship.Isolate(pick);
        await Assert.That(work.Document.Entities.Count).IsEqualTo(1);
        await Assert.That(work.RootNames()).IsEquivalentTo(["plinth"]);
        var isolatedBounds = CadQuery.Bounds(work.Document);
        await Assert.That(isolatedBounds.Size.X).IsEqualTo(0.45f).Within(1e-4f);

        work.Move("plinth", 0.010f, 0f, 0f);
        work.Hole("plinth", "top", 0.020f, depth: 0.020f);
        var moved = CadQuery.Bounds(work.Document, "plinth");
        await Assert.That(moved.Center.X).IsEqualTo(0.010f).Within(1e-4f);

        ship.Commit(work);
        var restored = ship.Document.Entities.Single(entity => entity.Id == plinthId);
        await Assert.That(restored.Material).IsEqualTo("gunmetal");
        await Assert.That(restored.Properties!["fabPartId"].GetString()).IsEqualTo("P-PLINTH");
        await Assert.That(ship.Document.Entities.Count(entity => entity.Kind == "hole")).IsEqualTo(1);
        await Assert.That(ship.RequireRoot("plinth").Kind).IsEqualTo("hole");
        await Assert.That(ship.RequireRoot("dais").Name).IsEqualTo("dais");
        await Assert.That(ship.RequireRoot("seat").Name).IsEqualTo("seat");
        var shipBounds = CadQuery.Bounds(ship.Document, "plinth");
        await Assert.That(shipBounds.Center.X).IsEqualTo(0.010f).Within(1e-4f);
    }

    [Test]
    public async Task TagAndAssignSpace_SelectsBridgeChair()
    {
        var ship = CadSession.Create("ship");
        ship.Add(Body.Box(2.0f, 2.0f, 0.2f, "dais"), "dais");
        ship.Add(Body.Box(0.45f, 0.40f, 0.33f, "plinth").Move(0f, 0.265f, 0f), "plinth");
        ship.Add(Body.Box(0.90f, 0.80f, 0.08f, "seat").Move(0f, 0.470f, 0f), "seat");
        ship.Document.Entities.Add(new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "space",
            Name = "BRIDGE",
            Level = 0,
        });

        ship.Tag(CadPick.Named("plinth"), "bridge", "captain-chair", "plinth");
        ship.Tag(CadPick.Named("seat"), "bridge", "captain-chair");
        ship.AssignSpace(new CadPick { NameContains = "plinth" }, "BRIDGE");
        ship.AssignSpace(CadPick.Named("seat"), "BRIDGE");

        var tagged = CadQuery.Select(ship.Document, new CadClassificationFilter { IncludeTags = ["captain-chair"] });
        await Assert.That(tagged.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["plinth", "seat"]);
        var inBridge = CadQuery.Select(ship.Document, new CadClassificationFilter { IncludeSpaceNames = ["BRIDGE"] });
        await Assert.That(inBridge.Any(entity => entity.Name == "plinth")).IsTrue();
        await Assert.That(inBridge.Any(entity => entity.Name == "seat")).IsTrue();
        await Assert.That(inBridge.Any(entity => entity.Name == "dais")).IsFalse();
    }

    [Test]
    public async Task LocalIsolateAndCommit_MapsBackToDocumentSpace()
    {
        var ship = CadSession.Create("ship");
        ship.Add(Body.Box(2.0f, 2.0f, 0.2f, "dais"), "dais");
        ship.Add(Body.Box(0.45f, 0.40f, 0.33f, "plinth").Move(0f, 4.715f, 23.925f), "plinth");
        ship.Add(Body.Box(0.90f, 0.80f, 0.08f, "seat").Move(0f, 5.05f, 23.925f), "seat");
        ship.Tag(CadPick.Named("plinth"), "plinth");
        var seat = ship.RequireRoot("seat");
        seat.Properties = new Dictionary<string, JsonElement>
        {
            ["physicalRelationship"] = JsonSerializer.SerializeToElement(new
            {
                parent = ship.RequireRoot("plinth").Id,
                relation = "assembly bearing",
            }),
        };

        var work = ship.Isolate(CadPick.Named("plinth").WithRelated(), local: true);
        await Assert.That(CadWorkFrame.IsLocal(work.Document)).IsTrue();
        await Assert.That(work.Document.Entities.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["plinth", "seat"]);
        var localPlinth = CadQuery.Bounds(work.Document, "plinth");
        await Assert.That(localPlinth.Center.X).IsEqualTo(0f).Within(1e-4f);
        await Assert.That(localPlinth.Center.Y).IsEqualTo(0f).Within(1e-4f);
        await Assert.That(localPlinth.Center.Z).IsEqualTo(0f).Within(1e-4f);

        work.Move("plinth", 0.010f, 0f, 0f);
        ship.Commit(work);
        var restored = CadQuery.Bounds(ship.Document, "plinth");
        await Assert.That(restored.Center.X).IsEqualTo(0.010f).Within(1e-4f);
        await Assert.That(restored.Center.Y).IsEqualTo(4.715f).Within(1e-4f);
        await Assert.That(restored.Center.Z).IsEqualTo(23.925f).Within(1e-4f);
        await Assert.That(ship.RequireRoot("dais").Name).IsEqualTo("dais");
    }

    [Test]
    public async Task LocalSpaceIsolate_UsesSpaceHookAndFloor()
    {
        var ship = CadSession.Create("ship");
        var spaceId = Guid.NewGuid();
        ship.Document.Entities.Add(new CadEntity
        {
            Id = spaceId,
            Kind = "space",
            Name = "BRIDGE",
            Points = [[-2f, 4.4f, 22f], [2f, 7.2f, 28f]],
            Hooks = [new CadHook { Id = Guid.NewGuid(), Tag = "origin", Position = [0f, 6f, 25f] }],
        });
        ship.Add(Body.Box(0.45f, 0.40f, 0.33f, "plinth").Move(0f, 4.715f, 23.925f), "plinth");
        ship.AssignSpace(CadPick.Named("plinth"), "BRIDGE");

        var work = ship.Isolate(new CadPick
        {
            Classification = new CadClassificationFilter { IncludeSpaceNames = ["BRIDGE"] },
        }, local: true);
        await Assert.That(CadWorkFrame.SpaceOf(work.Document)).IsEqualTo("BRIDGE");
        var origin = CadWorkFrame.OriginOf(work.Document);
        await Assert.That(origin[0]).IsEqualTo(0f).Within(1e-4f);
        await Assert.That(origin[1]).IsEqualTo(4.4f).Within(1e-4f);
        await Assert.That(origin[2]).IsEqualTo(25f).Within(1e-4f);
        var localPlinth = CadQuery.Bounds(work.Document, "plinth");
        await Assert.That(localPlinth.Center.Y).IsEqualTo(4.715f - 4.4f).Within(1e-3f);
        await Assert.That(localPlinth.Center.Z).IsEqualTo(23.925f - 25f).Within(1e-3f);

        CadWorkFrame.SetMode(work.Document, local: false);
        var documentPlinth = CadQuery.Bounds(work.Document, "plinth");
        await Assert.That(documentPlinth.Center.Y).IsEqualTo(4.715f).Within(1e-3f);
        await Assert.That(documentPlinth.Center.Z).IsEqualTo(23.925f).Within(1e-3f);
    }

    [Test]
    public async Task CommitRejectsUnrelatedIdsWithoutMutatingParent()
    {
        var session = CadSession.Create("pair");
        session.Add(Body.Box(1, 1, 1, "first"), "first");
        session.Add(Body.Box(1, 1, 1, "second"), "second");
        var before = JsonSerializer.Serialize(session.Document, CadJson.Options);
        var work = session.Isolate(CadPick.Named("first"));
        work.Document.Entities[0].Id = session.RequireRoot("second").Id;
        bool rejected = false;
        try { session.Commit(work); }
        catch (InvalidOperationException) { rejected = true; }
        await Assert.That(rejected).IsTrue();
        await Assert.That(JsonSerializer.Serialize(session.Document, CadJson.Options)).IsEqualTo(before);
    }

    [Test]
    public async Task Commit_AllowsWorkingSetDeletionsAlreadyFlushedToParent()
    {
        var dais = new CadEntity
        {
            Id = Guid.NewGuid(),
            Name = "dais",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.1f, 0),
            HalfExtents = CadVec.Xyz(1f, 0.1f, 1f),
        };
        var top = new CadEntity
        {
            Id = Guid.NewGuid(),
            Name = "dais-top",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.25f, 0),
            HalfExtents = CadVec.Xyz(0.7f, 0.05f, 0.7f),
        };
        var document = new CadDocument { Name = "pair", Entities = [dais, top] };
        var isolated = CadWorkFrame.Isolate(document, [dais.Id, top.Id], "dais", local: false);
        isolated.Entities.RemoveAll(entity => entity.Id == top.Id);
        document.Entities.RemoveAll(entity => entity.Id == top.Id);

        CadWorkFrame.Commit(document, isolated);
        await Assert.That(document.Entities.Any(entity => entity.Id == dais.Id)).IsTrue();
        await Assert.That(document.Entities.Any(entity => entity.Id == top.Id)).IsFalse();
    }

    [Test]
    public async Task Isolate_KeepsDocumentRegistry()
    {
        var dais = new CadEntity
        {
            Id = Guid.NewGuid(),
            Name = "command-dais",
            Kind = "cylinder",
            Center = CadVec.Xyz(0, 0.1f, 0),
            Radius = 1.2f,
            Height = 0.1f,
        };
        var document = new CadDocument
        {
            Name = "assembly",
            Entities = [dais],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
            {
                [CadSemanticRegistry.DocumentPropertyKey] = System.Text.Json.JsonSerializer.SerializeToElement(
                    new CadSemanticRegistry
                    {
                        Assemblies =
                        [
                            new CadSemanticAssembly { Id = "root", DisplayName = "Root" },
                        ],
                    },
                    CadJson.Options),
            },
        };

        var isolated = CadWorkFrame.Isolate(document, [dais.Id], "dais", local: false);
        await Assert.That(CadDocumentHierarchy.TryReadRegistry(isolated, out var registry)).IsTrue();
        await Assert.That(registry.Assemblies.Count).IsEqualTo(1);
        await Assert.That(isolated.Properties!.ContainsKey(CadWorkFrame.IdsProperty)).IsTrue();
    }

    [Test]
    public async Task NamedPreview_FitsTheSolid()
    {
        var session = CadSession.Create("pair");
        session.Add(Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
        session.Add(Body.Box(8.0f, 8.0f, 8.0f, "hall").Move(20f, 0f, 0f), "hall");

        var dir = Path.Combine(Path.GetTempPath(), "cad-working-set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var png = Path.Combine(dir, "plate.png");
            session.ExportPng(png, name: "plate");
            await Assert.That(File.ReadAllBytes(png)[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var report = session.Report("plate");
            await Assert.That(report.Roots).IsEquivalentTo(["plate"]);
            await Assert.That(report.Bounds!.Value.Size.X).IsEqualTo(0.080f).Within(1e-4f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
