using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class GeometryValidationTests
{
    [Test]
    public async Task SeparatedSolids_PassColliderValidation()
    {
        var session = CadSession.Create("clear");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "left"), "left");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.040f, 0f, 0f), "right");

        var report = session.Validate();
        await Assert.That(report.Ok).IsTrue();
        await Assert.That(report.ColliderCount).IsEqualTo(2);
        await Assert.That(report.ErrorCount).IsEqualTo(0);
    }

    [Test]
    public async Task TouchingSolids_AreContactRatherThanIntersection()
    {
        var session = CadSession.Create("touch");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "left"), "left");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.020f, 0f, 0f), "right");

        var report = session.Validate();
        await Assert.That(report.Issues.Any(issue => issue.Code == "intersection")).IsFalse();
        await Assert.That(report.Ok).IsTrue();
    }

    [Test]
    public async Task OverlappingSolids_ReportIntersection()
    {
        var session = CadSession.Create("clash");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "left"), "left");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.010f, 0f, 0f), "right");

        var report = session.Validate();
        await Assert.That(report.Ok).IsFalse();
        await Assert.That(report.Issues.Any(issue => issue.Code == "intersection")).IsTrue();
        var hit = report.Issues.Single(issue => issue.Code == "intersection");
        await Assert.That(hit.OverlapVolumeM3).IsGreaterThan(1e-7f);
    }

    [Test]
    public async Task CutPlate_ValidatesTheRemainingBooleanSolid()
    {
        var session = CadSession.Create("cut");
        var plate = Body.Box(0.080f, 0.060f, 0.010f, "plate");
        plate -= plate.Top.Extrude(Sketch.Circle(diameter: 0.008f), through: true);
        session.Add(plate, "plate");

        var report = session.Validate();
        await Assert.That(report.ColliderCount).IsEqualTo(1);
        await Assert.That(report.Issues.Any(issue => issue.Code == "missingCollider")).IsFalse();
        await Assert.That(report.Issues.Any(issue => issue.Code == "emptyVolume")).IsFalse();
    }

    [Test]
    public async Task HoleFeature_ValidatesTheRemainingSolid()
    {
        var session = CadSession.Create("hole");
        session.Add(Body.Box(0.080f, 0.060f, 0.010f, "plate"), "plate");
        session.Hole("plate", "top", 0.008f);

        var report = session.Validate();
        await Assert.That(report.ColliderCount).IsEqualTo(1);
        await Assert.That(report.Issues.Any(issue => issue.Code == "intersection")).IsFalse();
        await Assert.That(report.Issues.Any(issue => issue.Code == "missingCollider")).IsFalse();
        await Assert.That(report.Issues.Any(issue => issue.Code == "emptyVolume")).IsFalse();
        await Assert.That(report.Issues.Any(issue => issue.Code == "openMesh")).IsFalse();
    }

    [Test]
    public async Task HiddenLeftoverCutter_IsSkippedByValidation()
    {
        var session = CadSession.Create("hidden");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "stock"), "stock");
        session.Add(Body.Box(0.020f, 0.020f, 0.020f, "cutter").Move(0.010f, 0f, 0f), "cutter");
        session.Document.Entities.Single(e => e.Name == "cutter").Visible = false;

        var report = session.Validate();
        await Assert.That(report.ColliderCount).IsEqualTo(1);
        await Assert.That(report.Issues.Any(issue => issue.Code == "intersection")).IsFalse();
        await Assert.That(report.Ok).IsTrue();
    }
}
