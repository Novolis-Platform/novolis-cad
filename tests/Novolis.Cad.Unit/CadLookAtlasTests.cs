using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;
using SkiaSharp;

namespace Novolis.Cad.Unit;

public sealed class CadLookAtlasTests
{
    [Test]
    public async Task Bake_WritesAtlasWhenFaceHasLayeredDecals()
    {
        var session = CadSession.Create("atlas");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f);
        CadLook.AddDecal(session.Document, entity, "top", "bootprint", -0.015f, -0.02f, 0.03f, 0.04f, order: 1);
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        await Assert.That(CadLookAtlas.TryBake(session.Document, solid, entity, out var path, out var uv)).IsTrue();
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(uv.Length).IsEqualTo(solid.Indices.Length);
        await Assert.That(new FileInfo(path).Length).IsGreaterThan(100);
        var written = File.GetLastWriteTimeUtc(path);
        await Task.Delay(20);
        var moved = solid.Vertices.Select(vertex => vertex + new Vector3(4f, 0f, -2f)).ToArray();
        await Assert.That(CadLookAtlas.TryBake(session.Document, moved, solid.Indices, entity, out var reused, out var movedUv)).IsTrue();
        await Assert.That(reused).IsEqualTo(path);
        await Assert.That(File.GetLastWriteTimeUtc(path)).IsEqualTo(written);
        await Assert.That(movedUv.Length).IsEqualTo(uv.Length);
    }

    [Test]
    public async Task Preview_BakesFaceCoatAndDecals()
    {
        var session = CadSession.Create("preview-look");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.04f, -0.015f, 0.08f, 0.03f);
        CadLook.AddDecal(session.Document, entity, "top", "bootprint", -0.015f, -0.02f, 0.03f, 0.04f, order: 1);
        var path = Path.Combine(Path.GetTempPath(), "cad-look-preview-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            CadPreview.WritePng(
                session.Document,
                path,
                new CadView().Orbit(0).Elevation(89).AimAt(0, 0, 0).Size(240, 180));
            using var image = SKBitmap.Decode(path);
            var yellow = 0;
            var shaded = 0;
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    if (pixel.Red > 160 && pixel.Green > 110 && pixel.Blue < 90)
                        yellow++;
                    if (pixel.Red > 40 || pixel.Green > 40 || pixel.Blue > 40)
                        shaded++;
                }
            }

            await Assert.That(yellow).IsGreaterThan(200);
            await Assert.That(shaded).IsGreaterThan(200);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Test]
    public async Task FaceList_ReusesCachedFramesForTheSameEntity()
    {
        var session = CadSession.Create("face-cache");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        var first = CadLookFaces.List(session.Document, entity);
        var second = CadLookFaces.List(session.Document, entity);
        await Assert.That(first.Count).IsGreaterThan(0);
        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        CadLook.Paint(session.Document, entity, "Industrial-yellow", "top");
        var painted = CadLookFaces.List(session.Document, entity);
        await Assert.That(painted.Count).IsEqualTo(first.Count);
    }

    [Test]
    public async Task MeshFrames_MatchSessionAxisFramesForABox()
    {
        var session = CadSession.Create("mesh-frames");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        var listed = CadLookFaces.List(session.Document, entity);
        var meshed = CadLookFaces.FromMesh(entity, solid.Vertices, solid.Indices);
        foreach (var name in new[] { "top", "bottom", "front", "back", "left", "right" })
        {
            var sessionFace = listed.Single(face => face.Name == name);
            var meshFace = meshed.Single(face => face.Name == name);
            await Assert.That(Vector3.Distance(sessionFace.Origin, meshFace.Origin)).IsLessThan(0.0002f);
            await Assert.That(Vector3.Dot(sessionFace.Right, meshFace.Right)).IsGreaterThan(0.999f);
            await Assert.That(Vector3.Dot(sessionFace.Up, meshFace.Up)).IsGreaterThan(0.999f);
            await Assert.That(MathF.Abs(sessionFace.Width - meshFace.Width)).IsLessThan(0.0002f);
            await Assert.That(MathF.Abs(sessionFace.Height - meshFace.Height)).IsLessThan(0.0002f);
        }
    }

    [Test]
    public async Task Match_AssignsASlopedNormalToTheNearestFace()
    {
        var session = CadSession.Create("sloped-match");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        var faces = CadLookFaces.List(session.Document, entity);
        var sloped = Vector3.Normalize(new Vector3(0.15f, 0.70f, 0.55f));
        var hit = CadLookFaces.Match(faces, sloped);
        await Assert.That(hit).IsNotNull();
        await Assert.That(hit!.Value.Name).IsEqualTo("top");
        await Assert.That(Vector3.Dot(Vector3.Normalize(hit.Value.Normal), sloped)).IsLessThan(0.85f);
    }

    [Test]
    public async Task Match_AssignsAFortyFiveDegreeChamferToTheSideFace()
    {
        var session = CadSession.Create("chamfer-match");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        var faces = CadLookFaces.List(session.Document, entity);
        var chamfer = Vector3.Normalize(new Vector3(1f, 1f, 0f));
        var hit = CadLookFaces.Match(faces, chamfer);
        await Assert.That(hit).IsNotNull();
        await Assert.That(hit!.Value.Name).IsEqualTo("right");
    }

    [Test]
    public async Task StoredFace_UsesMeshExtentsAndWinsASlopedMatch()
    {
        var session = CadSession.Create("stored-glass");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        var normal = Vector3.Normalize(new Vector3(0.15f, 0.70f, 0.55f));
        entity.Faces =
        [
            new CadFaceLook
            {
                Name = "glass",
                Sample = [0f, 0f, 0f],
                Normal = [normal.X, normal.Y, normal.Z],
            },
        ];
        var listed = CadLookFaces.List(session.Document, entity).Single(face => face.Name == "glass");
        var meshed = CadLookFaces.FromMesh(entity, solid.Vertices, solid.Indices).Single(face => face.Name == "glass");
        await Assert.That(listed.Width).IsGreaterThan(0.05f);
        await Assert.That(listed.Height).IsGreaterThan(0.05f);
        await Assert.That(MathF.Abs(listed.Width - meshed.Width)).IsLessThan(0.0002f);
        await Assert.That(MathF.Abs(listed.Height - meshed.Height)).IsLessThan(0.0002f);
        var hit = CadLookFaces.Match(CadLookFaces.FromMesh(entity, solid.Vertices, solid.Indices), normal);
        await Assert.That(hit).IsNotNull();
        await Assert.That(hit!.Value.Name).IsEqualTo("glass");
    }

    [Test]
    public async Task Bake_PaintsADecalLargerThanTheFace()
    {
        var session = CadSession.Create("atlas-oversize");
        session.Add(Body.Box(0.100f, 0.060f, 0.012f, "plate"), "plate");
        var entity = session.Document.Entities.Single(item => item.Name == "plate");
        entity.Material = "Stainless";
        CadLook.AddDecal(session.Document, entity, "top", "warning-stripe", -0.08f, -0.04f, 0.16f, 0.08f);
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        await Assert.That(CadLookAtlas.TryBake(session.Document, solid, entity, out var path, out _)).IsTrue();
        using var atlas = SKBitmap.Decode(path);
        var painted = 0;
        for (var y = 0; y < atlas.Height; y += 4)
        {
            for (var x = 0; x < atlas.Width; x += 4)
            {
                var pixel = atlas.GetPixel(x, y);
                if (pixel.Red > 160 && pixel.Green > 110 && pixel.Blue < 90)
                    painted++;
            }
        }

        await Assert.That(painted).IsGreaterThan(20);
    }

    [Test]
    public async Task StoredFace_KeepsThePosedNormalWhenTheNameMatchesAnAxis()
    {
        var session = CadSession.Create("posed-top");
        session.Add(Body.Box(0.040f, 0.200f, 0.180f, "cushion"), "cushion");
        var entity = session.Document.Entities.Single(item => item.Name == "cushion");
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        entity.Faces =
        [
            new CadFaceLook
            {
                Name = "top",
                Sample = [0.020f, 0f, 0f],
                Normal = [1f, 0f, 0f],
            },
        ];
        var faces = CadLookFaces.FromMesh(entity, solid.Vertices, solid.Indices);
        var top = faces.Single(face => face.Name == "top");
        await Assert.That(Vector3.Dot(Vector3.Normalize(top.Normal), Vector3.UnitX)).IsGreaterThan(0.999f);
        await Assert.That(faces.Any(face => face.Name == "right")).IsFalse();
        var hit = CadLookFaces.Match(faces, Vector3.UnitX);
        await Assert.That(hit).IsNotNull();
        await Assert.That(hit!.Value.Name).IsEqualTo("top");
    }

    [Test]
    public async Task StoredFace_KeepsAuthoredTangentsAfterTheNormalTurns()
    {
        var session = CadSession.Create("posed-tangents");
        session.Add(Body.Box(0.268f, 0.040f, 0.106f, "pad"), "pad");
        var entity = session.Document.Entities.Single(item => item.Name == "pad");
        var solid = CadTourSolids.Remaining(session.Document, entity.Id).Single();
        entity.Faces =
        [
            new CadFaceLook
            {
                Name = "right",
                Sample = [0.020f, 0f, 0f],
                Normal = [0f, -1f, 0f],
                Right = [0f, 0f, -1f],
                Up = [1f, 0f, 0f],
            },
        ];
        var faces = CadLookFaces.FromMesh(entity, solid.Vertices, solid.Indices);
        var pad = faces.Single(face => face.Name == "right");
        await Assert.That(pad.Width).IsEqualTo(0.040f).Within(0.0002f);
        await Assert.That(pad.Height).IsEqualTo(0.268f).Within(0.0002f);
        await Assert.That(Vector3.Dot(Vector3.Normalize(pad.Right), -Vector3.UnitZ)).IsGreaterThan(0.999f);
        await Assert.That(Vector3.Dot(Vector3.Normalize(pad.Up), Vector3.UnitX)).IsGreaterThan(0.999f);
    }
}
