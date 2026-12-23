using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadInsertTests
{
    [Test]
    public async Task Resolve_TranslatesBoxAndPrefixesName()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveBox(unit, "panel", [0f, 0.5f, 0f], [0.4f, 0.5f, 0.1f]);
            SaveParent(parent, unit, "stall", new Vector3(2f, 0f, 3f), 0f);

            var document = CadDocumentFile.Open(parent);
            CadDocumentResolve.Resolve(document, parent);

            await Assert.That(document.Entities.Any(CadInsert.Is)).IsFalse();
            var panel = document.Entities.Single(e => e.Name == "stall/panel");
            await Assert.That(panel.Kind).IsEqualTo("box");
            await Assert.That(CadShipGeometry.TryGetBox(panel, out var center, out var he)).IsTrue();
            await Assert.That(center.X).IsEqualTo(2f);
            await Assert.That(center.Y).IsEqualTo(0.5f);
            await Assert.That(center.Z).IsEqualTo(3f);
            await Assert.That(he.X).IsEqualTo(0.4f);
            await Assert.That(he.Z).IsEqualTo(0.1f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_QuarterYawSwapsBoxExtents()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveBox(unit, "panel", [1f, 0f, 0f], [1f, 0.5f, 0.25f]);
            SaveParent(parent, unit, "stall", Vector3.Zero, MathF.PI / 2f);

            var document = CadDocumentFile.Open(parent);
            CadDocumentResolve.Resolve(document, parent);
            var panel = document.Entities.Single(e => e.Name == "stall/panel");
            await Assert.That(CadShipGeometry.TryGetBox(panel, out var center, out var he)).IsTrue();
            await Assert.That(center.X).IsEqualTo(0f).Within(1e-4f);
            await Assert.That(center.Z).IsEqualTo(-1f).Within(1e-4f);
            await Assert.That(he.X).IsEqualTo(0.25f);
            await Assert.That(he.Z).IsEqualTo(1f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_ShipPointsBoxMovesCenterOnly()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            var document = NewDocument("unit");
            document.Entities.Add(new CadEntity
            {
                Kind = "box",
                Name = "wall",
                Points = [CadVec.Xyz(0f, 1f, 0f), CadVec.Xyz(0.03f, 0.945f, 0.54f)],
            }.WithLayer(document));
            CadDocumentFile.Save(document, unit);
            SaveParent(parent, unit, "wet", new Vector3(4f, 0f, 0f), 0f);

            var parentDoc = CadDocumentFile.Open(parent);
            CadDocumentResolve.Resolve(parentDoc, parent);
            var wall = parentDoc.Entities.Single(e => e.Name == "wet/wall");
            await Assert.That(wall.Points![0][0]).IsEqualTo(4f);
            await Assert.That(wall.Points[1][0]).IsEqualTo(0.03f);
            await Assert.That(wall.Points[1][2]).IsEqualTo(0.54f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_MovesOpeningLeafHinge()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            var document = NewDocument("unit");
            document.Entities.Add(new CadEntity
            {
                Kind = "opening",
                Name = "door",
                OpeningType = "door",
                Height = 2f,
                Footprint = [CadVec.Xyz(0f, 0f, 0f), CadVec.Xyz(1f, 0f, 0f)],
                Leaves =
                [
                    new CadLeaf
                    {
                        Name = "leaf",
                        Hinge = [0f, 0f, 0f],
                        Latch = [1f, 0f, 0f],
                    },
                ],
            }.WithLayer(document));
            CadDocumentFile.Save(document, unit);
            SaveParent(parent, unit, "hatch", new Vector3(5f, 1f, 2f), 0f);

            var parentDoc = CadDocumentFile.Open(parent);
            CadDocumentResolve.Resolve(parentDoc, parent);
            var door = parentDoc.Entities.Single(e => e.Name == "hatch/door");
            await Assert.That(door.Leaves![0].Hinge[0]).IsEqualTo(5f);
            await Assert.That(door.Leaves[0].Hinge[1]).IsEqualTo(1f);
            await Assert.That(door.Leaves[0].Latch[0]).IsEqualTo(6f);
            await Assert.That(door.Footprint![1][2]).IsEqualTo(2f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_NestedInsertFlattensToOneFile()
    {
        var dir = NewDir();
        try
        {
            var leaf = Path.Combine(dir, "leaf.cadjson");
            var mid = Path.Combine(dir, "mid.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveBox(leaf, "core", [0f, 0f, 0f], [0.1f, 0.1f, 0.1f]);
            SaveParent(mid, leaf, "inner", new Vector3(1f, 0f, 0f), 0f);
            SaveParent(parent, mid, "outer", new Vector3(0f, 2f, 0f), 0f);

            var document = CadDocumentFile.Open(parent);
            CadDocumentResolve.Resolve(document, parent);
            await Assert.That(document.Entities.Any(CadInsert.Is)).IsFalse();
            var core = document.Entities.Single(e => e.Name == "outer/inner/core");
            await Assert.That(CadShipGeometry.TryGetBox(core, out var center, out _)).IsTrue();
            await Assert.That(center.X).IsEqualTo(1f);
            await Assert.That(center.Y).IsEqualTo(2f);

            var published = Path.Combine(dir, "published.cadjson");
            CadDocumentFile.Save(document, published);
            var text = await File.ReadAllTextAsync(published);
            await Assert.That(text).DoesNotContain("\"kind\": \"insert\"");
            await Assert.That(text).DoesNotContain("leaf.cadjson");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_MissingFileThrows()
    {
        var dir = NewDir();
        try
        {
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveParent(parent, Path.Combine(dir, "missing.cadjson"), "stall", Vector3.Zero, 0f);
            var document = CadDocumentFile.Open(parent);
            InvalidOperationException? error = null;
            try
            {
                CadDocumentResolve.Resolve(document, parent);
            }
            catch (InvalidOperationException ex)
            {
                error = ex;
            }

            await Assert.That(error).IsNotNull();
            await Assert.That(error!.Message).Contains("not found");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Resolve_CycleThrows()
    {
        var dir = NewDir();
        try
        {
            var a = Path.Combine(dir, "a.cadjson");
            var b = Path.Combine(dir, "b.cadjson");
            SaveParent(a, b, "to-b", Vector3.Zero, 0f);
            SaveParent(b, a, "to-a", Vector3.Zero, 0f);
            var document = CadDocumentFile.Open(a);
            InvalidOperationException? error = null;
            try
            {
                CadDocumentResolve.Resolve(document, a);
            }
            catch (InvalidOperationException ex)
            {
                error = ex;
            }

            await Assert.That(error).IsNotNull();
            await Assert.That(error!.Message).Contains("cycle");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task SessionInsert_StoresRelativeSource()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "units", "stall.cadjson");
            Directory.CreateDirectory(Path.GetDirectoryName(unit)!);
            SaveBox(unit, "panel", [0f, 0f, 0f], [0.2f, 0.2f, 0.2f]);
            var parent = Path.Combine(dir, "parent.cadjson");
            var session = CadSession.Create("parent");
            session.Insert(parent, unit, "stall", 1f, 0f, 0f, 90f);
            session.Save(parent);

            var document = CadQuery.Load(parent);
            var insert = document.Entities.Single(CadInsert.Is);
            await Assert.That(insert.Source).IsEqualTo("units/stall.cadjson");
            await Assert.That(insert.Transform!.RotationY!.Value).IsEqualTo(MathF.PI / 2f).Within(1e-5f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string NewDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-insert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static CadDocument NewDocument(string name)
    {
        var document = new CadDocument { Name = name };
        CadVec.EnsureDefaultLayer(document);
        return document;
    }

    private static void SaveBox(string path, string name, float[] center, float[] halfExtents)
    {
        var document = NewDocument(Path.GetFileNameWithoutExtension(path));
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = name,
            Center = center,
            HalfExtents = halfExtents,
        }.WithLayer(document));
        CadDocumentFile.Save(document, path);
    }

    private static void SaveParent(string path, string unitPath, string name, Vector3 at, float yawRadians) =>
        SaveParent(path, unitPath, name, at.X, at.Y, at.Z, yawRadians);

    private static void SaveParent(string path, string unitPath, string name, float x, float y, float z, float yawRadians)
    {
        var document = NewDocument(Path.GetFileNameWithoutExtension(path));
        document.Entities.Add(CadInsert.Create(name, CadInsert.RelativeSource(path, unitPath), new Vector3(x, y, z), yawRadians)
            .WithLayer(document));
        CadDocumentFile.Save(document, path);
    }
}
