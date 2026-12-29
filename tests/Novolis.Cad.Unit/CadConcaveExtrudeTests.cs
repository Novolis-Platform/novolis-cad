using System.Numerics;
using Novolis.Cad.SceneBridge.Tessellation;

namespace Novolis.Cad.Unit;

public sealed class CadConcaveExtrudeTests
{
    [Test]
    public async Task StarCapCoversOnlyItsProfile()
    {
        Vector3[] profile = [new(0,0,1),new(-.2f,0,.2f),new(-.7f,0,0),new(-.2f,0,-.2f),
            new(0,0,-1),new(.2f,0,-.2f),new(.7f,0,0),new(.2f,0,.2f)];
        var mesh = CadFeatureTessellator.Extrude(profile, Vector3.UnitY, .02f, "blind");
        var topArea = 0f;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (MathF.Abs(a.Y - .02f) > 1e-5f || MathF.Abs(b.Y - .02f) > 1e-5f || MathF.Abs(c.Y - .02f) > 1e-5f)
                continue;
            topArea += Vector3.Cross(b - a, c - a).Length() / 2f;
        }
        var twiceArea = 0f;
        for (var i = 0; i < profile.Length; i++)
        {
            var a = profile[i]; var b = profile[(i + 1) % profile.Length];
            twiceArea += a.X * b.Z - b.X * a.Z;
        }
        await Assert.That(topArea).IsEqualTo(MathF.Abs(twiceArea) / 2f).Within(1e-5f);
        await Assert.That(mesh.FindBoundaryEdges()).IsEmpty();
    }
}
