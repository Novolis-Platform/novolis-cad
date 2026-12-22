using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;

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
        extrude.Height = 0.02f;
        var second = CadFeatureRebuild.Evaluate(doc)[extrude.Id];
        await Assert.That(MaxY(second)).IsGreaterThan(MaxY(first) + 0.005f);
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

    private static float MaxY(Novolis.Math.Geometry.EditableMesh mesh) =>
        mesh.Vertices.Max(v => v.Y);
}
