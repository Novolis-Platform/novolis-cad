using System.Numerics;
using ManifoldSharp;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadHollowOpeningTests
{
    [Test]
    public async Task ShellHostAliasSurvivesBodyBooleanImport()
    {
        var session = CadSession.Create("shell boolean");
        session.Add(Body.Box(4f, 4f, 4f, "hull"), "hull");
        CadFeatureAuthoring.AddShell(session.Document, session.RequireRoot("hull").Id, 0.1f);
        var addition = Body.Box(1f, 1f, 1f, "addition").Move(1.8f, 0f, 0f);

        session.Replace("hull", session.Solid("hull") + addition);

        var shell = session.Document.Entities.Single(e => CadFeatureKinds.Normalize(e.Kind) == CadFeatureKinds.Shell);
        await Assert.That(shell.SourceId).IsEqualTo(shell.TargetId);
        await Assert.That(session.Document.Entities.Any(e => e.Id == shell.SourceId)).IsTrue();
        var mesh = CadStlWriter.Collect(session.Document, session.RequireRoot("hull").Id);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(0);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }

    [Test]
    public async Task ShellWithDifferentSourceStillRejectsExternalDependency()
    {
        var session = CadSession.Create("invalid shell dependency");
        session.Add(Body.Box(4f, 4f, 4f, "hull"), "hull");
        var shell = CadFeatureAuthoring.AddShell(session.Document, session.RequireRoot("hull").Id, 0.1f);
        shell.SourceId = Guid.NewGuid();
        var initialCount = session.Document.Entities.Count;
        var rejected = false;
        try
        {
            _ = session.Solid("hull") + Body.Box(1f, 1f, 1f, "addition");
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        await Assert.That(rejected).IsTrue();
        await Assert.That(session.Document.Entities.Count).IsEqualTo(initialCount);
    }

    [Test]
    public async Task SeparateOpeningsInThinHollowShellRemainOpenAndManifold()
    {
        var session = CadSession.Create("thin shell openings");
        session.Add(Body.Box(15f, 23f, 3.2f, "hull"), "hull");
        CadFeatureAuthoring.AddShell(session.Document, session.RequireRoot("hull").Id, 0.02f);
        session.Hole("hull", "front", 2.5f, depth: 0.35f);
        session.Hole("hull", "front", 1f, depth: 0.35f, dx: -5.3f);
        session.Hole("hull", "front", 1f, depth: 0.35f, dx: 5.3f);
        var mesh = CadStlWriter.Collect(session.Document, session.RequireRoot("hull").Id);

        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
        await Assert.That(CadMeshMeasure.Volume(mesh)).IsGreaterThan(1f);
        await Assert.That(CadMeshMeasure.Volume(mesh)).IsLessThan(25f);
        await Assert.That(Hits(mesh, 0f)).IsEqualTo(0);
        await Assert.That(Hits(mesh, -5.3f)).IsEqualTo(0);
        await Assert.That(Hits(mesh, 5.3f)).IsEqualTo(0);
        await Assert.That(Hits(mesh, 3f)).IsGreaterThan(0);

        var raw = new MeshGL { NumProp = 3 };
        foreach (var v in mesh.Vertices)
            raw.VertProperties.AddRange([v.X, v.Y, v.Z]);
        foreach (var index in mesh.Indices)
            raw.TriVerts.Add((uint)index);
        var solid = Manifold.FromMeshGL(raw);
        await Assert.That(solid.Status()).IsEqualTo(Error.NoError);
        await Assert.That(solid.HasSelfIntersections()).IsFalse();
    }

    private static int Hits(EditableMesh mesh, float x)
    {
        var count = 0;
        var origin = new Vector3(x, 0.01f, -11.6f);
        var dir = Vector3.UnitZ;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(dir, e2);
            var det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-8f) continue;
            var t = origin - a;
            var u = Vector3.Dot(t, p) / det;
            if (u < 0f || u > 1f) continue;
            var q = Vector3.Cross(t, e1);
            var v = Vector3.Dot(dir, q) / det;
            var distance = Vector3.Dot(e2, q) / det;
            if (v >= 0f && u + v <= 1f && distance > 0f && distance < 0.3f) count++;
        }
        return count;
    }
}
