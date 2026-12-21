using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadQueryTests
{
    [Test]
    public async Task PlateHole_CutsMeshAndWritesPreview()
    {
        var plate = CadModel.Workplane(CadPlane.Xz)
            .Box(0.080f, 0.010f, 0.060f)
            .Faces(CadFace.PlusY);

        await Assert.That(plate.Origin.Y).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(plate.Face).IsEqualTo(CadFace.PlusY);

        var solid = plate.Workplane().Hole(0.008f);
        var doc = solid.Document;
        await Assert.That(CadQuery.Find(doc, CadEntityKind.Box).Count).IsEqualTo(1);
        await Assert.That(CadQuery.Find(doc, CadEntityKind.Cylinder).Count).IsEqualTo(1);
        var booleanHit = CadQuery.Find(doc, CadEntityKind.Boolean).Single();
        var boolean = doc.Entities.Single(e => e.Id == booleanHit.Id);
        await Assert.That(boolean.Operation).IsEqualTo("subtract");

        var boxMesh = CadStlWriter.Collect(
            CadModel.Workplane(CadPlane.Xz).Box(0.080f, 0.010f, 0.060f).Document);
        var holeMesh = CadStlWriter.Collect(doc, boolean.Id);
        await Assert.That(holeMesh.TriangleCount).IsGreaterThan(boxMesh.TriangleCount);
        await Assert.That(HitsAlongY(holeMesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(boxMesh, 0f, 0f)).IsGreaterThan(0);
        await Assert.That(OpeningRadius(holeMesh, 0f)).IsEqualTo(0.004f).Within(0.001f);
        await Assert.That(OpeningRadius(holeMesh, MathF.PI / 4f)).IsEqualTo(0.004f).Within(0.001f);
        await Assert.That(OpeningRadius(holeMesh, MathF.PI / 2f)).IsEqualTo(0.004f).Within(0.001f);

        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-query-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cadPath = Path.Combine(dir, "plate.cadjson");
            var stlPath = Path.Combine(dir, "plate.stl");
            var pngPath = Path.Combine(dir, "plate.png");
            var svgPath = Path.Combine(dir, "plate.svg");
            solid.Save(cadPath);
            solid.ExportStl(stlPath);
            solid.ExportPng(pngPath);
            solid.ExportSvg(svgPath, view => view.Orbit(30).Elevation(25).Size(320, 240));

            var loaded = CadQuery.Load(cadPath);
            await Assert.That(loaded.Entities.Count).IsEqualTo(doc.Entities.Count);
            var describe = CadQuery.Describe(loaded);
            await Assert.That(describe).Contains("Boolean=1");
            var bounds = CadQuery.Bounds(loaded);
            await Assert.That(bounds.Size.X).IsEqualTo(0.080f).Within(1e-4f);
            await Assert.That(CadQuery.Find(loaded, CadEntityKind.Boolean).Count).IsEqualTo(1);
            await Assert.That(File.ReadAllText(stlPath)).Contains("facet normal");
            await Assert.That(File.ReadAllBytes(pngPath)[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            await Assert.That(File.ReadAllText(svgPath)).Contains("<polygon");

            var reloaded = CadModel.Load(cadPath);
            reloaded.ExportPng(Path.Combine(dir, "reloaded.png"), view => view.Orbit(45).Elevation(45));
            await Assert.That(File.Exists(Path.Combine(dir, "reloaded.png"))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task RectExtrude_BecomesBox()
    {
        var model = CadModel.Workplane(CadPlane.Xz).Rect(0.04f, 0.02f).Extrude(0.01f);
        var boxId = CadQuery.Find(model.Document, CadEntityKind.Box).Single().Id;
        var box = model.Document.Entities.Single(e => e.Id == boxId);
        await Assert.That(box.HalfExtents![0]).IsEqualTo(0.02f).Within(1e-5f);
        await Assert.That(box.HalfExtents[1]).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(box.HalfExtents[2]).IsEqualTo(0.01f).Within(1e-5f);
    }

    [Test]
    public async Task CircleExtrude_BecomesCylinder()
    {
        var model = CadModel.Workplane(CadPlane.Xz).Circle(0.01f).Extrude(0.02f);
        var cylId = CadQuery.Find(model.Document, CadEntityKind.Cylinder).Single().Id;
        var cyl = model.Document.Entities.Single(e => e.Id == cylId);
        await Assert.That(cyl.Radius).IsEqualTo(0.01f);
        await Assert.That(cyl.Height).IsEqualTo(0.02f);
    }

    [Test]
    public async Task SideHole_CutsAlongFaceNormal()
    {
        var plate = CadModel.Workplane(CadPlane.Xz)
            .Box(0.080f, 0.040f, 0.060f)
            .Faces(CadFace.PlusX)
            .Workplane()
            .Hole(0.008f);
        var booleanId = CadQuery.Find(plate.Document, CadEntityKind.Boolean).Single().Id;
        var boolean = plate.Document.Entities.Single(e => e.Id == booleanId);
        var mesh = CadStlWriter.Collect(plate.Document, boolean.Id);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(12);
        await Assert.That(HitsAlongX(mesh, 0f, 0f)).IsEqualTo(0);
    }

    [Test]
    public async Task ConeAndWedge_Tessellate()
    {
        var cone = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "cone",
            Center = [0, 0, 0],
            Radius = 1,
            Height = 2,
        });
        var wedge = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "wedge",
            Center = [0, 0, 0],
            HalfExtents = [1, 0.5f, 0.25f],
        });
        await Assert.That(cone).IsNotNull();
        await Assert.That(cone!.TriangleCount).IsGreaterThan(10);
        await Assert.That(wedge).IsNotNull();
        await Assert.That(wedge!.TriangleCount).IsGreaterThan(4);
    }

    [Test]
    public async Task CadScript_Run_WritesOutputs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-script-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            var stl = Path.Combine(dir, "plate.stl");
            var png = Path.Combine(dir, "plate.png");
            var code = CadScript.Run(
                ["--out", cad, "--stl", stl, "--png", png],
                () => CadModel.Workplane(CadPlane.Xz).Box(0.08f, 0.01f, 0.06f).Model);
            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.Exists(cad)).IsTrue();
            await Assert.That(File.Exists(stl)).IsTrue();
            await Assert.That(File.Exists(png)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static float OpeningRadius(EditableMesh mesh, float angle)
    {
        var dx = MathF.Cos(angle);
        var dz = MathF.Sin(angle);
        for (var r = 0f; r <= 0.008f; r += 0.0001f)
        {
            if (TopCovered(mesh, dx * r, dz * r))
                return r;
        }

        return 0.008f;
    }

    private static bool TopCovered(EditableMesh mesh, float x, float z)
    {
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (a.Y < 0.0049f || b.Y < 0.0049f || c.Y < 0.0049f)
                continue;
            if (PointInTriangleXz(x, z, a, b, c))
                return true;
        }

        return false;
    }

    private static bool PointInTriangleXz(float px, float pz, Vector3 a, Vector3 b, Vector3 c)
    {
        var v0x = c.X - a.X;
        var v0z = c.Z - a.Z;
        var v1x = b.X - a.X;
        var v1z = b.Z - a.Z;
        var v2x = px - a.X;
        var v2z = pz - a.Z;
        var dot00 = v0x * v0x + v0z * v0z;
        var dot01 = v0x * v1x + v0z * v1z;
        var dot02 = v0x * v2x + v0z * v2z;
        var dot11 = v1x * v1x + v1z * v1z;
        var dot12 = v1x * v2x + v1z * v2z;
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-20f)
            return false;
        var inv = 1f / denom;
        var u = (dot11 * dot02 - dot01 * dot12) * inv;
        var v = (dot00 * dot12 - dot01 * dot02) * inv;
        return u >= -1e-5f && v >= -1e-5f && u + v <= 1f + 1e-5f;
    }

    private static int HitsAlongY(EditableMesh mesh, float x, float z)
    {
        var hits = 0;
        var origin = new System.Numerics.Vector3(x, 1f, z);
        var dir = -System.Numerics.Vector3.UnitY;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(origin, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return hits;
    }

    private static int HitsAlongX(EditableMesh mesh, float y, float z)
    {
        var hits = 0;
        var origin = new System.Numerics.Vector3(1f, y, z);
        var dir = -System.Numerics.Vector3.UnitX;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(origin, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return hits;
    }

    private static bool RayHits(System.Numerics.Vector3 origin, System.Numerics.Vector3 dir, System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c)
    {
        const float eps = 1e-7f;
        var e1 = b - a;
        var e2 = c - a;
        var p = System.Numerics.Vector3.Cross(dir, e2);
        var det = System.Numerics.Vector3.Dot(e1, p);
        if (MathF.Abs(det) < eps)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = System.Numerics.Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = System.Numerics.Vector3.Cross(tvec, e1);
        var v = System.Numerics.Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        var t = System.Numerics.Vector3.Dot(e2, q) * inv;
        return t > eps;
    }
}
