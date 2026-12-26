using System.Numerics;
using Novolis.Cad.Dxf;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Query.Bodies;

namespace Novolis.Cad.Unit;

public sealed class CadExchangeTests
{
    [Test]
    public async Task ObjAndStepRoundTripABox()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-exchange-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var session = CadSession.Create("plate");
            session.AddMesh(
                "box",
                [
                    new(0, 0, 0), new(0.04f, 0, 0), new(0.04f, 0.02f, 0), new(0, 0.02f, 0),
                    new(0, 0, 0.03f), new(0.04f, 0, 0.03f), new(0.04f, 0.02f, 0.03f), new(0, 0.02f, 0.03f),
                ],
                [
                    0, 2, 1, 0, 3, 2,
                    4, 5, 6, 4, 6, 7,
                    0, 1, 5, 0, 5, 4,
                    2, 3, 7, 2, 7, 6,
                    0, 4, 7, 0, 7, 3,
                    1, 2, 6, 1, 6, 5,
                ]);

            var obj = Path.Combine(dir, "box.obj");
            var step = Path.Combine(dir, "box.step");
            session.ExportObj(obj);
            session.ExportStep(step);

            var fromObj = CadSession.Create("from-obj");
            fromObj.ImportObj(obj, "box");
            var objBounds = CadQuery.Bounds(fromObj.Document, "box");
            await Assert.That(objBounds.Size.X).IsEqualTo(0.04f).Within(2e-4f);
            await Assert.That(objBounds.Size.Y).IsEqualTo(0.02f).Within(2e-4f);

            var fromStep = CadSession.Create("from-step");
            fromStep.ImportStep(step, "box");
            var stepBounds = CadQuery.Bounds(fromStep.Document, "box");
            await Assert.That(stepBounds.Size.X).IsEqualTo(0.04f).Within(2e-4f);
            await Assert.That(File.ReadAllText(step)).Contains("FACETED_BREP");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task EvaluatedBoxExportsObjAndStep()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-exchange-box-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cad = Path.Combine(dir, "plate.cadjson");
            Body.Box(0.020f, 0.010f, 0.010f, "box").Save(cad);
            var session = CadSession.Open(cad);
            var obj = Path.Combine(dir, "plate.obj");
            var step = Path.Combine(dir, "plate.step");
            session.ExportObj(obj);
            session.ExportStep(step);
            await Assert.That(File.ReadAllText(obj)).Contains("\nf ");

            var imported = CadSession.Create("step");
            imported.ImportStep(step, "box");
            var bounds = CadQuery.Bounds(imported.Document, "box");
            await Assert.That(bounds.Size.X).IsGreaterThan(0.015f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task DxfExportWritesWallsAndSpaces()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-exchange-dxf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var layer = Guid.Parse("11111111-1111-4111-8111-000000000001");
            var document = new CadDocument
            {
                Name = "room",
                Layers = [new CadLayer { Id = layer, Name = "A-WALL" }],
                Entities =
                [
                    new CadEntity
                    {
                        Kind = "wall",
                        Name = "W1",
                        LayerId = layer,
                        A = [0, 0, 0],
                        B = [10, 0, 0],
                        Thickness = 0.15f,
                        Height = 2.6f,
                    },
                    new CadEntity
                    {
                        Kind = "space",
                        Name = "SHOP",
                        LayerId = layer,
                        Height = 2.6f,
                        Points = [[0, 0, 0], [10, 0, 0], [10, 0, 8], [0, 0, 8]],
                    },
                ],
            };

            var dxf = Path.Combine(dir, "room.dxf");
            DxfCadExporter.Write(document, dxf);
            var text = await File.ReadAllTextAsync(dxf);
            await Assert.That(text).Contains("LINE");
            await Assert.That(text).Contains("LWPOLYLINE");

            var imported = DxfCadImporter.ImportFile(dxf);
            await Assert.That(imported.Document.Entities.Any(entity => entity.Kind == "wall")).IsTrue();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task DxfExport_DefaultLayerZero_DoesNotThrow()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-dxf-zero-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var layer = Guid.Parse("a0000000-0000-4000-8000-000000000001");
            var document = new CadDocument
            {
                Name = "starter",
                Layers = [new CadLayer { Id = layer, Name = "0" }],
                Entities =
                [
                    new CadEntity
                    {
                        Kind = "line",
                        Name = "Baseline",
                        LayerId = layer,
                        A = [0, 0, -1],
                        B = [0, 0, 1],
                    },
                    new CadEntity
                    {
                        Kind = "box",
                        Name = "Block",
                        LayerId = layer,
                        Center = [0, 0.5f, 0],
                        HalfExtents = [0.5f, 0.5f, 0.5f],
                    },
                ],
            };

            var dxf = Path.Combine(dir, "starter.dxf");
            DxfCadExporter.Write(document, dxf);
            await Assert.That(File.Exists(dxf)).IsTrue();
            await Assert.That(new FileInfo(dxf).Length).IsGreaterThan(80);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
