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
            Deck = 0,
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
