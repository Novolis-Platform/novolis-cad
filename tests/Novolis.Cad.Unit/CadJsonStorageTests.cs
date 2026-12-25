using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadJsonStorageTests
{
    [Test]
    public async Task CompactArrays_OmitDefaults_AndRoundTrip()
    {
        var box = new CadEntity
        {
            Kind = "box",
            Name = "plinth",
            Points = [[0f, 1f, 2f], [0.25f, 0.5f, 0.125f]],
            Radius = 0f,
            Visible = true,
            Tags = ["bridge", "plinth"],
        };
        var mesh = new CadEntity
        {
            Kind = "mesh",
            Name = "panel",
            MeshVertices = [[0f, 0f, 0f], [1f, 0f, 0f], [0f, 1f, 0f]],
            MeshIndices = [0, 1, 2],
            Visible = false,
        };
        box.Properties = new()
        {
            ["offsetM"] = JsonSerializer.SerializeToElement(new[] { -0.1f, 0f, 0.2f }),
            ["fittedProfile"] = JsonSerializer.SerializeToElement(new
            {
                Kind = "box",
                Stock = new { L = new[] { -1f, 0f, 0f }, H = new[] { 1f, 0.2f, 0.1f } },
            }),
        };
        var doc = new CadDocument { Name = "storage", Entities = [box, mesh] };
        var json = JsonSerializer.Serialize(doc, CadJson.Options);

        await Assert.That(json).Contains("\"points\": [[0,1,2],[0.25,0.5,0.125]]");
        await Assert.That(json).Contains("\"meshVertices\": [[0,0,0],[1,0,0],[0,1,0]]");
        await Assert.That(json).Contains("\"meshIndices\": [0,1,2]");
        await Assert.That(json).Contains("\"offsetM\": [-0.1,0,0.2]");
        await Assert.That(json).Contains("\"L\": [-1,0,0]");
        await Assert.That(json).DoesNotContain("\"radius\"");
        await Assert.That(json).DoesNotContain("\"mergeAtPlane\"");
        await Assert.That(json).Contains("\"visible\": false");
        await Assert.That(json.Split("\"visible\"").Length - 1).IsEqualTo(1);

        var loaded = JsonSerializer.Deserialize<CadDocument>(json, CadJson.Options)!;
        await Assert.That(loaded.Entities.Single(e => e.Name == "plinth").Visible).IsTrue();
        await Assert.That(loaded.Entities.Single(e => e.Name == "plinth").Radius).IsEqualTo(0f);
        await Assert.That(loaded.Entities.Single(e => e.Name == "panel").Visible).IsFalse();
        await Assert.That(loaded.Entities.Single(e => e.Name == "panel").MeshIndices).IsEquivalentTo([0, 1, 2]);

        var legacy = """
        {"format":"novolis.cad","schemaVersion":1,"name":"old","entities":[{"id":"2559af48-bd27-ef10-fbf7-cd9fcc423c23","name":"box","kind":"box","visible":true,"radius":0,"points":[[0,0,0],[1,1,1]]}]}
        """;
        var old = JsonSerializer.Deserialize<CadDocument>(legacy, CadJson.Options)!;
        await Assert.That(old.Entities.Single().Visible).IsTrue();
        await Assert.That(old.Entities.Single().Points![1][0]).IsEqualTo(1f);
    }

    [Test]
    public async Task Level_WritesCurrentKey_AndLoadsPreviousKey()
    {
        var entity = new CadEntity { Kind = "space", Name = "hold", Level = 2 };
        var json = JsonSerializer.Serialize(entity, CadJson.Options);
        await Assert.That(json).Contains("\"level\": 2");
        await Assert.That(json).DoesNotContain("\"deck\"");

        var loaded = JsonSerializer.Deserialize<CadEntity>(json, CadJson.Options)!;
        await Assert.That(loaded.Level).IsEqualTo(2);

        var previous = """
        {"id":"2559af48-bd27-ef10-fbf7-cd9fcc423c23","name":"hold","kind":"space","deck":3}
        """;
        var old = JsonSerializer.Deserialize<CadEntity>(previous, CadJson.Options)!;
        await Assert.That(old.Level).IsEqualTo(3);
    }
}
