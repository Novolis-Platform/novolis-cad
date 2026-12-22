using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadSessionTests
{
    [Test]
    public async Task OpenHoleAndKeepSiblingSolid()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "pair.cadjson");
            var session = CadSession.Create("pair");
            session.Add(Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
            session.Add(Body.Cylinder(0.012f, 0.020f, "pin").Move(0.060f, 0f, 0f), "pin");
            session.Save(path);

            var opened = CadSession.Open(path);
            var plate = opened.Solid("plate");
            opened.Replace("plate", plate.Top.Hole(0.008f));
            opened.Save(path);

            var again = CadSession.Open(path);
            await Assert.That(again.RootNames()).Contains("plate");
            await Assert.That(again.RootNames()).Contains("pin");
            var bounds = CadQuery.Bounds(again.Document, "plate");
            await Assert.That(bounds.Size.X).IsEqualTo(0.080f).Within(1e-4f);
            await Assert.That(again.Faces("plate").Count).IsGreaterThan(0);
            var stl = Path.Combine(dir, "plate.stl");
            again.ExportStl(stl, "plate");
            await Assert.That(File.ReadAllText(stl)).Contains("facet normal");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task ImportStlRoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-session-stl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stl = Path.Combine(dir, "box.stl");
            Body.Box(0.020f, 0.010f, 0.010f, "box").ExportStl(stl);
            var session = CadSession.Create("imported");
            session.ImportStl(stl, "box");
            await Assert.That(session.RootNames()).Contains("box");
            var bounds = CadQuery.Bounds(session.Document, "box");
            await Assert.That(bounds.Size.X).IsEqualTo(0.020f).Within(2e-4f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
