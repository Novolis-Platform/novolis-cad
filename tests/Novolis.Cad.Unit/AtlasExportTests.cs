using Novolis.Cad.Atlas;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public class AtlasExportTests
{
    [Test]
    public async Task House_Atlas_Writes_Png_And_Svg_Without_Domain_Names()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cad-atlas-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var boxId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
            var document = new CadDocument
            {
                Name = "cottage",
                Layers = [new CadLayer { Id = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb"), Name = "WALL" }],
                Entities =
                [
                    new CadEntity
                    {
                        Id = boxId,
                        Kind = "box",
                        Name = "room-block",
                        Center = [0, 1, 0],
                        HalfExtents = [2, 1, 1.5f],
                    },
                ],
                Selections = new Dictionary<string, Guid[]> { ["ROOM"] = [boxId] },
            };
            CadDocumentFile.Save(document, Path.Combine(folder, "cottage.cadjson"));
            var atlas = new CadAtlasDocument
            {
                Name = "cottage-atlas",
                Document = "cottage.cadjson",
                Title = "Cottage",
                Sheets =
                [
                    new CadAtlasSheet { Group = "Building", Title = "General arrangement", Subject = "all" },
                    new CadAtlasSheet { Group = "Rooms", Title = "ROOM", Subject = "selection", Selection = "ROOM" },
                ],
            };
            CadAtlasJson.Save(atlas, Path.Combine(folder, "cottage.cadatlas.json"));
            var output = Path.Combine(folder, "out");
            var index = CadAtlasExport.WriteFile(Path.Combine(folder, "cottage.cadatlas.json"), output);
            await Assert.That(index.Count).IsEqualTo(2);
            await Assert.That(File.Exists(Path.Combine(output, index[0].Plate))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(output, index[0].Image))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(output, index[0].PlateSvg))).IsTrue();
            await Assert.That(File.ReadAllText(Path.Combine(output, index[0].PlateSvg))).Contains("data-cad-id");
            await Assert.That(File.ReadAllText(Path.Combine(output, "index.html"))).Contains("Cottage");
            await Assert.That(File.ReadAllText(Path.Combine(output, index[0].PlateSvg)).Contains("Calypso", StringComparison.OrdinalIgnoreCase)).IsFalse();
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    [Test]
    public async Task Selections_Read_From_Properties_Bag()
    {
        var id = Guid.NewGuid();
        var document = new CadDocument
        {
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["selections"] = System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<string, Guid[]> { ["A"] = [id] }),
            },
        };
        var selections = CadSelections.Read(document);
        await Assert.That(selections["A"][0]).IsEqualTo(id);
    }
}
