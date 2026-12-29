using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge;
using Novolis.Cad.SceneBridge.Tessellation;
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
        await Assert.That(HasConsistentEdgeDirections(mesh)).IsTrue();
        await Assert.That(CadMeshMeasure.SignedVolume(mesh)).IsGreaterThan(0f);
        await Assert.That(HasDegenerateTriangles(mesh)).IsFalse();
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
        await Assert.That(HasConsistentEdgeDirections(mesh)).IsTrue();
        await Assert.That(CadMeshMeasure.SignedVolume(mesh)).IsGreaterThan(0f);
        await Assert.That(HasDegenerateTriangles(mesh)).IsFalse();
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
    public async Task Loft_MirroredProfilesProduceMirroredSideFacets()
    {
        IReadOnlyList<Vector3> aft = [new(0, 1.2f, 0), new(1, 1, 0), new(2, 0, 0), new(1, -0.8f, 0), new(0, -1, 0), new(-1, -0.8f, 0), new(-2, 0, 0), new(-1, 1, 0)];
        IReadOnlyList<Vector3> forward = [new(0, 0.7f, 3), new(0.5f, 0.6f, 3), new(1, 0, 3), new(0.5f, -0.5f, 3), new(0, -0.7f, 3), new(-0.5f, -0.5f, 3), new(-1, 0, 3), new(-0.5f, 0.6f, 3)];
        var mesh = CadFeatureTessellator.Loft([aft, forward]);
        var facets = new HashSet<string>();
        var mirrored = new HashSet<string>();
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var points = new[] { mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]] };
            if (points.All(p => p.Z == 0) || points.All(p => p.Z == 3)) continue;
            facets.Add(Key(points));
            mirrored.Add(Key(points.Select(p => new Vector3(-p.X, p.Y, p.Z))));
        }
        await Assert.That(facets.SetEquals(mirrored)).IsTrue();

        static string Key(IEnumerable<Vector3> points) => string.Join("|", points
            .Select(p => FormattableString.Invariant($"{(int)MathF.Round(p.X * 10000)},{(int)MathF.Round(p.Y * 10000)},{(int)MathF.Round(p.Z * 10000)}"))
            .Order(StringComparer.Ordinal));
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

    private static bool HasConsistentEdgeDirections(EditableMesh mesh)
    {
        var balance = new Dictionary<(int, int), int>();
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            Add(mesh.Indices[i], mesh.Indices[i + 1]);
            Add(mesh.Indices[i + 1], mesh.Indices[i + 2]);
            Add(mesh.Indices[i + 2], mesh.Indices[i]);
        }
        return balance.Values.All(value => value == 0);

        void Add(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            balance[key] = balance.GetValueOrDefault(key) + (a < b ? 1 : -1);
        }
    }

    private static bool HasDegenerateTriangles(EditableMesh mesh)
    {
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (Vector3.Cross(b - a, c - a).LengthSquared() < 1e-18f) return true;
        }
        return false;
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
