using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using SkiaSharp;

namespace Novolis.Cad.Unit;

public sealed class CadLookAtlasTests
{
    [Test]
    public async Task Bake_WritesAtlasWhenFaceHasLayeredDecals()
    {
        var session = CadSession.Create("atlas");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f);
        CadLook.AddDecal(session.Document, entity, "top", "bootprint", -0.015f, -0.02f, 0.03f, 0.04f, order: 1);
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        await Assert.That(CadLookAtlas.TryBake(session.Document, solid, entity, out var path, out var uv)).IsTrue();
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(uv.Length).IsEqualTo(solid.Indices.Length);
        await Assert.That(new FileInfo(path).Length).IsGreaterThan(100);
    }

    [Test]
    public async Task Preview_ShowsYellowTopAndLayeredBootprint()
    {
        var session = CadSession.Create("preview-look");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f);
        CadLook.AddDecal(session.Document, entity, "top", "bootprint", -0.015f, -0.02f, 0.03f, 0.04f, order: 1);
        var path = Path.Combine(Path.GetTempPath(), "cad-look-preview-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            CadPreview.WritePng(
                session.Document,
                path,
                new CadView().Orbit(0).Elevation(89).AimAt(0, 0, 0).Size(240, 180));
            using var image = SKBitmap.Decode(path);
            var yellow = 0;
            var dark = 0;
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    if (pixel.Red > 160 && pixel.Green > 110 && pixel.Blue < 90)
                        yellow++;
                    if (pixel.Red < 50 && pixel.Green < 50 && pixel.Blue < 50)
                        dark++;
                }
            }

            await Assert.That(yellow).IsGreaterThan(200);
            await Assert.That(dark).IsGreaterThan(8);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
