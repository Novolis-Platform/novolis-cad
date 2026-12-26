using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadSolidReshapeTests
{
    [Test]
    public async Task Slope_TurnsSteppedCylindersIntoOneCircularFrustum()
    {
        var dais = new CadEntity
        {
            Name = "dais",
            Kind = "cylinder",
            Center = CadVec.Xyz(0, 0.05f, 0),
            Radius = 1.2f,
            Height = 0.1f,
        };
        var top = new CadEntity
        {
            Name = "dais-top",
            Kind = "cylinder",
            Center = CadVec.Xyz(0, 0.16f, 0),
            Radius = 0.9f,
            Height = 0.12f,
        };
        var chair = new CadEntity
        {
            Name = "chair",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.4f, 0),
            HalfExtents = CadVec.Xyz(0.2f, 0.2f, 0.2f),
            ParentId = top.Id,
        };
        var document = new CadDocument { Entities = [dais, top, chair] };

        var host = CadSolidReshape.Slope(document, [dais.Id, top.Id]);
        await Assert.That(host).IsEqualTo(dais.Id);
        await Assert.That(dais.Kind).IsEqualTo("cone");
        await Assert.That(dais.Radius).IsEqualTo(1.2f);
        await Assert.That(dais.RadiusTop).IsEqualTo(0.9f);
        await Assert.That(dais.Height).IsGreaterThan(0.2f);
        await Assert.That(document.Entities.Any(entity => entity.Id == top.Id)).IsFalse();
        await Assert.That(chair.ParentId).IsEqualTo(dais.Id);
    }

    [Test]
    public async Task Slope_TurnsSteppedBoxesIntoOneWedge()
    {
        var lower = new CadEntity
        {
            Name = "step",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.05f, 0),
            HalfExtents = CadVec.Xyz(1.2f, 0.05f, 1.2f),
        };
        var upper = new CadEntity
        {
            Name = "step-top",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.16f, 0),
            HalfExtents = CadVec.Xyz(0.9f, 0.06f, 0.9f),
        };
        var document = new CadDocument { Entities = [lower, upper] };
        CadSolidReshape.Slope(document, [lower.Id, upper.Id]);
        await Assert.That(lower.Kind).IsEqualTo("wedge");
        await Assert.That(document.Entities.Any(entity => entity.Id == upper.Id)).IsFalse();
    }

    [Test]
    public async Task Column_TurnsBoxIntoCylinder()
    {
        var plinth = new CadEntity
        {
            Name = "plinth",
            Kind = "box",
            Center = CadVec.Xyz(0, 0.26f, 0),
            HalfExtents = CadVec.Xyz(0.22f, 0.16f, 0.2f),
        };
        var document = new CadDocument { Entities = [plinth] };
        CadSolidReshape.Column(document, plinth.Id);
        await Assert.That(plinth.Kind).IsEqualTo("cylinder");
        await Assert.That(plinth.Radius).IsEqualTo(0.2f);
        await Assert.That(plinth.Height).IsEqualTo(0.32f);
        await Assert.That(plinth.HalfExtents).IsNull();
    }
}
