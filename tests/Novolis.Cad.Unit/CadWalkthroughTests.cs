using Novolis.Cad.Query;
using SkiaSharp;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Unit;

public sealed class CadWalkthroughTests
{
    [Test]
    public async Task PreviewSamplesVisibleSurfaceInWorldSpace()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.png");
        var panel = Panel();
        var view = new CadTourFrame("", "", new V(-1, 0, 0), 90, 0);
        try
        {
            V Sample(V p) => MathF.Abs(p.X - 1) > .001f ? V.Zero :
                p.Y > 0 ? new V(0, 200, 0) : new V(0, 0, 200);
            CadWalkthrough.Preview([panel], view, file, 64, 36, 30, null, 0, 0,
                new Dictionary<Guid, Func<V, V>> { [panel.EntityId] = Sample });
            using var image = SKBitmap.Decode(file);
            await Assert.That(image.GetPixel(32, 15).Green).IsGreaterThan((byte)100);
            await Assert.That(image.GetPixel(32, 21).Blue).IsGreaterThan((byte)100);
        }
        finally { File.Delete(file); }
    }

    [Test]
    public async Task PoseAndPreviewUseTheSameForwardAxis()
    {
        var view = new CadTourFrame("", "", V.Zero, 90, 0);
        await Assert.That(V.Distance(V.UnitX, view.Forward)).IsLessThan(.0001f);
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.png");
        try
        {
            CadWalkthrough.Preview([Panel()], view, file, 64, 36, 30);
            using var image = SKBitmap.Decode(file);
            var pixel = image.GetPixel(32, 18);
            await Assert.That(pixel.Red).IsGreaterThan(pixel.Blue);
            CadWalkthrough.Preview([Panel()], view, file, 64, 36, 30, ambientFill: .1f, fogDensity: 0);
            using var lit = SKBitmap.Decode(file);
            await Assert.That(lit.GetPixel(32, 18).Red).IsGreaterThan(pixel.Red);
        }
        finally { File.Delete(file); }
    }

    [Test]
    public async Task DetectsCrossingBetweenClearEndpoints()
    {
        var a = new CadTourFrame("", "", V.Zero, 0, 0);
        var b = a with { Pos = V.UnitX * 2 };
        CadWalkthrough.Check([Panel()], [a, b], V.UnitY * 3);
        await Assert.That(() => CadWalkthrough.Check([Panel()], [a, b])).Throws<InvalidDataException>();
    }

    [Test]
    public async Task RejectsMissingFramesBeforeEncoding()
    {
        await Assert.That(() => CadWalkthrough.Gif(Path.GetRandomFileName(), "clip.gif", 3, 1, 5))
            .Throws<FileNotFoundException>();
    }

    private static CadTourSolid Panel() => new(
        [new V(1,-1,-1), new V(1,1,-1), new V(1,0,1)], [0,1,2],
        V.UnitX, new V(0,1,1), V.UnitX * 255, "Panel", Guid.Empty);
}
