using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadWorkFrameSupportTests
{
    [Test]
    public async Task IncludeSupports_AddsPlatformAndStopsAtFloor()
    {
        var floor = Box("floor", [0f, -0.025f, 0f], [4.0f, 0.025f, 4.0f]);
        var dais = Cylinder("dais", [0f, 0.05f, 0f], 1.3f, 0.1f, floor.Id);
        var daisTop = Cylinder("dais-top", [0f, 0.125f, 0f], 0.9f, 0.05f, dais.Id);
        var plinth = Box("plinth", [0f, 0.315f, -0.6f], [0.225f, 0.165f, 0.2f], daisTop.Id);
        var seat = Box("seat", [0f, 0.52f, -0.6f], [0.45f, 0.04f, 0.4f], plinth.Id);
        var sibling = Box("console", [0f, 0.18f, 0.2f], [0.2f, 0.03f, 0.12f], daisTop.Id);

        var document = new CadDocument
        {
            Name = "station",
            Entities = [floor, dais, daisTop, plinth, seat, sibling],
        };
        CadVec.EnsureDefaultLayer(document);

        var isolated = CadWorkFrame.Isolate(document, [plinth.Id], "plinth", local: true, related: true);
        await Assert.That(isolated.Entities.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["plinth", "seat"]);

        var added = CadWorkFrame.IncludeSupports(document, isolated);
        await Assert.That(added).IsEqualTo(2);
        await Assert.That(isolated.Entities.Select(entity => entity.Name!).OrderBy(name => name).ToArray())
            .IsEquivalentTo(["dais", "dais-top", "plinth", "seat"]);
        await Assert.That(isolated.Entities.Any(entity => entity.Name == "floor")).IsFalse();
        await Assert.That(isolated.Entities.Any(entity => entity.Name == "console")).IsFalse();

        var localDais = isolated.Entities.Single(entity => entity.Name == "dais");
        await Assert.That(localDais.Center![1]).IsEqualTo(0.05f - 0.315f).Within(1e-4f);

        CadWorkFrame.Commit(document, isolated);
        await Assert.That(document.Entities.Count).IsEqualTo(6);
        await Assert.That(document.Entities.Single(entity => entity.Id == dais.Id).Center![1])
            .IsEqualTo(0.05f).Within(1e-4f);
    }

    private static CadEntity Box(string name, float[] center, float[] half, Guid? parent = null) =>
        new()
        {
            Name = name,
            Kind = "box",
            Center = center,
            HalfExtents = half,
            ParentId = parent,
            Properties = parent is { } id ? Parent(id) : null,
        };

    private static CadEntity Cylinder(string name, float[] center, float radius, float height, Guid parent) =>
        new()
        {
            Name = name,
            Kind = "cylinder",
            Center = center,
            Radius = radius,
            Height = height,
            ParentId = parent,
            Properties = Parent(parent),
        };

    private static Dictionary<string, JsonElement> Parent(Guid parent) => new()
    {
        ["physicalRelationship"] = JsonSerializer.SerializeToElement(new { parent }),
    };
}
