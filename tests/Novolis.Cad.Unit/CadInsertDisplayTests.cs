using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadInsertDisplayTests
{
    [Test]
    public async Task Expand_KeepsInsertAndShowsReferencedBox()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveBox(unit, "panel", [0f, 0.5f, 0f], [0.4f, 0.5f, 0.1f]);
            SaveParent(parent, unit, "stall", new Vector3(2f, 0f, 3f));

            var document = CadDocumentFile.Open(parent);
            CadInsertDisplay.Expand(document, parent);

            await Assert.That(document.Entities.Any(CadInsert.Is)).IsTrue();
            var panel = document.Entities.Single(entity => entity.Name == "stall/panel");
            await Assert.That(CadInsertDisplay.IsMember(document, panel.Id)).IsTrue();
            await Assert.That(CadBoxGeometry.TryGetBox(panel, out var center, out _)).IsTrue();
            await Assert.That(center.X).IsEqualTo(2f);
            await Assert.That(center.Z).IsEqualTo(3f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Save_WritesInsertWithoutResolvedMembers()
    {
        var dir = NewDir();
        try
        {
            var unit = Path.Combine(dir, "unit.cadjson");
            var parent = Path.Combine(dir, "parent.cadjson");
            SaveBox(unit, "panel", [0f, 0.5f, 0f], [0.4f, 0.5f, 0.1f]);
            SaveParent(parent, unit, "stall", new Vector3(2f, 0f, 3f));

            var document = CadDocumentFile.Open(parent);
            CadInsertDisplay.Expand(document, parent);
            CadDocumentFile.Save(document, parent);

            await Assert.That(document.Entities.Any(entity => entity.Name == "stall/panel")).IsTrue();
            var saved = CadDocumentFile.Open(parent);
            await Assert.That(saved.Entities.Count(CadInsert.Is)).IsEqualTo(1);
            await Assert.That(saved.Entities.Any(entity => entity.Name == "stall/panel")).IsFalse();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string NewDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cad-insert-display-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void SaveBox(string path, string name, float[] center, float[] halfExtents)
    {
        var document = new CadDocument { Name = Path.GetFileNameWithoutExtension(path) };
        CadVec.EnsureDefaultLayer(document);
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = name,
            Center = center,
            HalfExtents = halfExtents,
        }.WithLayer(document));
        CadDocumentFile.Save(document, path);
    }

    private static void SaveParent(string path, string unitPath, string name, Vector3 at)
    {
        var document = new CadDocument { Name = Path.GetFileNameWithoutExtension(path) };
        CadVec.EnsureDefaultLayer(document);
        document.Entities.Add(CadInsert.Create(name, CadInsert.RelativeSource(path, unitPath), at).WithLayer(document));
        CadDocumentFile.Save(document, path);
    }
}
