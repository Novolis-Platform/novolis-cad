using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadFeatureHistoryTests
{
    [Test]
    public async Task Extrude_RebuildsWhenDepthChanges()
    {
        var doc = new CadDocument { Name = "plate" };
        CadVec.EnsureDefaultLayer(doc);
        var sketch = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [CadVec.Xyz(0, 0, 0), CadVec.Xyz(0.1f, 0, 0), CadVec.Xyz(0.1f, 0, 0.06f), CadVec.Xyz(0, 0, 0.06f)],
            0f);
        var extrude = CadFeatureAuthoring.AddExtrude(doc, sketch.Id, 0.01f);
        var first = CadFeatureRebuild.Evaluate(doc)[extrude.Id];
        var cached = CadFeatureRebuild.Evaluate(doc)[extrude.Id];
        await Assert.That(MaxY(cached)).IsEqualTo(MaxY(first));
        extrude.Height = 0.02f;
        var second = CadFeatureRebuild.Evaluate(doc)[extrude.Id];
        await Assert.That(MaxY(second)).IsGreaterThan(MaxY(first) + 0.005f);
    }

    [Test]
    public async Task Extrude_NegativeHeightReversesTheSketchNormal()
    {
        var doc = new CadDocument { Name = "reverse" };
        CadVec.EnsureDefaultLayer(doc);
        var sketch = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [CadVec.Xyz(0, 0, 0), CadVec.Xyz(0.1f, 0, 0), CadVec.Xyz(0.1f, 0, 0.06f), CadVec.Xyz(0, 0, 0.06f)],
            0f);
        var extrude = CadFeatureAuthoring.AddExtrude(doc, sketch.Id, -0.02f);
        var mesh = CadFeatureRebuild.Evaluate(doc)[extrude.Id];
        await Assert.That(MinY(mesh)).IsEqualTo(-0.02f).Within(1e-5f);
        await Assert.That(MaxY(mesh)).IsEqualTo(0f).Within(1e-5f);
    }

    [Test]
    public async Task Hole_CutsThroughAndStaysEditable()
    {
        var session = CadSession.Create("bracket");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.1f, 0.06f, 0.01f, "plate"), "plate");
        session.Hole("plate", "top", 0.008f);
        var hole = session.Document.Entities.Single(e => e.Kind == "hole");
        await Assert.That(session.RootNames()).Contains("plate");
        var mesh = CadFeatureRebuild.Evaluate(session.Document)[hole.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(12);

        hole.Radius = 0.006f;
        var wider = CadFeatureRebuild.Evaluate(session.Document)[hole.Id];
        await Assert.That(wider.TriangleCount).IsGreaterThan(0);
        var report = new CadModelEvaluator().Evaluate(session.Document);
        await Assert.That(report.CadMeshes.ContainsKey(hole.Id)).IsTrue();
    }

    [Test]
    public async Task Hole_OpensThePlateAndGrowsWhenRadiusChanges()
    {
        var session = CadSession.Create("plate-hole");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
        var boxMesh = CadStlWriter.Collect(session.Document, session.RequireRoot("plate").Id);
        await Assert.That(HitsAlongY(boxMesh, 0f, 0f)).IsGreaterThan(0);

        session.Hole("plate", "top", 0.008f);
        var hole = session.Document.Entities.Single(e => e.Kind == "hole");
        var cut = CadStlWriter.Collect(session.Document, hole.Id);
        await Assert.That(HitsAlongY(cut, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(cut, 0.020f, 0f)).IsGreaterThan(0);
        await Assert.That(cut.FindBoundaryEdges()).IsEmpty();
        var firstOpening = OpeningRadius(cut, 0f, MaxY(cut));
        await Assert.That(firstOpening).IsEqualTo(0.004f).Within(0.001f);

        hole.Radius = 0.006f;
        var wider = CadStlWriter.Collect(session.Document, hole.Id);
        var secondOpening = OpeningRadius(wider, 0f, MaxY(wider));
        await Assert.That(secondOpening).IsGreaterThan(firstOpening + 0.001f);
        await Assert.That(secondOpening).IsEqualTo(0.006f).Within(0.0012f);
        await Assert.That(HitsAlongY(wider, 0f, 0f)).IsEqualTo(0);
        await Assert.That(wider.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task FourHoles_StayOpenAndClosed()
    {
        var session = CadSession.Create("plate-two-holes");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
        session.Hole("plate", "top", 0.008f);
        session.Hole("plate", "top", 0.005f, dx: 0.020f, dy: 0.010f);
        session.Hole("plate", "top", 0.005f, dx: -0.020f, dy: 0.010f);
        session.Hole("plate", "top", 0.005f, dx: 0.020f, dy: -0.015f);
        await Assert.That(session.Document.Entities.Count(e => e.Kind == "hole")).IsEqualTo(4);
        await Assert.That(session.RootNames()).Contains("plate");
        var mesh = CadStlWriter.Collect(session.Document, session.RequireRoot("plate").Id);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0.020f, -0.010f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, -0.020f, -0.010f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0.020f, 0.015f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, -0.020f, 0.015f)).IsGreaterThan(0);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task Hole_RoundTripsThroughCadjson()
    {
        var session = CadSession.Create("roundtrip");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
        session.Hole("plate", "top", 0.008f);
        var before = CadStlWriter.Collect(session.Document, session.RequireRoot("plate").Id);

        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-feature-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "plate.cadjson");
            session.Save(path);
            var loaded = CadSession.Open(path);
            await Assert.That(loaded.RootNames()).Contains("plate");
            await Assert.That(loaded.Document.Entities.Count(e => e.Kind == "hole")).IsEqualTo(1);
            var after = CadStlWriter.Collect(loaded.Document, loaded.RequireRoot("plate").Id);
            await Assert.That(HitsAlongY(after, 0f, 0f)).IsEqualTo(0);
            await Assert.That(after.TriangleCount).IsEqualTo(before.TriangleCount);
            await Assert.That(CadMeshMeasure.Volume(after)).IsEqualTo(CadMeshMeasure.Volume(before)).Within(1e-8f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Fillet_ChangesBoxMesh()
    {
        var doc = new CadDocument { Name = "block" };
        CadVec.EnsureDefaultLayer(doc);
        var box = new CadEntity
        {
            Name = "block",
            Kind = "box",
            Center = [0, 0.01f, 0],
            HalfExtents = [0.02f, 0.01f, 0.015f],
        };
        doc.Entities.Add(box);
        var fillet = CadFeatureAuthoring.AddFillet(doc, box.Id, 0.003f);
        var mesh = CadFeatureRebuild.Evaluate(doc)[fillet.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(12);
        await Assert.That(CadConsumedOperands.Collect(doc).Contains(box.Id)).IsTrue();
    }

    [Test]
    public async Task FilletAndChamfer_RemoveBoxCornersAndKeepOneRoot()
    {
        var session = CadSession.Create("dress");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.040f, 0.030f, 0.020f, "block"), "block");
        var box = session.RequireRoot("block");
        var source = CadStlWriter.Collect(session.Document, box.Id);
        await Assert.That(HasCorner(source, new Vector3(0.020f, 0.010f, 0.015f))).IsTrue();

        session.Fillet("block", 0.003f);
        var fillet = session.Document.Entities.Single(e => e.Kind == "fillet");
        await Assert.That(session.RootNames()).Contains("block");
        await Assert.That(CadConsumedOperands.Collect(session.Document).Contains(box.Id)).IsTrue();
        var filleted = CadStlWriter.Collect(session.Document, fillet.Id);
        await Assert.That(filleted.TriangleCount).IsGreaterThan(source.TriangleCount);
        await Assert.That(HasCorner(filleted, new Vector3(0.020f, 0.010f, 0.015f))).IsFalse();
        await Assert.That(CadMeshMeasure.Volume(filleted)).IsLessThan(CadMeshMeasure.Volume(source));

        var chamferSession = CadSession.Create("chamfer");
        chamferSession.Add(Novolis.Cad.Query.Bodies.Body.Box(0.040f, 0.030f, 0.020f, "block"), "block");
        chamferSession.Chamfer("block", 0.002f);
        var chamfer = chamferSession.Document.Entities.Single(e => e.Kind == "chamfer");
        var chamfered = CadStlWriter.Collect(chamferSession.Document, chamfer.Id);
        await Assert.That(HasCorner(chamfered, new Vector3(0.020f, 0.010f, 0.015f))).IsFalse();
        await Assert.That(CadMeshMeasure.Volume(chamfered)).IsLessThan(CadMeshMeasure.Volume(source));
    }

    [Test]
    public async Task CutExtrude_ConsumesTargetAndOpensTheSolid()
    {
        var doc = new CadDocument { Name = "cut" };
        CadVec.EnsureDefaultLayer(doc);
        var box = new CadEntity
        {
            Name = "plate",
            Kind = "box",
            Center = [0, 0, 0],
            HalfExtents = [0.04f, 0.005f, 0.03f],
        };
        doc.Entities.Add(box);
        var sketch = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [CadVec.Xyz(-0.008f, 0.005f, -0.006f), CadVec.Xyz(0.008f, 0.005f, -0.006f), CadVec.Xyz(0.008f, 0.005f, 0.006f), CadVec.Xyz(-0.008f, 0.005f, 0.006f)],
            0.005f);
        var cut = CadFeatureAuthoring.AddExtrude(doc, sketch.Id, 0.012f, cut: true, targetId: box.Id, endCondition: "throughAll");
        cut.Name = "plate";

        await Assert.That(CadConsumedOperands.Collect(doc).Contains(box.Id)).IsTrue();
        var mesh = CadFeatureRebuild.Evaluate(doc)[cut.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(12);
        await Assert.That(HitsAlongY(mesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(mesh, 0.025f, 0f)).IsGreaterThan(0);
    }

    [Test]
    public async Task Revolve_BuildsASolidFromAClosedSketch()
    {
        var doc = new CadDocument { Name = "revolve" };
        CadVec.EnsureDefaultLayer(doc);
        var sketch = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [CadVec.Xyz(0.010f, 0, 0), CadVec.Xyz(0.016f, 0, 0), CadVec.Xyz(0.016f, 0.012f, 0), CadVec.Xyz(0.010f, 0.012f, 0)],
            0f);
        var revolve = CadFeatureAuthoring.AddRevolve(doc, sketch.Id, Vector3.Zero, Vector3.UnitY, 360f);
        var mesh = CadFeatureRebuild.Evaluate(doc)[revolve.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(24);
        await Assert.That(CadMeshMeasure.Volume(mesh)).IsGreaterThan(0f);
        var scene = CadSceneBridge.ToSceneDocument(doc);
        await Assert.That(scene.Nodes.OfType<Novolis.Modeling.MeshNode>().Any()).IsTrue();
    }

    [Test]
    public async Task SketchSolver_AppliesHorizontalAndDrivingLength()
    {
        var doc = new CadDocument { Name = "sketch" };
        CadVec.EnsureDefaultLayer(doc);
        var sketch = CadFeatureAuthoring.AddSketch(doc, CadSketchFrame.Ground());
        var line = new CadEntity { Kind = "line", A = CadVec.Xyz(0, 0, 0), B = CadVec.Xyz(0.04f, 0, 0.01f) };
        doc.Entities.Add(line);
        CadFeatureAuthoring.Attach(doc, sketch, line);
        CadFeatureAuthoring.AddRelation(doc, sketch, "horizontal", line.Id);
        await Assert.That(line.B![2]).IsEqualTo(0f).Within(1e-5f);
        CadFeatureAuthoring.AddDrivingDimension(doc, sketch, CadVec.To(line.A), CadVec.To(line.B), 0.05f);
        var length = (CadVec.To(line.B) - CadVec.To(line.A)).Length();
        await Assert.That(length).IsEqualTo(0.05f).Within(1e-4f);
    }

    [Test]
    public async Task SceneBridge_EmitsExtrudeMesh()
    {
        var doc = new CadDocument { Name = "boss" };
        CadVec.EnsureDefaultLayer(doc);
        var sketch = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [CadVec.Xyz(0, 0, 0), CadVec.Xyz(1, 0, 0), CadVec.Xyz(1, 0, 1), CadVec.Xyz(0, 0, 1)],
            0f);
        CadFeatureAuthoring.AddExtrude(doc, sketch.Id, 0.5f);
        var scene = CadSceneBridge.ToSceneDocument(doc);
        await Assert.That(scene.Nodes.OfType<Novolis.Modeling.MeshNode>().Any()).IsTrue();
    }

    private static float MaxY(EditableMesh mesh) =>
        mesh.Vertices.Max(v => v.Y);

    private static float MinY(EditableMesh mesh) =>
        mesh.Vertices.Min(v => v.Y);

    private static bool HasCorner(EditableMesh mesh, Vector3 corner) =>
        mesh.Vertices.Any(v => (v - corner).LengthSquared() <= 1e-10f);

    private static float OpeningRadius(EditableMesh mesh, float angle, float topY)
    {
        var dx = MathF.Cos(angle);
        var dz = MathF.Sin(angle);
        for (var r = 0f; r <= 0.012f; r += 0.0001f)
        {
            if (TopCovered(mesh, dx * r, dz * r, topY))
                return r;
        }

        return 0.012f;
    }

    private static bool TopCovered(EditableMesh mesh, float x, float z, float topY)
    {
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (a.Y < topY - 0.0002f || b.Y < topY - 0.0002f || c.Y < topY - 0.0002f)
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
