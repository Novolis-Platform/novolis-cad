using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.Raylib;

namespace Novolis.Cad.Unit;

public sealed class CadCamerasFileTests
{
    [Test]
    public async Task SiblingPath_UsesModelStem()
    {
        await Assert.That(CadCamerasFile.SiblingPath(@"D:\parts\bracket.cadjson"))
            .IsEqualTo(Path.GetFullPath(@"D:\parts\bracket.cameras.json"));
    }

    [Test]
    public async Task Load_ReadsFovLensAndEmptyList()
    {
        var path = Path.Combine(Path.GetTempPath(), "novolis-cameras-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, """
            {
              "format": "novolis.cameras",
              "schemaVersion": 1,
              "cameras": [
                {
                  "name": "dock",
                  "eye": [-10.52, 7.45, 13.9],
                  "target": [-11.15, 5.35, 10.05],
                  "lensMm": 22,
                  "fillWatts": 18,
                  "aspect": 1.7777777777777777,
                  "near": 0.05,
                  "far": 400
                }
              ]
            }
            """);
        try
        {
            var loaded = CadCameras.Load(path);
            await Assert.That(loaded.Length).IsEqualTo(1);
            await Assert.That(loaded[0].LensMm).IsEqualTo(22);
            await Assert.That(loaded[0].HorizontalFovDeg).IsEqualTo(CadCameraOptics.HorizontalFovDeg(22)).Within(0.01);
            await Assert.That(loaded[0].FillWatts).IsEqualTo(18);
            await Assert.That(loaded[0].Aspect).IsEqualTo(1.7777777777777777);
            await Assert.That(loaded[0].Near).IsEqualTo(0.05);
            await Assert.That(CadRaylib.LoadCameras(path)[0].Name).IsEqualTo("dock");
        }
        finally
        {
            File.Delete(path);
        }

        var empty = Path.Combine(Path.GetTempPath(), "novolis-cameras-empty-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(empty, """{ "format": "novolis.cameras", "schemaVersion": 1, "cameras": [] }""");
        try
        {
            await Assert.That(CadCamerasFile.Load(empty).Cameras.Count).IsEqualTo(0);
            await Assert.That(() => CadRaylib.LoadCameras(empty)).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(empty);
        }
    }

    [Test]
    public async Task FovDeg_WinsOverLensMm()
    {
        var camera = new CadNamedCamera
        {
            Name = "hero",
            Eye = [0.2f, 0.1f, -0.4f],
            Target = [0f, 0f, 0f],
            LensMm = 50,
            FovDeg = 45,
        };
        var view = CadCameras.ToView(camera);
        await Assert.That(view.FovDeg).IsEqualTo(45);
        await Assert.That(view.LensMm).IsEqualTo(CadCameraOptics.LensMmFromHorizontalFov(45)).Within(0.001);
    }

    [Test]
    public async Task RenderDocument_UsesSiblingCameras()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cameras-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var cad = Path.Combine(dir, "plate.cadjson");
        try
        {
            var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
            CadQuery.Save(plate.Document, cad);
            File.WriteAllText(Path.Combine(dir, "plate.cameras.json"), """
                {
                  "format": "novolis.cameras",
                  "schemaVersion": 1,
                  "cameras": [
                    { "name": "hero", "group": "still", "eye": [0.2, 0.1, -0.4], "target": [0, 0, 0], "fovDeg": 40, "fillWatts": 1.5 }
                  ]
                }
                """);
            var document = CadQuery.Load(cad);
            var solids = CadTourSolids.Remaining(document);
            var views = CadCameras.Resolve(document, solids, cameras: null, views: ["all"]);
            await Assert.That(views.Length).IsEqualTo(1);
            await Assert.That(views[0].Name).IsEqualTo("hero");
            await Assert.That(views[0].FovDeg).IsEqualTo(40);
            var folder = Path.Combine(dir, "stills");
            var written = CadPreview.WritePngs(document, folder, views, 320, 180);
            await Assert.That(written.Count).IsEqualTo(1);
            await Assert.That(File.Exists(written[0])).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task Resolve_SkipsEmptySiblingCameraList()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cameras-empty-sibling-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var cad = Path.Combine(dir, "plate.cadjson");
        try
        {
            var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
            CadQuery.Save(plate.Document, cad);
            File.WriteAllText(Path.Combine(dir, "plate.cameras.json"), """
                { "format": "novolis.cameras", "schemaVersion": 1, "cameras": [] }
                """);
            var document = CadQuery.Load(cad);
            var solids = CadTourSolids.Remaining(document);
            await Assert.That(CadCameras.EmptySibling(document)).IsTrue();
            await Assert.That(CadCameras.Resolve(document, solids, cameras: null, views: null).Length).IsEqualTo(0);
            await Assert.That(CadCameras.Resolve(cad, document, solids, cameras: null, views: null).Length).IsEqualTo(0);
            await Assert.That(CadRaylib.RenderDocument(Path.Combine(dir, "stills"), document).Count).IsEqualTo(0);
            await Assert.That(CadCycles.RenderDocument(Path.Combine(dir, "cycles"), document).Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public async Task ToViews_UniquifiesRepeatedNamesWithGroup()
    {
        var document = new CadCamerasDocument
        {
            Cameras =
            [
                new() { Name = "bow", Group = "ship", Eye = [1, 2, 3], Target = [0, 0, 0], LensMm = 35 },
                new() { Name = "bow", Group = "review", Eye = [0, 2, 8], Target = [0, 0, 0], LensMm = 50 },
            ],
        };
        var all = CadCameras.ToViews(CadCamerasFile.Select(document));
        await Assert.That(all.Select(view => view.Name).ToArray()).IsEquivalentTo(["ship-bow", "review-bow"]);
        var ship = CadCameras.ToViews(CadCamerasFile.Select(document, group: "ship"));
        await Assert.That(ship.Length).IsEqualTo(1);
        await Assert.That(ship[0].Name).IsEqualTo("bow");
        var allNamed = CadCamerasFile.Select(document, names: ["all"]);
        await Assert.That(allNamed.Count).IsEqualTo(2);
    }
}
