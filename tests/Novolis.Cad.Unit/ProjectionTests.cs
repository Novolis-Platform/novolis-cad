using System.Numerics;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public class ProjectionTests
{
    [Test]
    public async Task ProjectSignedAxesAndPreserveTransparentBackground()
    {
        var solid = new CadTourSolid([], [], Vector3.One, new(2, 3, 4), Vector3.Zero, "panel", Guid.Empty);
        var uv = CadProjection.Planar(solid, -3, 2);
        await Assert.That(uv(new(0, 4, -3))).IsEqualTo(Vector2.One);
        await Assert.That(uv(new(0, -2, 5))).IsEqualTo(Vector2.Zero);
        await Assert.That(CadProjection.Composite(Vector3.One, Vector3.Zero, 0)).IsEqualTo(Vector3.One);
        await Assert.That(CadProjection.Composite(Vector3.One, Vector3.Zero, 255)).IsEqualTo(Vector3.Zero);
    }
}
