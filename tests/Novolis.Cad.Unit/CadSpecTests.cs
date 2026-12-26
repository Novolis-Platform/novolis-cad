using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadSpecTests
{
    [Test]
    public async Task BoxInsideEnvelopePassesAndOutsideFails()
    {
        var document = Plate();
        var spec = new CadSpecDocument
        {
            Name = "plate",
            Document = "plate.cadjson",
            CoordinateSystem = document.CoordinateSystem,
            Envelopes =
            [
                new CadSpecEnvelope
                {
                    Id = "stock",
                    Mode = "inside",
                    Scope = "all",
                    Min = [-0.05, -0.006, -0.04],
                    Max = [0.05, 0.006, 0.04],
                },
            ],
        };

        var pass = CadSpec.Check(spec, document);
        await Assert.That(pass.Ok).IsTrue();

        spec.Envelopes[0].Max = [0.03, 0.006, 0.04];
        var fail = CadSpec.Check(spec, document);
        await Assert.That(fail.Ok).IsFalse();
        await Assert.That(fail.Findings[0]).Contains("envelope stock");
    }

    [Test]
    public async Task SpaceOpeningAndStationMatchTheDocument()
    {
        var document = Room();
        var spec = CadSpec.Emit(document, "room.cadjson");
        spec.Stations =
        [
            new CadSpecStation { Id = "bulkhead", Entity = "bulkhead", Axis = "z", PositionM = 1.5 },
        ];

        var report = CadSpec.Check(spec, document);
        await Assert.That(report.Ok).IsTrue();
        await Assert.That(spec.Spaces!.Count).IsEqualTo(1);
        await Assert.That(spec.Openings!.Count).IsEqualTo(1);
        await Assert.That(spec.Openings[0].Connects).Contains("CABIN");
    }

    [Test]
    public async Task OpeningClearSizeFallsBackToHeightAndLeaves()
    {
        var document = new CadDocument { Name = "hatch" };
        document.Entities.Add(new CadEntity
        {
            Name = "Aft hatch",
            Kind = "opening",
            Height = 1.985f,
            Leaves =
            [
                new CadLeaf { Name = "LEFT", Width = 0.6f, Height = 1.985f },
                new CadLeaf { Name = "RIGHT", Width = 0.6f, Height = 1.985f },
            ],
        });
        var spec = new CadSpecDocument
        {
            Name = "hatch",
            Document = "hatch.cadjson",
            Openings =
            [
                new CadSpecOpening { Id = "Aft hatch", ClearWidthM = 1.2, ClearHeightM = 1.985 },
            ],
        };

        var report = CadSpec.Check(spec, document);
        await Assert.That(report.Ok).IsTrue();
    }

    [Test]
    public async Task OrientedCylinderEnvelopeUsesAxis()
    {
        var document = new CadDocument { Name = "cyl" };
        document.Entities.Add(new CadEntity
        {
            Name = "lateral",
            Kind = "cylinder",
            Center = [0, 0, 0],
            Radius = 0.07f,
            Height = 0.16f,
            Normal = [1, 0, 0],
        });
        var spec = new CadSpecDocument
        {
            Name = "cyl",
            Document = "cyl.cadjson",
            Envelopes =
            [
                new CadSpecEnvelope
                {
                    Id = "body",
                    Mode = "match",
                    Scope = "all",
                    Min = [-0.08, -0.07, -0.07],
                    Max = [0.08, 0.07, 0.07],
                },
            ],
        };

        var report = CadSpec.Check(spec, document);
        await Assert.That(report.Ok).IsTrue();
    }

    [Test]
    public async Task MeshLeftoverPointsDoNotMoveTheStation()
    {
        var document = new CadDocument { Name = "mesh" };
        document.Entities.Add(new CadEntity
        {
            Name = "hull",
            Kind = "mesh",
            MeshVertices = [[-1, 0, 2], [1, 0, 2], [0, 1, 4]],
            Points = [[0, 0, 0], [0.1f, 0.1f, 0.1f]],
        });
        var spec = new CadSpecDocument
        {
            Name = "mesh",
            Document = "mesh.cadjson",
            Stations = [new CadSpecStation { Id = "mid", Entity = "hull", Axis = "z", PositionM = 3 }],
        };

        var report = CadSpec.Check(spec, document);
        await Assert.That(report.Ok).IsTrue();
    }

    [Test]
    public async Task FileCheckResolvesTheDocumentBesideTheSpec()
    {
        var dir = Path.Combine(Path.GetTempPath(), "novolis-cadspec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            var specPath = Path.Combine(dir, "plate.cadspec");
            CadQuery.Save(Plate(), cad);
            CadSpec.Save(CadSpec.EmitFile(cad), specPath);
            var report = CadSpec.CheckFile(specPath);
            await Assert.That(report.Ok).IsTrue();
            await Assert.That(report.Document).IsEqualTo(Path.GetFullPath(cad));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    static CadDocument Plate()
    {
        var document = new CadDocument { Name = "plate" };
        document.Entities.Add(new CadEntity
        {
            Name = "plate",
            Kind = "box",
            Center = [0, 0, 0],
            HalfExtents = [0.04f, 0.005f, 0.03f],
        });
        return document;
    }

    static CadDocument Room()
    {
        var document = new CadDocument { Name = "room" };
        document.Entities.Add(new CadEntity
        {
            Name = "CABIN",
            Kind = "space",
            Level = 0,
            Height = 2.4f,
            Points = [[0, 0, 0], [3, 0, 0], [3, 0, 4], [0, 0, 4]],
        });
        document.Entities.Add(new CadEntity
        {
            Name = "D1",
            Kind = "opening",
            Level = 0,
            Height = 2.0f,
            Footprint = [[1.4f, 0, 0], [2.2f, 0, 0], [2.2f, 0, 0.1f], [1.4f, 0, 0.1f]],
            Properties = new Dictionary<string, JsonElement>
            {
                ["connects"] = JsonSerializer.SerializeToElement(new[] { "CABIN", "HALL" }),
                ["clearWidth"] = JsonSerializer.SerializeToElement(0.8),
                ["clearHeight"] = JsonSerializer.SerializeToElement(2.0),
            },
        });
        document.Entities.Add(new CadEntity
        {
            Name = "bulkhead",
            Kind = "box",
            Center = [1.5f, 1.2f, 1.5f],
            HalfExtents = [1.5f, 1.2f, 0.05f],
        });
        return document;
    }
}
