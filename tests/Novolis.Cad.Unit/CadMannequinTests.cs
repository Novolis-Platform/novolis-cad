using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using Novolis.Cad.SceneBridge;

namespace Novolis.Cad.Unit;

public sealed class CadMannequinTests
{
    [Test]
    public async Task Stand_IsDefaultAdultHeightAndNotASolid()
    {
        var session = CadSession.Create("crew");
        session.Add(Body.Box(0.8f, 0.8f, 0.1f, "plate"), "plate");
        var rig = session.Mannequin("Pilot");
        var figure = rig.Entity;

        await Assert.That(figure.IsMannequin()).IsTrue();
        await Assert.That(figure.IsSolid).IsFalse();
        await Assert.That(figure.MannequinPose()).IsEqualTo(CadMannequinPose.Stand);
        await Assert.That(CadMannequin.HeightOf(figure)).IsEqualTo(1.8f);
        await Assert.That(session.RootNames()).Contains("plate");
        await Assert.That(session.RootNames()).Contains("Pilot");

        var world = figure.SolveMannequin();
        await Assert.That(world.Position(CadMannequinPart.LeftFoot).Y).IsGreaterThan(0f);
        await Assert.That(CadMannequinSolver.HeadTop(world, 1.8f)).IsEqualTo(1.8f).Within(0.08f);
        await Assert.That(world.Position(CadMannequinPart.Head).Y).IsGreaterThan(world.Position(CadMannequinPart.Hips).Y);

        var report = session.Validate();
        await Assert.That(report.ColliderCount).IsEqualTo(1);
        var phys = new CadPhysExporter().Build(session.Document);
        await Assert.That(phys.Colliders.Any(collider => collider.EntityId == figure.Id)).IsFalse();
    }

    [Test]
    public async Task Sit_LowersHipsAndKeepsFeetOnTheFloor()
    {
        var session = CadSession.Create("seat");
        session.Mannequin("Crew", CadMannequinPose.Sit, x: 0.4f, z: -0.2f);
        var world = session.Rig("Crew").Entity.SolveMannequin();
        var stand = CadMannequinSolver.Solve(1.8f, CadMannequinAngles.FromPreset(CadMannequinPose.Stand), Vector3.Zero, 0f);

        await Assert.That(world.Position(CadMannequinPart.Hips).Y)
            .IsLessThan(stand.Position(CadMannequinPart.Hips).Y - 0.15f);
        await Assert.That(world.Position(CadMannequinPart.LeftFoot).Y).IsLessThan(0.12f);
        await Assert.That(world.Position(CadMannequinPart.RightFoot).Y).IsLessThan(0.12f);
        await Assert.That(world.Position(CadMannequinPart.LeftShin).Z)
            .IsGreaterThan(world.Position(CadMannequinPart.LeftThigh).Z - 0.02f);
        await Assert.That(session.Rig("Crew").Entity.Center![0]).IsEqualTo(0.4f);
        await Assert.That(CadMannequinSolver.HeadTop(world, 1.8f)).IsLessThan(1.55f);
        await Assert.That(CadQuery.Bounds(session.Document).Max.Y).IsLessThan(1.65f);
    }

    [Test]
    public async Task Joints_SnapToHumanExtremes()
    {
        var session = CadSession.Create("limits");
        var rig = session.Mannequin("Pilot");
        rig.Knee(CadMannequinSide.Left, 200f)
            .Knee(CadMannequinSide.Right, -12f)
            .Elbow(CadMannequinSide.Left, 180f);

        var joints = rig.Entity.Joints!;
        await Assert.That(joints["leftKnee"]).IsEqualTo(140f);
        await Assert.That(joints.ContainsKey("rightKnee")).IsFalse();
        await Assert.That(joints["leftElbow"]).IsEqualTo(145f);

        rig.Sit()
            .Joint(CadMannequinJoint.LeftHipPitch, 200f)
            .NeckYaw(-90f);
        joints = rig.Entity.Joints!;
        await Assert.That(joints["leftHipPitch"]).IsEqualTo(120f);
        await Assert.That(joints["neckYaw"]).IsEqualTo(-70f);
        await Assert.That(rig.Entity.MannequinPose()).IsEqualTo(CadMannequinPose.Sit);
    }

    [Test]
    public async Task PreviewAndScene_IncludeTheFigureWithoutMakingACollider()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-mannequin-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var session = CadSession.Create("figure");
            session.Mannequin("Pilot", CadMannequinPose.Stand);
            session.Rig("Pilot").Part(CadMannequinPart.LeftShin, 40f);

            var mesh = CadMannequinMesh.Tessellate(session.Rig("Pilot").Entity);
            await Assert.That(mesh.TriangleCount).IsGreaterThan(20);

            var scene = CadSceneBridge.ToSceneDocument(session.Document);
            await Assert.That(scene.Nodes.Count).IsGreaterThan(1);

            var png = Path.Combine(dir, "pilot.png");
            session.ExportPng(png);
            await Assert.That(File.ReadAllBytes(png)[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });

            var stl = Path.Combine(dir, "pilot.stl");
            session.ExportStl(stl);
            await Assert.That(File.Exists(stl)).IsTrue();
            var manufacturing = File.ReadAllText(stl);
            await Assert.That(manufacturing).DoesNotContain("facet normal");

            var named = Path.Combine(dir, "pilot-named.stl");
            session.ExportStl(named, "Pilot");
            await Assert.That(File.ReadAllText(named)).Contains("facet normal");

            var path = Path.Combine(dir, "pilot.cadjson");
            session.Save(path);
            var loaded = CadQuery.Load(path);
            var again = loaded.RequireMannequin("Pilot");
            await Assert.That(again.Joints!["leftKnee"]).IsEqualTo(40f);
            await Assert.That(CadQuery.Find(loaded, CadEntityKind.Mannequin).Count).IsEqualTo(1);
            await Assert.That(CadQuery.Describe(loaded)).Contains("Mannequin=1");
            await Assert.That(CadQuery.Bounds(loaded, "Pilot").Size.Y).IsGreaterThan(1.5f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Workplane_KeepsTheCurrentSolidAfterInsert()
    {
        var plate = CadModel.Workplane(CadPlane.Xz)
            .Box(0.4f, 0.02f, 0.3f)
            .Mannequin("Pilot", CadMannequinPose.Sit);
        await Assert.That(plate.Document.Entities.Any(e => e.Kind == "box")).IsTrue();
        await Assert.That(plate.Document.Entities.Any(e => e.IsMannequin())).IsTrue();
        plate.Hole(0.02f);
        await Assert.That(plate.Document.Entities.Any(e => e.Kind is "cylinder" or "hole" or "boolean")).IsTrue();
    }
}
