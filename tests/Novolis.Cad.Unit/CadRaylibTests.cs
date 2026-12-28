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
    public async Task DefaultVolumes_StayEmptyForPartsAndCoverSpaces()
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
        await Assert.That(volumes.Length).IsEqualTo(1);
        await Assert.That(volumes[0].Half.X).IsGreaterThan(1.5f);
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
            var written = CadRaylib.RenderDocument(dir, plate.Document, RenderPreset.Preview, views: ["iso"]);
            await Assert.That(written.Count).IsEqualTo(1);
            await Assert.That(File.Exists(written[0])).IsTrue();
            await Assert.That(File.ReadAllBytes(written[0])[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            await Assert.That(new FileInfo(written[0]).Length).IsGreaterThan(1000);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
