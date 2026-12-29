using System.Numerics;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.Raylib;

namespace Novolis.Cad.Unit;

public sealed class CadSmoothNormalsTests
{
    [Test]
    public async Task SmoothsShallowJoinAndKeepsSharpJoin()
    {
        Vector3[] vertices = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, -1, .2f)];
        int[] indices = [0, 1, 2, 1, 0, 3];
        var smooth = CadSmoothNormals.Calculate(vertices, indices, 35);
        await Assert.That(Vector3.Distance(smooth[0], smooth[4])).IsLessThan(1e-5f);
        var sharp = CadSmoothNormals.Calculate(vertices, indices, 5);
        await Assert.That(Vector3.Distance(sharp[0], sharp[4])).IsGreaterThan(.1f);
        await Assert.That(sharp[0].Z).IsEqualTo(1f).Within(1e-5f);
    }

    [Test]
    public async Task DocumentTagsReachRaylibResources()
    {
        var box = Body.Box(1, 1, 1, "tagged");
        box.Document.Entities.Single().Tags = ["smooth-shading"];
        var resources = CadCyclesResources.Translate(box.Document);
        await Assert.That(resources.Solids.Single().Tags).Contains("smooth-shading");
    }
}
