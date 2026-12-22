using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class SierraSedanTests
{
    [Test]
    public async Task SierraSedan_BuildsClosedBumpersAndWritesPreviews()
    {
        var car = SierraSedan1988.Build();
        await Assert.That(car.Name).IsEqualTo("Ford Sierra 1988 sedan");
        await Assert.That(car.Entities.Any(e => e.Name == "Body")).IsTrue();
        await Assert.That(car.Entities.Any(e => e.Name == "Bumper F")).IsTrue();
        await Assert.That(car.Entities.Any(e => e.Name == "Bumper R")).IsTrue();
        await Assert.That(car.Entities.Count(e => e.Name == "Tire")).IsEqualTo(4);

        await Assert.That(CadQuery.TryBounds(car, out var bounds)).IsTrue();
        await Assert.That(bounds.Size.Z).IsGreaterThan(4.2f);
        await Assert.That(bounds.Size.Z).IsLessThan(4.8f);
        await Assert.That(bounds.Size.X).IsGreaterThan(1.5f);
        await Assert.That(bounds.Size.X).IsLessThan(1.9f);
        await Assert.That(bounds.Max.Y).IsGreaterThan(1.3f);
        await Assert.That(bounds.Max.Y).IsLessThan(1.5f);
        await Assert.That(bounds.Min.Y).IsGreaterThan(-0.02f);

        var mesh = CadStlWriter.Collect(car);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(8000);

        var front = car.Entities.Single(e => e.Name == "Bumper F");
        var rear = car.Entities.Single(e => e.Name == "Bumper R");
        await Assert.That(CountFacing(front, Vector3.UnitZ)).IsGreaterThan(8);
        await Assert.That(CountFacing(rear, -Vector3.UnitZ)).IsGreaterThan(8);

        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-sierra-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var aim = bounds.Center;
            WriteView(car, Path.Combine(dir, "three-quarter.png"), 36f, 11f, aim, 6.2f);
            WriteView(car, Path.Combine(dir, "front.png"), 0f, 3f, aim, 5.0f);
            WriteView(car, Path.Combine(dir, "side.png"), 90f, 1.5f, aim, 6.5f);
            WriteView(car, Path.Combine(dir, "rear.png"), 180f, 4f, aim, 5.0f);
            foreach (var name in new[] { "three-quarter.png", "front.png", "side.png", "rear.png" })
            {
                var png = File.ReadAllBytes(Path.Combine(dir, name));
                await Assert.That(png[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
                await Assert.That(png.Length).IsGreaterThan(2000);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void WriteView(CadDocument document, string path, float orbit, float elevation, Vector3 aim, float distance)
    {
        CadPreview.WritePng(document, path, new CadView()
            .Orbit(orbit)
            .Elevation(elevation)
            .AimAt(aim)
            .Distance(distance)
            .Size(640, 400));
    }

    private static int CountFacing(CadEntity entity, Vector3 outward)
    {
        var verts = entity.MeshVertices!;
        var inds = entity.MeshIndices!;
        var count = 0;
        for (var i = 0; i < inds.Count; i += 3)
        {
            var a = To(verts[inds[i]]);
            var b = To(verts[inds[i + 1]]);
            var c = To(verts[inds[i + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-12f)
                continue;
            if (Vector3.Dot(Vector3.Normalize(normal), outward) > 0.7f)
                count++;
        }

        return count;
    }

    private static Vector3 To(float[] v) => new(v[0], v[1], v[2]);
}
