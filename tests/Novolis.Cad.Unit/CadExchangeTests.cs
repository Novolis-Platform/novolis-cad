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
            var stepText = await File.ReadAllTextAsync(step);
            await Assert.That(stepText).Contains("FACETED_BREP");
            await Assert.That(stepText).Contains("ISO-10303-21");
            await Assert.That(stepText).Contains("SI_UNIT($,.METRE.)");
            await Assert.That(stepText).Contains("GLOBAL_UNIT_ASSIGNED_CONTEXT");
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
    public async Task StepMillimetreUnitsImportAsMetres()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-exchange-mm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var step = Path.Combine(dir, "plate-mm.step");
            await File.WriteAllTextAsync(step, """
                ISO-10303-21;
                HEADER;
                FILE_DESCRIPTION(('millimetre plate'),'2;1');
                FILE_NAME('plate-mm.step','2026-12-26T00:00:00',('Novolis'),('Novolis'),'test','test','');
                FILE_SCHEMA(('CONFIG_CONTROL_DESIGN'));
                ENDSEC;
                DATA;
                #1=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT(.MILLI.,.METRE.));
                #2=(NAMED_UNIT(*)PLANE_ANGLE_UNIT()SI_UNIT($,.RADIAN.));
                #3=(NAMED_UNIT(*)SI_UNIT($,.STERADIAN.)SOLID_ANGLE_UNIT());
                #4=UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-03),#1,'distance_accuracy_value','confusion accuracy');
                #5=(GEOMETRIC_REPRESENTATION_CONTEXT(3)GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#4))GLOBAL_UNIT_ASSIGNED_CONTEXT((#1,#2,#3))REPRESENTATION_CONTEXT('Context #1','3D'));
                #10=CARTESIAN_POINT('',(0.,0.,0.));
                #11=CARTESIAN_POINT('',(40.,0.,0.));
                #12=CARTESIAN_POINT('',(40.,20.,0.));
                #13=CARTESIAN_POINT('',(0.,20.,0.));
                #14=CARTESIAN_POINT('',(0.,0.,30.));
                #15=CARTESIAN_POINT('',(40.,0.,30.));
                #16=CARTESIAN_POINT('',(40.,20.,30.));
                #17=CARTESIAN_POINT('',(0.,20.,30.));
                #20=POLY_LOOP('',(#10,#12,#11));
                #21=FACE_OUTER_BOUND('',#20,.T.);
                #22=FACE('',(#21));
                #23=POLY_LOOP('',(#10,#13,#12));
                #24=FACE_OUTER_BOUND('',#23,.T.);
                #25=FACE('',(#24));
                #26=POLY_LOOP('',(#14,#15,#16));
                #27=FACE_OUTER_BOUND('',#26,.T.);
                #28=FACE('',(#27));
                #29=POLY_LOOP('',(#14,#16,#17));
                #30=FACE_OUTER_BOUND('',#29,.T.);
                #31=FACE('',(#30));
                #32=POLY_LOOP('',(#10,#11,#15));
                #33=FACE_OUTER_BOUND('',#32,.T.);
                #34=FACE('',(#33));
                #35=POLY_LOOP('',(#10,#15,#14));
                #36=FACE_OUTER_BOUND('',#35,.T.);
                #37=FACE('',(#36));
                #38=POLY_LOOP('',(#11,#12,#16));
                #39=FACE_OUTER_BOUND('',#38,.T.);
                #40=FACE('',(#39));
                #41=POLY_LOOP('',(#11,#16,#15));
                #42=FACE_OUTER_BOUND('',#41,.T.);
                #43=FACE('',(#42));
                #44=POLY_LOOP('',(#12,#13,#17));
                #45=FACE_OUTER_BOUND('',#44,.T.);
                #46=FACE('',(#45));
                #47=POLY_LOOP('',(#12,#17,#16));
                #48=FACE_OUTER_BOUND('',#47,.T.);
                #49=FACE('',(#48));
                #50=POLY_LOOP('',(#13,#10,#14));
                #51=FACE_OUTER_BOUND('',#50,.T.);
                #52=FACE('',(#51));
                #53=POLY_LOOP('',(#13,#14,#17));
                #54=FACE_OUTER_BOUND('',#53,.T.);
                #55=FACE('',(#54));
                #60=CLOSED_SHELL('',(#22,#25,#28,#31,#34,#37,#40,#43,#46,#49,#52,#55));
                #61=FACETED_BREP('plate',#60);
                ENDSEC;
                END-ISO-10303-21;
                """);

            var session = CadSession.Create("from-mm");
            session.ImportStep(step, "plate");
            var bounds = CadQuery.Bounds(session.Document, "plate");
            await Assert.That(bounds.Size.X).IsEqualTo(0.04f).Within(2e-4f);
            await Assert.That(bounds.Size.Y).IsEqualTo(0.02f).Within(2e-4f);
            await Assert.That(bounds.Size.Z).IsEqualTo(0.03f).Within(2e-4f);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task MultiGroupObjImportsAsOneModel()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cad-exchange-model-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var obj = Path.Combine(dir, "crate.obj");
            await File.WriteAllTextAsync(obj, """
                o body
                v 0 0 0
                v 1 0 0
                v 0 1 0
                f 1 2 3
                o lid
                v 0 0 1
                v 1 0 1
                v 0 1 1
                f 4 5 6
                """);

            var session = CadSession.Create("from-crate");
            var imported = session.ImportObj(obj, "crate");
            await Assert.That(imported.Count).IsEqualTo(1);
            await Assert.That(imported[0]).IsEqualTo("crate");
            var model = session.Document.Entities.Single(entity => entity.Name == "crate");
            await Assert.That(CadImportedModel.Is(model)).IsTrue();
            var parts = session.Document.Entities.Where(entity => entity.ParentId == model.Id).ToList();
            await Assert.That(parts.Count).IsEqualTo(2);
            await Assert.That(parts.Select(part => part.Name)).Contains("body");
            await Assert.That(parts.Select(part => part.Name)).Contains("lid");
            var bounds = CadQuery.Bounds(session.Document, "crate");
            await Assert.That(bounds.Size.Z).IsEqualTo(1f).Within(2e-4f);

            var tree = CadQuery.Hierarchy(session.Document);
            var node = FindNamed(tree, "crate");
            await Assert.That(node).IsNotNull();
            await Assert.That(node!.Children.Count).IsEqualTo(2);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static CadHierarchyNode? FindNamed(CadHierarchyNode node, string name)
    {
        if (string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase))
            return node;
        foreach (var child in node.Children)
        {
            if (FindNamed(child, name) is { } hit)
                return hit;
        }

        return null;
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
