using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadRenderSelectionTests
{
    [Test]
    public async Task RemainingRoots_SelectingConsumedPlate_YieldsHoledResult()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        plate = plate.Top.Hole(0.008f);
        var plateId = plate.Document.Entities.First(entity => entity.Name == "plate").Id;
        var roots = CadRenderSelection.RemainingRoots(plate.Document, [plateId]);
        var remaining = CadTourSolids.Remaining(plate.Document, solidIds: [plateId]);
        await Assert.That(roots.Count).IsEqualTo(1);
        await Assert.That(remaining.Count).IsEqualTo(1);
        await Assert.That(remaining[0].EntityId).IsEqualTo(roots[0]);
        await Assert.That(remaining[0].Indices.Length).IsGreaterThan(12);
    }

    [Test]
    public async Task WritePng_Selection_WritesOnlyTheChosenSolid()
    {
        var document = new CadDocument { Name = "pair" };
        var left = new CadEntity
        {
            Kind = "box",
            Name = "left",
            Center = [-0.4f, 0.1f, 0f],
            HalfExtents = [0.1f, 0.1f, 0.1f],
        };
        var right = new CadEntity
        {
            Kind = "box",
            Name = "right",
            Center = [0.4f, 0.1f, 0f],
            HalfExtents = [0.1f, 0.1f, 0.1f],
        };
        document.Entities.Add(left);
        document.Entities.Add(right);
        var dir = Path.Combine(Path.GetTempPath(), "cad-select-png-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "right.png");
            CadPreview.WritePng(document, path, new CadView().Size(160, 120), solidIds: [right.Id]);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(new FileInfo(path).Length).IsGreaterThan(80);
            var collected = CadStlWriter.Collect(document, solidIds: [right.Id]);
            await Assert.That(collected.TriangleCount).IsGreaterThan(0);
            var whole = CadStlWriter.Collect(document);
            await Assert.That(whole.TriangleCount).IsGreaterThan(collected.TriangleCount);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
