using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class SweepTests
{
    [Test]
    public async Task RotationCatchesThinObstructionBetweenEndpoints()
    {
        var bar = new SwingBox(.5,0,.5,.0001,0,1,0,0,0,MathF.PI/2);
        var pin = new SwingBox(.7,.2,.0001,.0001,0,1,0,0,0,0);
        await Assert.That(PlanarSweep.Check(bar with { To=0 },pin).State).IsEqualTo(SweepState.Clear);
        await Assert.That(PlanarSweep.Check(bar with { From=bar.To },pin).State).IsEqualTo(SweepState.Clear);
        await Assert.That(PlanarSweep.Check(bar,pin).State).IsEqualTo(SweepState.Intersection);
        await Assert.That(PlanarSweep.Check(bar,pin,1).State).IsEqualTo(SweepState.Unresolved);
        await Assert.That(PlanarSweep.Check(bar,pin with { Z=1.01 }).State).IsEqualTo(SweepState.Clear);
    }

    [Test]
    public async Task InterferenceRequiresBothArmsToMove()
    {
        var a = new SwingBox(.5,0,.5,.01,0,1,0,0,0,MathF.PI/2);
        var b = new SwingBox(.7,1.2,.5,.01,0,1,1.2,1.2,0,MathF.PI/2);
        await Assert.That(PlanarSweep.Check(a with { To=0 },b).State).IsEqualTo(SweepState.Clear);
        await Assert.That(PlanarSweep.Check(a,b with { To=0 }).State).IsEqualTo(SweepState.Clear);
        await Assert.That(PlanarSweep.Check(a,b).State).IsEqualTo(SweepState.Intersection);
    }
}