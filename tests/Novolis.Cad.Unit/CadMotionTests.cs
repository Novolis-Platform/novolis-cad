using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadMotionTests
{
    [Test]
    public async Task OccurrencesInterpolateLocallyAndRoundTripWithoutBaking()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var module = Path.Combine(dir.FullName, "door.cadjson");
            var ship = Path.Combine(dir.FullName, "ship.cadjson");
            var mesh = new CadEntity { Id = Guid.NewGuid(), Kind = "mesh", Name = "blade",
                MeshVertices = [[2,0,0],[1,1,0],[1,0,0]], MeshIndices = [0,1,2] };
            CadDocumentFile.Save(new CadDocument { Entities = [mesh], Motion = [
                new([mesh.Id], "slide", [0,0,1], End: 20),
                new([mesh.Id], "swing", [0,0,1], Start: 20, Pivot: [1,0,0], Degrees: 180)
            ] }, module);
            var def = CadAssembly.Import(Guid.NewGuid(), module, ship);
            var a = new CadInstance(Guid.NewGuid(), def.Id, "a", [0,0,0], new() { [mesh.Id] = Guid.NewGuid() });
            var b = new CadInstance(Guid.NewGuid(), def.Id, "b", [3,0,0], new() { [mesh.Id] = Guid.NewGuid() },
                QuarterTurns: 1) { Position = 60 };
            CadDocumentFile.Save(new CadDocument { Definitions = [def], Instances = [a,b] }, ship);
            var doc = CadDocumentFile.Open(ship);
            float[] Point(int index) => doc.Entities[index].MeshVertices![0];
            await Assert.That(Point(0)[0]).IsEqualTo(2f);
            await Assert.That(Point(1)[0]).IsEqualTo(4f);
            await Assert.That(MathF.Abs(Point(1)[1] - 1)).IsLessThan(.00001f);
            await Assert.That(MathF.Abs(Point(1)[2] + 1)).IsLessThan(.00001f);
            var channel = CadStates.Discover(doc).Single(c => c.Kind == CadStateKind.Position && c.EntityId == a.Id);
            var sample = CadAssembly.Interpolate(new Dictionary<Guid,float> { [a.Id] = 0 },
                new Dictionary<Guid,float> { [a.Id] = 100 }, .1f);
            CadStates.Set(doc, channel.Id, sample[a.Id]);
            await Assert.That(Point(0)[2]).IsEqualTo(.5f);
            CadDocumentFile.Save(doc, ship);
            doc = CadDocumentFile.Open(ship);
            await Assert.That(Point(0)[2]).IsEqualTo(.5f);
            await Assert.That(doc.Entities.Count).IsEqualTo(2);
            await Assert.That(doc.Instances![1].Position!.Value).IsEqualTo(60f);
            try
            {
                CadAssembly.SetPositions(doc, new Dictionary<Guid,float> { [a.Id] = 100, [b.Id] = 101 });
                throw new InvalidOperationException("Accepted out-of-range position");
            }
            catch (InvalidDataException) { }
            await Assert.That(doc.Instances![0].Position!.Value).IsEqualTo(10f);
            await Assert.That(Point(0)[2]).IsEqualTo(.5f);
            CadAssembly.SetPositions(doc, new Dictionary<Guid,float> { [a.Id] = 0, [b.Id] = 0 });
            await Assert.That(Point(0)[2]).IsEqualTo(0f);
            await Assert.That(Point(1)[2]).IsEqualTo(-2f);
            await Assert.That(CadDocumentFile.Open(module).Entities.Single().MeshVertices![0][0]).IsEqualTo(2f);
        }
        finally { dir.Delete(true); }
    }
}
