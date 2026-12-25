using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadFingerprintTests
{
    [Test]
    public async Task GeometryAndAppearanceAreIndependent()
    {
        var box = new CadEntity { Kind = "box", Name = "sample", Points = [[0,0,0],[1,1,1]] };
        var doc = new CadDocument { Entities = [box] };
        var before = CadFingerprints.Evaluate(doc);
        box.Color = [1,0,0];
        var paint = CadFingerprints.Evaluate(doc);
        await Assert.That(before.Geometry).IsEqualTo(paint.Geometry);
        await Assert.That(before.Appearance).IsNotEqualTo(paint.Appearance);
        box.Points![1][0] = 2;
        var moved = CadFingerprints.Evaluate(doc);
        await Assert.That(before.Geometry).IsNotEqualTo(moved.Geometry);
        await Assert.That(before.Physics).IsNotEqualTo(moved.Physics);
        await Assert.That(CadFingerprints.Matches(new Dictionary<string,string>(),new Dictionary<string,string>{{"new","file"}})).IsFalse();
    }
}
