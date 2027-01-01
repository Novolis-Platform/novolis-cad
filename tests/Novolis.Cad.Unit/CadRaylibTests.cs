using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.Raylib;
using Novolis.Cad.Rendering;

namespace Novolis.Cad.Unit;

public sealed class CadRaylibTests
{
    [Test]
    public async Task LoadCameras_ReadsNamedViews()
    {
        var path = Path.Combine(Path.GetTempPath(), "novolis-cad-cameras-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, """
            [
              { "name": "hero", "eye": [0.2, 0.1, -0.4], "target": [0, 0, 0], "lensMm": 50, "fillWatts": 1.5 }
            ]
            """);
        try
        {
            var cameras = CadRaylib.LoadCameras(path);
            await Assert.That(cameras.Length).IsEqualTo(1);
            await Assert.That(cameras[0].Name).IsEqualTo("hero");
            await Assert.That(cameras[0].LensMm).IsEqualTo(50);
            await Assert.That(cameras[0].FillWatts).IsEqualTo(1.5);
            await Assert.That(cameras[0].Eye.Z).IsEqualTo(-0.4f);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task DefaultVolumes_StayEmptyForPartsAndSpaces()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        var partSolids = CadTourSolids.Remaining(plate.Document);
        await Assert.That(CadRaylib.DefaultVolumes(plate.Document, partSolids).Length).IsEqualTo(0);

        var room = CadSession.Create("room");
        room.Add(Body.Box(4f, 3f, 2.4f, "shell"), "shell");
        room.Document.Entities.Add(new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = CadEntityKinds.ToSchema(CadEntityKind.Space),
            Name = "Living",
        });
        var roomSolids = CadTourSolids.Remaining(room.Document);
        var volumes = CadRaylib.DefaultVolumes(room.Document, roomSolids);
        await Assert.That(volumes.Length).IsEqualTo(0);
    }

    [Test]
    public async Task CameraMoves_StayOutsideTheSubject()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        var solids = CadTourSolids.Remaining(plate.Document);
        var orbit = CadCameraMoves.Orbit(solids, 8);
        await Assert.That(orbit.Length).IsEqualTo(8);
        await Assert.That(orbit.All(view => view.Eye != view.Target)).IsTrue();
        await Assert.That(() => CadCameraMoves.For("spin", solids)).Throws<ArgumentException>();
    }

    [Test]
    [NotInParallel("cad-raylib-gpu")]
    public async Task RenderDocument_WritesPreviewStillOnWindows()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var plate = Body.Box(0.080f, 0.060f, 0.010f, "plate", [0.72f, 0.74f, 0.76f]);
        plate = plate.Top.Hole(0.008f);
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-raylib-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            CadQuery.Save(plate.Document, Path.Combine(dir, "plate.cadjson"));
            File.WriteAllText(Path.Combine(dir, "plate.cameras.json"), """
                {
                  "format": "novolis.cameras",
                  "schemaVersion": 1,
                  "cameras": [
                    { "name": "hero", "eye": [0.18, 0.12, -0.22], "target": [0, 0, 0], "fovDeg": 40, "fillWatts": 1.5 },
                    { "name": "side", "eye": [0.22, 0.04, 0.02], "target": [0, 0, 0], "lensMm": 50, "fillWatts": 1.2 }
                  ]
                }
                """);
            var document = CadQuery.Load(Path.Combine(dir, "plate.cadjson"));
            var written = CadRaylib.RenderDocument(dir, document, RenderPreset.Preview);
            await Assert.That(written.Count).IsEqualTo(2);
            await Assert.That(File.Exists(Path.Combine(dir, "hero.png"))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(dir, "side.png"))).IsTrue();
            foreach (var path in written)
            {
                await Assert.That(File.Exists(path)).IsTrue();
                await Assert.That(File.ReadAllBytes(path)[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
                await Assert.That(new FileInfo(path).Length).IsGreaterThan(1000);
            }
        }
        finally
        {
            CadStills.Release();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    [NotInParallel("cad-raylib-gpu")]
    public async Task Render_LoadsFileAndWritesSiblingCameras()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var plate = Body.Box(0.080f, 0.060f, 0.010f, "plate", [0.72f, 0.74f, 0.76f]);
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-raylib-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            CadQuery.Save(plate.Document, cad);
            File.WriteAllText(Path.Combine(dir, "plate.cameras.json"), """
                {
                  "format": "novolis.cameras",
                  "schemaVersion": 1,
                  "cameras": [
                    { "name": "hero", "eye": [0.18, 0.12, -0.22], "target": [0, 0, 0], "fovDeg": 40, "fillWatts": 1.5 },
                    { "name": "side", "eye": [0.22, 0.04, 0.02], "target": [0, 0, 0], "lensMm": 50, "fillWatts": 1.2 }
                  ]
                }
                """);
            var output = Path.Combine(dir, "stills");
            var written = CadRaylib.Render(cad, RenderOptions.For(RenderPreset.Preview), output);
            await Assert.That(written.Count).IsEqualTo(2);
            await Assert.That(File.Exists(Path.Combine(output, "hero.png"))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(output, "side.png"))).IsTrue();
        }
        finally
        {
            CadStills.Release();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    [NotInParallel("cad-raylib-gpu")]
    public async Task RenderDocument_ThenMovie_ThenStill_KeepsRaylibContextHandoff()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var plate = Body.Box(0.080f, 0.060f, 0.010f, "plate", [0.72f, 0.74f, 0.76f]);
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-raylib-handoff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var first = CadRaylib.RenderDocument(dir, plate.Document, RenderPreset.Preview, views: ["iso"]);
            await Assert.That(File.Exists(first[0])).IsTrue();

            var movie = Path.Combine(dir, "orbit.mp4");
            CadRaylib.EncodeMove(movie, plate.Document, "orbit", RenderPreset.Preview, fps: 8, seconds: 0.25);
            await Assert.That(File.Exists(movie)).IsTrue();
            await Assert.That(new FileInfo(movie).Length).IsGreaterThan(32);

            var secondDir = Path.Combine(dir, "after");
            Directory.CreateDirectory(secondDir);
            var second = CadRaylib.RenderDocument(secondDir, plate.Document, RenderPreset.Preview, views: ["front"]);
            await Assert.That(File.Exists(second[0])).IsTrue();
            await Assert.That(new FileInfo(second[0]).Length).IsGreaterThan(1000);
        }
        finally
        {
            CadStills.Release();
            Directory.Delete(dir, recursive: true);
        }
    }
}
