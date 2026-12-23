using Novolis.Cad.Query;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Unit;

public sealed class CadRenderCullTests
{
    [Test]
    public async Task KeepsTheVisibleWallAndDropsTheFarSide()
    {
        var wall = Box("wall", new V(0, 0, 2), new V(4, 4, .05f));
        var hidden = Box("hidden", new V(0, 0, 9), new V(.3f, .3f, .3f));
        var behind = Box("behind", new V(0, 0, -6), new V(.3f, .3f, .3f));
        var view = new CadRenderView("front", V.Zero, V.UnitZ, 35);
        var keep = CadRenderCull.ForView([wall, hidden, behind], [], view, 768, 432);
        await Assert.That(keep.Objects).Contains(0);
        await Assert.That(keep.Objects).DoesNotContain(1);
        await Assert.That(keep.Objects).DoesNotContain(2);
    }

    [Test]
    public async Task HaloKeepsANearbyBounceSurfaceAndItsLight()
    {
        var wall = Box("wall", new V(0, 0, 2), new V(4, 4, .05f));
        var bounce = Box("bounce", new V(0, 0, 3.4f), new V(.4f, .4f, .2f));
        var far = Box("far", new V(0, 0, 14), new V(.3f, .3f, .3f));
        var nearLamp = new CadAreaLight(new V(0, 1.2f, 2.6f), new V(0, 0, 2), 40, .4, .4, V.One);
        var farLamp = new CadAreaLight(new V(0, 1.2f, 16), new V(0, 0, 16), 40, .4, .4, V.One);
        var view = new CadRenderView("front", V.Zero, V.UnitZ, 35);
        var keep = CadRenderCull.ForView([wall, bounce, far], [nearLamp, farLamp], view, 768, 432);
        await Assert.That(keep.Objects).Contains(0);
        await Assert.That(keep.Objects).Contains(1);
        await Assert.That(keep.Objects).DoesNotContain(2);
        await Assert.That(keep.Lights).Contains(0);
        await Assert.That(keep.Lights).DoesNotContain(1);
    }

    static CadTourSolid Box(string name, V center, V half)
    {
        var vertices = Enumerable.Range(0, 8)
            .Select(i => center + half * new V((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))
            .ToArray();
        int[] indices = [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5];
        return new(vertices, indices, center, half, new V(180, 180, 180), name, Guid.NewGuid());
    }
}
