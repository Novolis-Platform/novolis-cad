using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadSweepLoftShellTests
{
    [Test]
    public async Task Sweep_FollowsThePathAndStaysClosed()
    {
        var doc = new CadDocument { Name = "pipe" };
        CadVec.EnsureDefaultLayer(doc);
        var profile = new CadEntity
        {
            Name = "Profile",
            Kind = "circle",
            Center = CadVec.Xyz(0f, 0f, 0f),
            Radius = 0.05f,
            LayerId = CadVec.EnsureDefaultLayer(doc),
        };
        var path = new CadEntity
        {
            Name = "Path",
            Kind = "line",
            A = CadVec.Xyz(0f, 0f, 0f),
            B = CadVec.Xyz(0f, 0.4f, 0f),
            LayerId = profile.LayerId,
        };
        doc.Entities.Add(profile);
        doc.Entities.Add(path);
        var sweep = CadFeatureAuthoring.AddSweep(doc, profile.Id, path.Id);
        var mesh = CadFeatureRebuild.Evaluate(doc)[sweep.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(24);
        await Assert.That(MaxY(mesh)).IsGreaterThan(0.35f);
        await Assert.That(MinY(mesh)).IsLessThan(0.05f);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
        var report = new CadModelEvaluator().Evaluate(doc);
        await Assert.That(report.CadMeshes.ContainsKey(sweep.Id)).IsTrue();
    }

    [Test]
    public async Task Loft_JoinsTwoProfiles()
    {
        var doc = new CadDocument { Name = "transition" };
        CadVec.EnsureDefaultLayer(doc);
        var lower = Rect(doc, "Lower", 0f, 0.08f);
        var upper = Rect(doc, "Upper", 0.2f, 0.04f);
        var loft = CadFeatureAuthoring.AddLoft(doc, [lower.Id, upper.Id]);
        var mesh = CadFeatureRebuild.Evaluate(doc)[loft.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(24);
        await Assert.That(MaxY(mesh)).IsGreaterThan(0.18f);
        await Assert.That(MinY(mesh)).IsLessThan(0.02f);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task SketchFromPoints_KeepsAFrontHexAndLoftsAlongZ()
    {
        var doc = new CadDocument { Name = "hex-wedge" };
        CadVec.EnsureDefaultLayer(doc);
        var aft = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [
                CadVec.Xyz(0.9f, 2.4f, -1.2f),
                CadVec.Xyz(1.4f, 1.2f, -1.2f),
                CadVec.Xyz(0.9f, 0.1f, -1.2f),
                CadVec.Xyz(-0.9f, 0.1f, -1.2f),
                CadVec.Xyz(-1.4f, 1.2f, -1.2f),
                CadVec.Xyz(-0.9f, 2.4f, -1.2f),
            ],
            0f,
            "Aft hex");
        var bow = CadFeatureAuthoring.AddSketchFromPoints(
            doc,
            [
                CadVec.Xyz(0.6f, 1.8f, 1.1f),
                CadVec.Xyz(1.0f, 1.0f, 1.1f),
                CadVec.Xyz(0.6f, 0.3f, 1.1f),
                CadVec.Xyz(-0.6f, 0.3f, 1.1f),
                CadVec.Xyz(-1.0f, 1.0f, 1.1f),
                CadVec.Xyz(-0.6f, 1.8f, 1.1f),
            ],
            0f,
            "Bow hex");
        await Assert.That(aft.Normal![2]).IsEqualTo(1f).Within(0.001f);
        await Assert.That(bow.Normal![2]).IsEqualTo(1f).Within(0.001f);
        var loft = CadFeatureAuthoring.AddLoft(doc, [aft.Id, bow.Id]);
        var mesh = CadFeatureRebuild.Evaluate(doc)[loft.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(24);
        await Assert.That(mesh.Vertices.Max(v => v.Z)).IsGreaterThan(1.0f);
        await Assert.That(mesh.Vertices.Min(v => v.Z)).IsLessThan(-1.1f);
        await Assert.That(mesh.Vertices.Max(v => v.X)).IsGreaterThan(1.3f);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task Shell_HollowsABoxAndKeepsTheRootName()
    {
        var session = CadSession.Create("housing");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.08f, 0.06f, 0.04f, "housing"), "housing");
        var box = session.RequireRoot("housing");
        var boxMesh = CadStlWriter.Collect(session.Document, box.Id);
        var shell = CadFeatureAuthoring.AddShell(session.Document, box.Id, 0.005f);
        await Assert.That(shell.Name).IsEqualTo("housing");
        await Assert.That(CadConsumedOperands.Collect(session.Document).Contains(box.Id)).IsTrue();
        var mesh = CadFeatureRebuild.Evaluate(session.Document)[shell.Id];
        await Assert.That(mesh.TriangleCount).IsGreaterThan(boxMesh.TriangleCount);
        await Assert.That(session.RootNames()).Contains("housing");
    }

    private static CadEntity Rect(CadDocument document, string name, float y, float half)
    {
        var rect = new CadEntity
        {
            Name = name,
            Kind = "rect",
            A = CadVec.Xyz(-half, y, -half),
            B = CadVec.Xyz(half, y, half),
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(rect);
        return rect;
    }

    private static float MaxY(EditableMesh mesh)
    {
        var max = float.MinValue;
        foreach (var vertex in mesh.Vertices)
            max = MathF.Max(max, vertex.Y);
        return max;
    }

    private static float MinY(EditableMesh mesh)
    {
        var min = float.MaxValue;
        foreach (var vertex in mesh.Vertices)
            min = MathF.Min(min, vertex.Y);
        return min;
    }
}
