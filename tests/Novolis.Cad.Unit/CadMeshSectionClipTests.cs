using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Cad.SceneBridge.Tessellation;

namespace Novolis.Cad.Unit;

public sealed class CadMeshSectionClipTests
{
    [Test]
    public async Task ClipBelow_CutsABoxAndCapsThePlane()
    {
        var box = new CadEntity
        {
            Kind = "box",
            Name = "Housing",
            Center = [0f, 0.5f, 0f],
            HalfExtents = [0.4f, 0.5f, 0.4f],
        };
        var mesh = CadSolidTessellator.TryTessellate(box)!;
        var clipped = CadMeshSectionClip.ClipBelow(mesh, 0.6f);

        await Assert.That(clipped.TriangleCount).IsGreaterThan(0);
        await Assert.That(clipped.Vertices.Max(vertex => vertex.Y)).IsLessThanOrEqualTo(0.6001f);
        await Assert.That(clipped.Vertices.Any(vertex => System.Math.Abs(vertex.Y - 0.6f) < 1e-3f)).IsTrue();
        await Assert.That(CadMeshSectionClip.Crosses(mesh, 0.6f)).IsTrue();
        await Assert.That(CadMeshSectionClip.Crosses(mesh, 2f)).IsFalse();
    }

    [Test]
    public async Task ClipBelow_LeavesAShellCavityOpen()
    {
        var doc = new CadDocument { Name = "housing" };
        CadVec.EnsureDefaultLayer(doc);
        var box = new CadEntity
        {
            Kind = "box",
            Name = "Housing",
            Center = [0f, 0.5f, 0f],
            HalfExtents = [0.4f, 0.5f, 0.4f],
            LayerId = CadVec.EnsureDefaultLayer(doc),
        };
        doc.Entities.Add(box);
        var shell = CadFeatureAuthoring.AddShell(doc, box.Id, 0.08f);
        var mesh = CadFeatureRebuild.Evaluate(doc)[shell.Id];
        var clipped = CadMeshSectionClip.ClipBelow(mesh, 0.6f);
        var cavityCovered = clipped.Vertices.Any(vertex =>
            System.Math.Abs(vertex.Y - 0.6f) < 1e-3f
            && System.Math.Abs(vertex.X) < 0.2f
            && System.Math.Abs(vertex.Z) < 0.2f);

        await Assert.That(CadMeshSectionClip.Crosses(mesh, 0.6f)).IsTrue();
        await Assert.That(cavityCovered).IsFalse();
        await Assert.That(clipped.Vertices.Any(vertex => System.Math.Abs(vertex.Y - 0.6f) < 1e-3f)).IsTrue();
    }
}
