using System.Numerics;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Unit;

public sealed class CadQueryTests
{
    [Test]
    public async Task PlateHole_CutsMeshAndWritesPreview()
    {
        var plate = CadModel.Workplane(CadPlane.Xz)
            .Box(0.080f, 0.010f, 0.060f)
            .Faces(CadFace.PlusY);

        await Assert.That(plate.Origin.Y).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(plate.Face).IsEqualTo(CadFace.PlusY);

        var solid = plate.Workplane().Hole(0.008f);
        var doc = solid.Document;
        await Assert.That(CadQuery.Find(doc, CadEntityKind.Box).Count).IsEqualTo(1);
        await Assert.That(CadQuery.Find(doc, CadEntityKind.Cylinder).Count).IsEqualTo(1);
        var booleanHit = CadQuery.Find(doc, CadEntityKind.Boolean).Single();
        var boolean = doc.Entities.Single(e => e.Id == booleanHit.Id);
        await Assert.That(boolean.Operation).IsEqualTo("subtract");

        var boxMesh = CadStlWriter.Collect(
            CadModel.Workplane(CadPlane.Xz).Box(0.080f, 0.010f, 0.060f).Document);
        var holeMesh = CadStlWriter.Collect(doc, boolean.Id);
        await Assert.That(holeMesh.TriangleCount).IsGreaterThan(boxMesh.TriangleCount);
        await Assert.That(holeMesh.TriangleCount).IsLessThan(180);
        await Assert.That(HitsAlongY(holeMesh, 0f, 0f)).IsEqualTo(0);
        await Assert.That(HitsAlongY(boxMesh, 0f, 0f)).IsGreaterThan(0);
        await Assert.That(OpeningRadius(holeMesh, 0f)).IsEqualTo(0.004f).Within(0.001f);
        await Assert.That(OpeningRadius(holeMesh, MathF.PI / 4f)).IsEqualTo(0.004f).Within(0.001f);
        await Assert.That(OpeningRadius(holeMesh, MathF.PI / 2f)).IsEqualTo(0.004f).Within(0.001f);

        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-query-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cadPath = Path.Combine(dir, "plate.cadjson");
            var stlPath = Path.Combine(dir, "plate.stl");
            var pngPath = Path.Combine(dir, "plate.png");
            var svgPath = Path.Combine(dir, "plate.svg");
            solid.Save(cadPath);
            solid.ExportStl(stlPath);
            solid.ExportPng(pngPath);
            solid.ExportSvg(svgPath, view => view.Orbit(30).Elevation(25).Size(320, 240));

            var loaded = CadQuery.Load(cadPath);
            await Assert.That(loaded.Entities.Count).IsEqualTo(doc.Entities.Count);
            var describe = CadQuery.Describe(loaded);
            await Assert.That(describe).Contains("Boolean=1");
            var bounds = CadQuery.Bounds(loaded);
            await Assert.That(bounds.Size.X).IsEqualTo(0.080f).Within(1e-4f);
            await Assert.That(CadQuery.Find(loaded, CadEntityKind.Boolean).Count).IsEqualTo(1);
            await Assert.That(File.ReadAllText(stlPath)).Contains("facet normal");
            await Assert.That(File.ReadAllBytes(pngPath)[..8]).IsEquivalentTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            await Assert.That(File.ReadAllText(svgPath)).Contains("<polygon");

            var reloaded = CadModel.Load(cadPath);
            reloaded.ExportPng(Path.Combine(dir, "reloaded.png"), view => view.Orbit(45).Elevation(45));
            await Assert.That(File.Exists(Path.Combine(dir, "reloaded.png"))).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task RectExtrude_BecomesBox()
    {
        var model = CadModel.Workplane(CadPlane.Xz).Rect(0.04f, 0.02f).Extrude(0.01f);
        var boxId = CadQuery.Find(model.Document, CadEntityKind.Box).Single().Id;
        var box = model.Document.Entities.Single(e => e.Id == boxId);
        await Assert.That(box.HalfExtents![0]).IsEqualTo(0.02f).Within(1e-5f);
        await Assert.That(box.HalfExtents[1]).IsEqualTo(0.005f).Within(1e-5f);
        await Assert.That(box.HalfExtents[2]).IsEqualTo(0.01f).Within(1e-5f);
    }

    [Test]
    public async Task CircleExtrude_BecomesCylinder()
    {
        var model = CadModel.Workplane(CadPlane.Xz).Circle(0.01f).Extrude(0.02f);
        var cylId = CadQuery.Find(model.Document, CadEntityKind.Cylinder).Single().Id;
        var cyl = model.Document.Entities.Single(e => e.Id == cylId);
        await Assert.That(cyl.Radius).IsEqualTo(0.01f);
        await Assert.That(cyl.Height).IsEqualTo(0.02f);
    }

    [Test]
    public async Task SideHole_CutsAlongFaceNormal()
    {
        var plate = CadModel.Workplane(CadPlane.Xz)
            .Box(0.080f, 0.040f, 0.060f)
            .Faces(CadFace.PlusX)
            .Workplane()
            .Hole(0.008f);
        var booleanId = CadQuery.Find(plate.Document, CadEntityKind.Boolean).Single().Id;
        var boolean = plate.Document.Entities.Single(e => e.Id == booleanId);
        var mesh = CadStlWriter.Collect(plate.Document, boolean.Id);
        await Assert.That(mesh.TriangleCount).IsGreaterThan(12);
        await Assert.That(HitsAlongX(mesh, 0f, 0f)).IsEqualTo(0);
    }

    [Test]
    public async Task ConeAndWedge_Tessellate()
    {
        var cone = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "cone",
            Center = [0, 0, 0],
            Radius = 1,
            Height = 2,
        });
        var wedge = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "wedge",
            Center = [0, 0, 0],
            HalfExtents = [1, 0.5f, 0.25f],
        });
        await Assert.That(cone).IsNotNull();
        await Assert.That(cone!.TriangleCount).IsGreaterThan(10);
        await Assert.That(wedge).IsNotNull();
        await Assert.That(wedge!.TriangleCount).IsGreaterThan(4);
    }

    [Test]
    public async Task CadScript_Run_WritesOutputs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-script-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            var stl = Path.Combine(dir, "plate.stl");
            var png = Path.Combine(dir, "plate.png");
            var code = CadScript.Run(
                ["--out", cad, "--stl", stl, "--png", png],
                () => CadModel.Workplane(CadPlane.Xz).Box(0.08f, 0.01f, 0.06f).Model);
            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.Exists(cad)).IsTrue();
            await Assert.That(File.Exists(stl)).IsTrue();
            await Assert.That(File.Exists(png)).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Union_UsesBothOperandsForNamedBoundsFaceAndThroughHole()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(4, 2, 4)
            .Union(CadModel.Workplane(CadPlane.Xz).Box(4, 4, 4).Translate(1, 2, -1));
        var root = part.Document.Entities.Last();
        var bounds = CadQuery.Bounds(part.Document, root.Name!);
        await Assert.That(bounds.Min).IsEqualTo(new Vector3(-2, -1, -3));
        await Assert.That(bounds.Max).IsEqualTo(new Vector3(3, 4, 2));
        var top = part.Faces(CadFace.PlusY);
        await Assert.That(top.Normal).IsEqualTo(Vector3.UnitY);
        await Assert.That(top.Origin).IsEqualTo(new Vector3(0.5f, 4, -0.5f));
        await Assert.That(part.Faces(CadFace.MinusZ).Origin.Z).IsEqualTo(-3f);

        top.Workplane().Hole(0.2f);
        var tool = part.Document.Entities.Single(e => e.Kind == "cylinder");
        await Assert.That(tool.Height).IsEqualTo(5.0004f).Within(1e-5f);
        await Assert.That(CadVec.To(tool.Center).Y).IsEqualTo(1.5f).Within(1e-5f);
    }

    [Test]
    public async Task Subtraction_SeparatesTargetEnvelopeFromConstructionGeometry()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2)
            .Cut(CadModel.Workplane(CadPlane.Xz).Box(4, 4, 4).Translate(2, 0, 0));
        var root = part.Document.Entities.Last();
        // Material at x > 0 is gone. The conservative target envelope still ends at x = 1.
        await Assert.That(CadQuery.Bounds(part.Document, root.Name!).Max.X).IsEqualTo(1f);
        await Assert.That(CadQuery.Bounds(part.Document).Max.X).IsEqualTo(4f);
        root.Operation = "difference";
        root.TargetId = root.CutterId = null;
        await Assert.That(part.Faces(CadFace.PlusX).Origin.X).IsEqualTo(1f);
    }

    [Test]
    public async Task SchemaIntersection_ClipsBoundsAndPropagatesEmptyThroughUnion()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2)
            .Union(CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2).Translate(1, 0, 0));
        var root = part.Document.Entities.Last();
        root.Operation = "intersect";
        root.LeftId = root.RightId = null;
        var bounds = CadQuery.Bounds(part.Document, root.Name!);
        await Assert.That(bounds.Min).IsEqualTo(new Vector3(0, -1, -1));
        await Assert.That(bounds.Max).IsEqualTo(Vector3.One);

        root.Operation = "intersection";
        part.Document.Entities.Single(e => e.Id == root.CutterId).Center = [10, 0, 0];
        await Assert.That(Rejected(() => part.Faces(CadFace.PlusX))).IsTrue();
        part.Union(CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2).Translate(-8, 0, 0));
        await Assert.That(part.Faces(CadFace.PlusX).Origin.X).IsEqualTo(-7f);
    }

    [Test]
    public async Task Cut_ImportsNestedOperandsAndEvaluatesTheSavedRoot()
    {
        var tool = CadModel.Workplane(CadPlane.Xz).Box(1, 1, 1)
            .Union(CadModel.Workplane(CadPlane.Xz).Box(1, 1, 1).Translate(3, 0, 0));
        var union = tool.Document.Entities.Last();
        union.TargetId = union.CutterId = null; // Legacy left/right only.
        tool.Document.Entities.Add(new CadEntity { Kind = "sphere", Center = [80, 0, 0], Radius = 2 });
        var sourceIds = tool.Document.Entities.Select(e => e.Id).ToHashSet();
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2).Translate(-5, 0, 0).Cut(tool);
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.cadjson");
        try
        {
            part.Save(path);
            var doc = CadQuery.Load(path);
            var byId = doc.Entities.ToDictionary(e => e.Id);
            await Assert.That(byId.Count).IsEqualTo(5);
            await Assert.That(sourceIds.Overlaps(byId.Keys)).IsFalse();
            await Assert.That(doc.Entities.Select(e => e.Name).Distinct().Count()).IsEqualTo(5);
            var cut = doc.Entities.Last();
            var imported = byId[cut.CutterId!.Value];
            await Assert.That(cut.Operation).IsEqualTo("subtract");
            await Assert.That(imported.Operation).IsEqualTo("union");
            await Assert.That(imported.Mode).IsEqualTo("solid");
            foreach (var node in new[] { imported, cut })
            {
                await Assert.That(node.TargetId == node.LeftId && node.CutterId == node.RightId).IsTrue();
                await Assert.That(byId.ContainsKey(node.LeftId!.Value)).IsTrue();
                await Assert.That(byId.ContainsKey(node.RightId!.Value)).IsTrue();
            }
            await Assert.That(CadQuery.Bounds(doc, imported.Name!).Max.X).IsEqualTo(3.5f);
            await Assert.That(CadQuery.Bounds(doc, cut.Name!).Max.X).IsEqualTo(-4f);
            var meshes = new CadModelEvaluator().Evaluate(doc).CadMeshes;
            await Assert.That(meshes[imported.Id].TriangleCount).IsGreaterThan(0);
            await Assert.That(meshes[cut.Id].TriangleCount).IsGreaterThan(0);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Union_DrilledPlateRetainsSubtractionAndIndependentGeometry()
    {
        var plate = CadModel.Workplane(CadPlane.Xz).Box(4, 2, 6)
            .Faces(CadFace.PlusY).Workplane().Hole(0.5f);
        var original = plate.Document.Entities.First();
        original.Material = "steel";
        var part = CadModel.Workplane(CadPlane.Xz).Sphere(1).Union(plate);
        var nodes = part.Document.Entities.ToDictionary(e => e.Id);
        var union = part.Document.Entities.Last();
        var cut = nodes[union.RightId!.Value];
        var target = nodes[cut.TargetId!.Value];
        var cutter = nodes[cut.CutterId!.Value];
        await Assert.That(cut.Operation).IsEqualTo("subtract");
        await Assert.That(cutter.Radius).IsEqualTo(0.25f);
        await Assert.That(target.Material).IsEqualTo("steel");
        await Assert.That(ReferenceEquals(target.HalfExtents, original.HalfExtents)).IsFalse();
        part.Translate(10, 20, 30);
        await Assert.That(CadVec.To(target.Center)).IsEqualTo(new Vector3(10, 20, 30));
        await Assert.That(CadVec.To(cutter.Center).Y).IsEqualTo(20f).Within(1e-5f);
        await Assert.That(CadVec.To(original.Center)).IsEqualTo(Vector3.Zero);
        await Assert.That(plate.Faces(CadFace.PlusY).Origin.Y).IsEqualTo(1f);
    }

    [Test]
    public async Task Union_ImportsSharedMeshOnceAndKeepsSourceIndependent()
    {
        var tool = CadModel.Workplane(CadPlane.Yz).Cylinder(1, 4);
        var mesh = tool.Document.Entities.Single();
        var first = CadVec.To(mesh.MeshVertices![0]);
        await Assert.That(tool.Faces(CadFace.PlusX).Origin.X).IsEqualTo(2f).Within(1e-5f);
        tool.Union(tool);
        var part = CadModel.Workplane(CadPlane.Xz).Box(1, 1, 1).Union(tool);
        await Assert.That(part.Document.Entities.Count).IsEqualTo(4);
        var inner = part.Document.Entities.Single(e => e.Id == part.Document.Entities.Last().RightId);
        var copy = part.Document.Entities.Single(e => e.Kind == "mesh");
        await Assert.That(inner.LeftId == copy.Id && inner.RightId == copy.Id).IsTrue();
        await Assert.That(ReferenceEquals(mesh.MeshIndices, copy.MeshIndices)).IsFalse();
        await Assert.That(ReferenceEquals(mesh.MeshVertices![0], copy.MeshVertices![0])).IsFalse();

        part.Translate(3, 4, -5);
        await Assert.That(CadVec.To(copy.MeshVertices![0])).IsEqualTo(first + new Vector3(3, 4, -5));
        await Assert.That(CadVec.To(mesh.MeshVertices![0])).IsEqualTo(first);
        await Assert.That(part.Faces(CadFace.PlusX).Origin.X).IsEqualTo(5f).Within(1e-5f);
    }

    [Test]
    public async Task Translate_SelfUnionMovesTheSharedBoxAndFrameOncePerCall()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 4, 6);
        var box = part.Document.Entities.Single();
        part.Union(part);
        await Assert.That(part.Document.Entities.Count).IsEqualTo(2);
        part.Translate(2, 3, -4).Translate(-1, 2, 1);
        await Assert.That(CadVec.To(box.Center)).IsEqualTo(new Vector3(1, 5, -3));
        await Assert.That(part.Origin).IsEqualTo(new Vector3(1, 5, -3));
        await Assert.That(part.Faces(CadFace.PlusY).Origin.Y).IsEqualTo(7f);
    }

    [Test]
    public async Task Translate_DiamondMovesSharedLeafOnceAndLeavesUnrelatedSolidsAlone()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2)
            .Union(CadModel.Workplane(CadPlane.Xz).Sphere(1))
            .Cut(CadModel.Workplane(CadPlane.Xz).Cylinder(1, 2));
        var doc = part.Document;
        var shared = doc.Entities.Single(e => e.Kind == "box");
        var root = doc.Entities.Last();
        var branch = new CadEntity
        {
            Kind = "boolean", Operation = "union", TargetId = shared.Id, CutterId = root.CutterId,
        };
        doc.Entities.Add(branch);
        root.CutterId = root.RightId = branch.Id;
        var unrelated = new CadEntity { Kind = "sphere", Center = [10, 0, 0], Radius = 1 };
        doc.Entities.Add(unrelated);

        part.Translate(-3, 7, 11);
        foreach (var leaf in doc.Entities.Where(e => e.IsSolid && e != unrelated))
            await Assert.That(CadVec.To(leaf.Center)).IsEqualTo(new Vector3(-3, 7, 11));
        await Assert.That(CadVec.To(unrelated.Center)).IsEqualTo(new Vector3(10, 0, 0));
    }

    [Test]
    public async Task Translate_ShipBoxPreservesHalfExtentsAndRefreshesEvaluation()
    {
        var part = CadModel.Workplane(CadPlane.Xz).Box(2, 4, 6);
        var box = part.Document.Entities.Single();
        box.Center = box.HalfExtents = null;
        box.Points = [[1, 2, 3], [1, 2, 3]];
        var evaluator = new CadModelEvaluator();
        var before = evaluator.Evaluate(part.Document).CadMeshes[box.Id].Vertices[0];
        part.Translate(-1, 3, 4);
        var after = evaluator.Evaluate(part.Document).CadMeshes[box.Id].Vertices[0];
        await Assert.That(after - before).IsEqualTo(new Vector3(-1, 3, 4));
        await Assert.That(CadVec.To(box.Points![1])).IsEqualTo(new Vector3(1, 2, 3));
    }

    [Test]
    public async Task InvalidGraph_FailsBeforeImportOrTranslation()
    {
        var tool = CadModel.Workplane(CadPlane.Xz).Box(2, 2, 2)
            .Cut(CadModel.Workplane(CadPlane.Xz).Sphere(1));
        var root = tool.Document.Entities.Last();
        var box = tool.Document.Entities.First();
        var destination = CadModel.Workplane(CadPlane.Xz).Box(1, 1, 1);
        root.CutterId = root.RightId = Guid.NewGuid();
        await Assert.That(Rejected(() => tool.Faces(CadFace.PlusY))).IsTrue();
        await Assert.That(Rejected(() => tool.Translate(1, 2, 3))).IsTrue();
        await Assert.That(Rejected(() => destination.Union(tool))).IsTrue();
        await Assert.That(CadVec.To(box.Center)).IsEqualTo(Vector3.Zero);
        await Assert.That(tool.Origin).IsEqualTo(Vector3.Zero);
        root.CutterId = root.RightId = root.Id;
        await Assert.That(Rejected(() => destination.Cut(tool))).IsTrue();
        await Assert.That(Rejected(() => tool.Faces(CadFace.PlusX))).IsTrue();
        await Assert.That(Rejected(() => tool.Translate(1, 2, 3))).IsTrue();
        await Assert.That(destination.Document.Entities.Count).IsEqualTo(1);
        await Assert.That(CadVec.To(box.Center)).IsEqualTo(Vector3.Zero);
    }

    private static bool Rejected(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    [Test]
    public async Task LiveAndJoint_MeasureOpenGapBetweenNamedSolids()
    {
        var session = CadSession.Create("joint");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.020f, 0.020f, 0.020f, "left"), "left");
        session.Add(Novolis.Cad.Query.Bodies.Body.Box(0.020f, 0.020f, 0.020f, "right").Move(0.02001f, 0f, 0f), "right");

        var left = CadQuery.Live(session.Document, "left");
        await Assert.That(left.Name).IsEqualTo("left");
        await Assert.That(CadQuery.TryBounds(session.Document, session.Document.Entities.Single(e => e.Name == "left"), out var bounds)).IsTrue();
        await Assert.That(bounds.Size.X).IsEqualTo(0.020f).Within(1e-5f);

        var joint = CadQuery.Joint(session.Document, "left", "right");
        await Assert.That(joint.DistanceMm).IsEqualTo(0.01f).Within(0.002f);
        await Assert.That(joint.Hits).IsEqualTo(0);

        var leftId = session.Document.Entities.Single(e => e.Name == "left").Id;
        CadQuery.TranslateGraph(session.Document, leftId, 0.005f, 0f, 0f);
        await Assert.That(CadQuery.TryBounds(session.Document, session.Document.Entities.Single(e => e.Id == leftId), out var moved)).IsTrue();
        await Assert.That(moved.Center.X).IsEqualTo(0.005f).Within(1e-5f);

        var sketch = new CadEntity
        {
            Kind = "sketch",
            Name = "plate-profile",
            Points = [[0f, 0f, 0f], [1f, 0f, 0f], [1f, 1f, 0f]],
        };
        var extrude = new CadEntity
        {
            Kind = "extrude",
            Name = "plate",
            SourceId = sketch.Id,
            Height = 0.012f,
        };
        session.Document.Entities.Add(sketch);
        session.Document.Entities.Add(extrude);
        CadQuery.TranslateGraph(session.Document, extrude.Id, 0.01f, 0f, 0f);
        await Assert.That(sketch.Points![0][0]).IsEqualTo(0.01f).Within(1e-5f);
        await Assert.That(CadQuery.GraphIds(session.Document, extrude.Id)).Contains(sketch.Id);
    }

    private static float OpeningRadius(EditableMesh mesh, float angle)
    {
        var dx = MathF.Cos(angle);
        var dz = MathF.Sin(angle);
        for (var r = 0f; r <= 0.008f; r += 0.0001f)
        {
            if (TopCovered(mesh, dx * r, dz * r))
                return r;
        }

        return 0.008f;
    }

    private static bool TopCovered(EditableMesh mesh, float x, float z)
    {
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (a.Y < 0.0049f || b.Y < 0.0049f || c.Y < 0.0049f)
                continue;
            if (PointInTriangleXz(x, z, a, b, c))
                return true;
        }

        return false;
    }

    private static bool PointInTriangleXz(float px, float pz, Vector3 a, Vector3 b, Vector3 c)
    {
        var v0x = c.X - a.X;
        var v0z = c.Z - a.Z;
        var v1x = b.X - a.X;
        var v1z = b.Z - a.Z;
        var v2x = px - a.X;
        var v2z = pz - a.Z;
        var dot00 = v0x * v0x + v0z * v0z;
        var dot01 = v0x * v1x + v0z * v1z;
        var dot02 = v0x * v2x + v0z * v2z;
        var dot11 = v1x * v1x + v1z * v1z;
        var dot12 = v1x * v2x + v1z * v2z;
        var denom = dot00 * dot11 - dot01 * dot01;
        if (MathF.Abs(denom) < 1e-20f)
            return false;
        var inv = 1f / denom;
        var u = (dot11 * dot02 - dot01 * dot12) * inv;
        var v = (dot00 * dot12 - dot01 * dot02) * inv;
        return u >= -1e-5f && v >= -1e-5f && u + v <= 1f + 1e-5f;
    }

    private static int HitsAlongY(EditableMesh mesh, float x, float z)
    {
        var hits = 0;
        var origin = new System.Numerics.Vector3(x, 1f, z);
        var dir = -System.Numerics.Vector3.UnitY;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(origin, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return hits;
    }

    private static int HitsAlongX(EditableMesh mesh, float y, float z)
    {
        var hits = 0;
        var origin = new System.Numerics.Vector3(1f, y, z);
        var dir = -System.Numerics.Vector3.UnitX;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            if (RayHits(origin, dir, mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]))
                hits++;
        }

        return hits;
    }

    private static bool RayHits(System.Numerics.Vector3 origin, System.Numerics.Vector3 dir, System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c)
    {
        const float eps = 1e-7f;
        var e1 = b - a;
        var e2 = c - a;
        var p = System.Numerics.Vector3.Cross(dir, e2);
        var det = System.Numerics.Vector3.Dot(e1, p);
        if (MathF.Abs(det) < eps)
            return false;
        var inv = 1f / det;
        var tvec = origin - a;
        var u = System.Numerics.Vector3.Dot(tvec, p) * inv;
        if (u < 0f || u > 1f)
            return false;
        var q = System.Numerics.Vector3.Cross(tvec, e1);
        var v = System.Numerics.Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f)
            return false;
        var t = System.Numerics.Vector3.Dot(e2, q) * inv;
        return t > eps;
    }
}
