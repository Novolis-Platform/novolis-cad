using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadLookTests
{
    [Test]
    public async Task Decals_DefaultOrderIsZero_AndSortIsDeterministic()
    {
        var later = new CadFaceDecal { Name = "boot", Artwork = "bootprint", Order = 1, Width = 0.1f, Height = 0.1f };
        var first = new CadFaceDecal { Name = "stripe", Artwork = "warning-stripe", Width = 0.2f, Height = 0.05f };
        var sorted = CadDecalOrder.Sort([later, first]);
        await Assert.That(first.Order).IsEqualTo(0);
        await Assert.That(sorted[0].Name).IsEqualTo("stripe");
        await Assert.That(sorted[1].Name).IsEqualTo("boot");
    }

    [Test]
    public async Task SameOrder_RejectsOverlappingDecals()
    {
        var document = Plate();
        var entity = document.Entities.Single(item => item.Name == "plate");
        CadLook.AddDecal(document, entity, "top", "warning-stripe", -0.04f, -0.02f, 0.08f, 0.04f);
        await Assert.That(() => CadLook.AddDecal(document, entity, "top", "sticker", -0.02f, -0.01f, 0.04f, 0.04f))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task SameOrder_AllowsSeparatedDecals()
    {
        var document = Plate();
        var entity = document.Entities.Single(item => item.Name == "plate");
        CadLook.AddDecal(document, entity, "top", "sticker", -0.045f, -0.02f, 0.03f, 0.03f);
        CadLook.AddDecal(document, entity, "top", "sticker", 0.015f, -0.02f, 0.03f, 0.03f);
        var look = CadLook.Resolve(document, entity);
        var top = look.Faces.Single(face => face.Name == "top");
        await Assert.That(top.Decals.Count).IsEqualTo(2);
    }

    [Test]
    public async Task HigherOrder_CanLayerBootprintsOnWarningStripe()
    {
        var document = Plate();
        var entity = document.Entities.Single(item => item.Name == "plate");
        CadLook.Paint(document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f, order: 0);
        CadLook.AddDecal(document, entity, "top", "bootprint", -0.02f, -0.02f, 0.03f, 0.04f, order: 1);
        CadLook.AddDecal(document, entity, "top", "scorch", 0.00f, -0.01f, 0.025f, 0.025f, order: 2);
        var look = CadLook.Resolve(document, entity);
        var top = look.Faces.Single(face => face.Name == "top");
        await Assert.That(top.Coating).IsEqualTo("Industrial-yellow");
        await Assert.That(top.Decals.Select(decal => decal.Artwork).ToArray())
            .IsEquivalentTo(["warning-stripe", "bootprint", "scorch"]);
        await Assert.That(look.Material.Density).IsEqualTo(8000f);
    }

    [Test]
    public async Task OppositeFaces_CanCarryDifferentPaint()
    {
        var document = Plate();
        var entity = document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(document, entity, "Industrial-yellow", "top");
        CadLook.Paint(document, entity, "Cabin-white", "bottom");
        var look = CadLook.Resolve(document, entity);
        var top = look.Faces.Single(face => face.Name == "top");
        var bottom = look.Faces.Single(face => face.Name == "bottom");
        await Assert.That(top.Shade.Albedo[0]).IsGreaterThan(0.85f);
        await Assert.That(bottom.Shade.Albedo[0]).IsGreaterThan(0.8f);
        await Assert.That(bottom.Shade.Albedo[2]).IsGreaterThan(0.8f);
        await Assert.That(look.Material.Name).IsEqualTo("Stainless");
    }

    [Test]
    public async Task BooleanResult_InheritsTargetStock()
    {
        var document = Plate();
        var plate = document.Entities.Single(item => item.Name == "plate");
        var cut = new CadEntity
        {
            Name = "plate",
            Kind = "boolean",
            TargetId = plate.Id,
            LeftId = plate.Id,
        };
        document.Entities.Add(cut);
        var stock = CadLook.Stock(document, cut);
        await Assert.That(stock.Name).IsEqualTo("Stainless");
        await Assert.That(stock.Density).IsEqualTo(8000f);
    }

    private static CadDocument Plate()
    {
        var session = CadSession.Create("look");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        return session.Document;
    }
}
