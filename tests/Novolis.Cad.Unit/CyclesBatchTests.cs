using Novolis.Cad.Rendering;
using Novolis.Cad.Query;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Unit;

public sealed class CyclesBatchTests
{
    [Test]
    public async Task ShardsAndWorkersPartitionEveryViewExactlyOnce()
    {
        var assignments = Enumerable.Range(0, 3)
            .Select(i => (RenderOptions.For(RenderPreset.Standard) with { Shards = 3, Shard = i, Workers = 2 }).Assign(17))
            .ToArray();
        var frames = assignments.SelectMany(shard => shard.SelectMany(worker => worker)).Order().ToArray();
        await Assert.That(frames.SequenceEqual(Enumerable.Range(0, 17))).IsTrue();
        await Assert.That(assignments.All(shard => shard.Length == 2)).IsTrue();
        await Assert.That(assignments[2][0].SequenceEqual(new[] { 2, 8, 14 })).IsTrue();
    }

    [Test]
    public async Task PresetsAndSparseWorkDoNotStartIdleWorkers()
    {
        var hero = RenderOptions.For(RenderPreset.Hero) with { Workers = 8 };
        await Assert.That(hero.Assign(2).Length).IsEqualTo(2);
        await Assert.That(hero.Width).IsEqualTo(3840);
        await Assert.That(hero.Height).IsEqualTo(2160);
        await Assert.That(hero.NoiseThreshold).IsLessThan(RenderOptions.For(RenderPreset.Standard).NoiseThreshold);
    }

    [Test]
    public async Task InvalidRequestsFailBeforeStartingBlender()
    {
        var options = RenderOptions.For(RenderPreset.Preview);
        foreach (var bad in new[] { options with { Shards = 2, Shard = 2 }, options with { Workers = 0 },
            options with { Samples = 0 }, options with { NoiseThreshold = double.NaN } })
            await Assert.That(() => bad.Assign(4)).Throws<ArgumentException>();
        var view = new CadRenderView("View", V.Zero, V.UnitZ, 25);
        await Assert.That(() => CadCycles.Render(".", [], _ => new(), [], [view, view with { Name = "view" }], options))
            .Throws<ArgumentException>();
        await Assert.That(() => CadCycles.Render(".", [], _ => new(), [], [view with { Name = "../escape" }], options))
            .Throws<ArgumentException>();
    }
}
