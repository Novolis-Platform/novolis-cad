using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class BodyTests
{
    [Test]
    public async Task BoxFaces_UseNamedFrames()
    {
        var box = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        await Assert.That(box.Top.Normal).IsEqualTo(Vector3.UnitY);
        await Assert.That(box.Top.Right).IsEqualTo(Vector3.UnitX);
        await Assert.That(box.Top.Up).IsEqualTo(-Vector3.UnitZ);
        await Assert.That(box.Top.Center.World.Y).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(box.Front.Normal).IsEqualTo(-Vector3.UnitZ);
        await Assert.That(box.Front.Right).IsEqualTo(-Vector3.UnitX);
        await Assert.That(box.Front.Up).IsEqualTo(Vector3.UnitY);
        await Assert.That(box.Bottom.Corners.TL.World.X).IsEqualTo(-0.050f).Within(1e-5f);
    }

    [Test]
    public async Task MountingPlate_BossHoleAndCornerHoles()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        var operandCount = plate.Document.Entities.Count;
        plate += plate.Top.Extrude(Sketch.Rect(0.030f, 0.030f), amount: 0.020f);
        plate -= plate.Top.Extrude(Sketch.Circle(diameter: 0.012f), through: true);

        foreach (var corner in plate.Bottom.Corners)
        {
            var at = corner.Inset(dx: 0.008f, dy: 0.008f);
            plate -= plate.Bottom.Extrude(Sketch.Circle(0.005f), through: true, at: at);
        }

        await Assert.That(operandCount).IsEqualTo(1);
        var bounds = CadQuery.Bounds(plate.Document, plate.Name!);
        await Assert.That(bounds.Max.Y).IsEqualTo(0.025f).Within(1e-4f);
        await Assert.That(bounds.Min.Y).IsEqualTo(-0.005f).Within(1e-4f);

        var mesh = CadStlWriter.Collect(plate.Document, plate.RootId);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0.020f, 0f)).IsGreaterThan(0);
        await Assert.That(HitsAlongY(mesh, 0.042f, 0.022f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, -0.042f, 0.022f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0.042f, -0.022f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, -0.042f, -0.022f)).IsEqualTo(0);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();

        var moved = plate.Move(-0.070f, 0.012f, 0.010f);
        var movedMesh = CadStlWriter.Collect(moved.Document, moved.RootId);
        await Assert.That(movedMesh.FindBoundaryEdges()).IsEmpty();
        await Assert.That(HitsAlongY(movedMesh, -0.070f, 0.010f)).IsEqualTo(0);
    }

    [Test]
    public async Task OppositeFaceHoles_StayClosed()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        plate -= plate.Top.Extrude(Sketch.Circle(diameter: 0.012f), through: true);
        var at = plate.Bottom.Corners.TL.Inset(0.008f, 0.008f);
        plate -= plate.Bottom.Extrude(Sketch.Circle(0.005f), through: true, at: at);
        var mesh = CadStlWriter.Collect(plate.Document, plate.RootId);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, at.World.X, at.World.Z)).IsEqualTo(0);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task WeldedBracket_StaysClosed()
    {
        var left = Body.Box(0.060f, 0.012f, 0.040f, "left");
        var right = Body.Box(0.012f, 0.040f, 0.040f, "right").Move(0.024f, 0.014f, 0f);
        var bracket = Body.Weld(left, right);
        var mesh = CadStlWriter.Collect(bracket.Document, bracket.RootId);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(0);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task HoledBracketBushingAndShaft_StayClosed()
    {
        var stock = Body.Box(0.080f, 0.050f, 0.008f, "l-bracket");
        stock = stock.Top.Hole(0.006f, at: stock.Top.Center.Move(dx: 0.018f));
        var upright = Body.Box(0.008f, 0.050f, 0.040f, "upright");
        upright = upright.Front.Hole(0.006f);
        var bracket = Body.Weld(stock, upright.Move(-0.036f, 0.024f, 0f));
        var bracketMesh = CadStlWriter.Collect(bracket.Document, bracket.RootId);
        await Assert.That(HitsAlongY(bracketMesh, 0.018f, 0f)).IsEqualTo(0);
        await Assert.That(bracketMesh.FindBoundaryEdges()).IsEmpty();

        var tube = Body.Tube(0.024f, 0.016f, 0.028f, "flanged-bushing");
        var flange = Body.Cylinder(0.040f, 0.006f, "flange").Top.Hole(0.016f).Move(0f, -0.011f, 0f);
        var bushing = Body.Weld(tube, flange);
        var bushingMesh = CadStlWriter.Collect(bushing.Document, bushing.RootId);
        await Assert.That(HitsAlongY(bushingMesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(bushingMesh, 0.018f, 0f)).IsGreaterThan(0);
        await Assert.That(bushingMesh.FindBoundaryEdges()).IsEmpty();

        var shaft = Body.Weld(
            Body.Cylinder(0.024f, 0.020f, "stepped-shaft"),
            Body.Cylinder(0.016f, 0.030f, "mid").Move(0f, 0.025f, 0f),
            Body.Cylinder(0.010f, 0.020f, "tip").Move(0f, 0.050f, 0f));
        var shaftMesh = CadStlWriter.Collect(shaft.Document, shaft.RootId);
        await Assert.That(HitsAlongY(shaftMesh, 0f, 0f)).IsGreaterThan(0);
        await Assert.That(shaftMesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task FaceCenter_MissesSolid_Throws()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        plate -= plate.Top.Extrude(Sketch.Circle(0.020f), through: true);
        var threw = false;
        try
        {
            plate.Top.Extrude(Sketch.Circle(0.004f), amount: 0.005f);
        }
        catch (InvalidOperationException ex)
        {
            threw = ex.Message.Contains("top", StringComparison.OrdinalIgnoreCase);
        }

        await Assert.That(threw).IsTrue();
    }

    [Test]
    public async Task Union_LeavesOperandDocumentsUnchanged()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        var boss = plate.Top.Extrude(Sketch.Rect(0.030f, 0.030f), amount: 0.020f);
        var before = plate.Document.Entities.Count;
        var fused = plate + boss;
        await Assert.That(plate.Document.Entities.Count).IsEqualTo(before);
        await Assert.That(boss.Document.Entities.Count).IsEqualTo(1);
        await Assert.That(fused.Document.Entities.Count).IsGreaterThan(before);
    }

    [Test]
    public async Task HoleMovePlaceAndMirror_StayOnTheSolid()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate", color: [0.55f, 0.58f, 0.62f]);
        plate = plate.Top.Hole(0.012f);
        var mesh = CadStlWriter.Collect(plate.Document, plate.RootId);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsEqualTo(0);
        var root = plate.Document.Entities.Single(entity => entity.Id == plate.RootId);
        await Assert.That(root.Color![0]).IsEqualTo(0.55f);

        var moved = plate.Move(0.010f, 0f, 0f);
        await Assert.That(moved.Bounds.Center.X).IsEqualTo(0.010f).Within(1e-4f);
        await Assert.That(plate.Bounds.Center.X).IsEqualTo(0f).Within(1e-4f);

        var peg = Body.Box(0.010f, 0.010f, 0.020f, "peg");
        var placed = Body.Place(peg, plate.Top, plate.Top.Center.Move(dx: 0.030f));
        await Assert.That(placed.Bounds.Min.Y).IsEqualTo(plate.Bounds.Max.Y).Within(2e-4f);
        await Assert.That(placed.Bounds.Center.X).IsEqualTo(0.030f).Within(1e-4f);

        var mirrored = placed.Mirror();
        await Assert.That(mirrored.Bounds.Center.X).IsEqualTo(-0.030f).Within(1e-4f);

        var tube = Body.Cylinder(0.020f, 0.030f, "tube");
        tube = tube.Top.Hole(0.008f);
        var boss = tube.WallAt(90f).Extrude(Sketch.Circle(0.006f), amount: 0.008f);
        await Assert.That(boss.Bounds.Max.Z).IsGreaterThan(0.010f);
    }

    [Test]
    public async Task Snapshot_IsWiderThanOneTile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-body-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var plate = Body.Box(0.040f, 0.020f, 0.010f, "plate");
            var png = Path.Combine(dir, "plate.png");
            plate.Snapshot(png);
            await Assert.That(File.Exists(png)).IsTrue();
            await Assert.That(PngWidth(png)).IsGreaterThan(400);

            var cad = Path.Combine(dir, "plate.cadjson");
            var sheet = Path.Combine(dir, "script.png");
            var code = CadScript.Run(
                ["--out", cad, "--snapshot", sheet],
                () => CadModel.Workplane(CadPlane.Xz).Box(0.040f, 0.010f, 0.020f).Model);
            await Assert.That(code).IsEqualTo(0);
            await Assert.That(PngWidth(sheet)).IsGreaterThan(400);

            var bodyCad = Path.Combine(dir, "body.cadjson");
            var bodySheet = Path.Combine(dir, "body.png");
            var bodyCode = CadScript.Run(
                ["--out", bodyCad, "--snapshot", bodySheet],
                () => Body.Box(0.040f, 0.020f, 0.010f, "plate"));
            await Assert.That(bodyCode).IsEqualTo(0);
            await Assert.That(File.Exists(bodyCad)).IsTrue();
            await Assert.That(PngWidth(bodySheet)).IsGreaterThan(400);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task OffCenterBoss_KeepsEndFaceAndCutsAHole()
    {
        var plate = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        plate += plate.Top.Extrude(Sketch.Rect(0.020f, 0.020f), amount: 0.020f, at: plate.Top.Center.Move(dx: 0.030f));
        var end = plate.Face("end");
        await Assert.That(end.Origin.Y).IsEqualTo(0.025f).Within(1e-4f);
        await Assert.That(end.Origin.X).IsEqualTo(0.030f).Within(1e-4f);
        plate = end.Hole(0.006f);
        var mesh = CadStlWriter.Collect(plate.Document, plate.RootId);
        await Assert.That(HitsAlongY(mesh, 0.030f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsGreaterThan(0);
    }

    [Test]
    public async Task Rotate_NinetyDegrees_SwapsBounds()
    {
        var box = Body.Box(0.100f, 0.060f, 0.010f, "plate");
        var turned = box.Rotate(Vector3.UnitY, 90f);
        await Assert.That(turned.Bounds.Size.X).IsEqualTo(0.060f).Within(1e-4f);
        await Assert.That(turned.Bounds.Size.Z).IsEqualTo(0.100f).Within(1e-4f);
        await Assert.That(box.Bounds.Size.X).IsEqualTo(0.100f).Within(1e-4f);
    }

    [Test]
    public async Task ExtraPrimitivesAndSketches_EvaluateToMesh()
    {
        await AssertMesh(Body.Cone(0.040f, 0.030f, "cone"));
        await AssertMesh(Body.Wedge(0.040f, 0.030f, 0.020f, "wedge"));
        await AssertMesh(Body.Tube(0.040f, 0.020f, 0.030f, "tube"));
        await AssertMesh(Body.Pyramid(0.040f, 0.030f, 0.025f, "pyramid"));

        var plate = Body.Box(0.080f, 0.050f, 0.010f, "plate");
        var polygon = plate.Top.Extrude(
            Sketch.Polygon(new Vector2(-0.010f, -0.008f), new Vector2(0.010f, -0.008f), new Vector2(0f, 0.010f)),
            amount: 0.008f);
        var slot = plate.Top.Extrude(Sketch.Slot(0.030f, 0.010f), amount: 0.006f);
        var ellipse = plate.Top.Extrude(Sketch.Ellipse(0.024f, 0.012f), amount: 0.006f);
        await AssertMesh(polygon);
        await AssertMesh(slot);
        await AssertMesh(ellipse);
    }

    [Test]
    public async Task Weld_JoinsTouchingBoxesAndRejectsAGap()
    {
        var left = Body.Box(0.020f, 0.020f, 0.020f, "left");
        var right = Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.020f, 0f, 0f);
        var fused = Body.Weld(left, right);
        await Assert.That(fused.Bounds.Size.X).IsEqualTo(0.040f).Within(1e-4f);
        await AssertMesh(fused);

        var far = Body.Box(0.020f, 0.020f, 0.020f, "gap").Move(0.040f, 0f, 0f);
        var threw = false;
        try
        {
            Body.Weld(left, far);
        }
        catch (InvalidOperationException ex)
        {
            threw = ex.Message.Contains("gap", StringComparison.OrdinalIgnoreCase);
        }

        await Assert.That(threw).IsTrue();
    }

    [Test]
    public async Task CutSphere_KeepsSurfaceWhileTheSampleHits()
    {
        var ball = Body.Sphere(0.040f, "ball");
        var cut = ball - Body.Box(0.050f, 0.050f, 0.010f, "cap").Move(0f, 0.020f, 0f);
        var threw = false;
        try
        {
            _ = cut.Surface;
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        await Assert.That(threw).IsTrue();
        var intact = ball - Body.Box(0.010f, 0.010f, 0.010f, "chip").Move(0.020f, 0f, 0f);
        await Assert.That(intact.Surface.Normal).IsEqualTo(Vector3.UnitY);
    }

    private static async Task AssertMesh(Body body)
    {
        var mesh = CadStlWriter.Collect(body.Document, body.RootId);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(0);
    }

    private static int PngWidth(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19];
    }

    private static int HitsAlongY(EditableMesh mesh, float x, float z)
    {
        var hits = 0;
        var origin = new Vector3(x, 1f, z);
        var dir = -Vector3.UnitY;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(origin, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return hits;
    }

    private static bool RayHits(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c)
    {
        const float eps = 1e-7f;
        var e1 = b - a;
        var e2 = c - a;
        var p = Vector3.Cross(dir, e2);
        var det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < eps)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = Vector3.Cross(tvec, e1);
        var v = Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        var t = Vector3.Dot(e2, q) * inv;
        return t > eps;
    }
}
