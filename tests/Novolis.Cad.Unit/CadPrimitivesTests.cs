using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Unit;

public sealed class CadPrimitivesTests
{
    [Test]
    public async Task WorkspaceMapping_ParsesAliases()
    {
        await Assert.That(CadWorkspaceMapping.Parse("draft")).IsEqualTo(CadWorkspace.Cad);
        await Assert.That(CadWorkspaceMapping.Parse("model")).IsEqualTo(CadWorkspace.Preview);
        await Assert.That(CadWorkspaceMapping.Parse("modeling")).IsEqualTo(CadWorkspace.Modeling);
        await Assert.That(CadWorkspaceMapping.Parse("preview")).IsEqualTo(CadWorkspace.Preview);
        await Assert.That(CadWorkspaceMapping.ToDisplay(CadWorkspace.Cad)).IsEqualTo("CAD");
    }

    [Test]
    public async Task Document_JsonRoundTrip_PreservesEntities()
    {
        var doc = new CadDocument { Name = "RoundTrip" };
        var id = Guid.NewGuid();
        doc.Entities.Add(new CadEntity
        {
            Id = id,
            Kind = "box",
            Center = [0f, 0.5f, 0f],
            HalfExtents = [1f, 0.5f, 1f],
            Operation = null,
        });
        doc.Entities.Add(new CadEntity
        {
            Kind = "boolean",
            Operation = "subtract",
            Mode = "solid",
            TargetId = id,
            CutterId = Guid.NewGuid(),
        });

        var json = JsonSerializer.Serialize(doc);
        var loaded = JsonSerializer.Deserialize<CadDocument>(json);
        await Assert.That(loaded).IsNotNull();
        await Assert.That(loaded!.Name).IsEqualTo("RoundTrip");
        await Assert.That(loaded.Entities.Count).IsEqualTo(2);
        await Assert.That(loaded.Entities[0].Id).IsEqualTo(id);
        await Assert.That(loaded.Entities[1].Kind).IsEqualTo("boolean");
    }

    [Test]
    public async Task CadVec_LevelFromElevation()
    {
        await Assert.That(CadVec.LevelFromElevation(0f)).IsEqualTo(0);
        await Assert.That(CadVec.LevelFromElevation(CadVec.LevelSpacingMeters)).IsEqualTo(1);
        await Assert.That(CadVec.LevelFromElevation(-CadVec.LevelSpacingMeters)).IsEqualTo(-1);
    }

    [Test]
    public async Task CadEntity_JsonRoundTrip_PreservesStyleAndTransform()
    {
        var doc = new CadDocument { Name = "Styled" };
        doc.Entities.Add(new CadEntity
        {
            Kind = "line",
            Style = new CadStyle
            {
                Linetype = "Dashed",
                LineWeightMm = 0.35f,
                Color = [1f, 0f, 0f],
                ColorIndex = 1,
            },
            Transform = new CadTransform
            {
                Center = [1, 2, 3],
                RotationY = 45f,
                Scale = [2, 2, 2],
            },
            BaseTransform = new CadTransform { Center = [0, 0, 0] },
        });

        var json = JsonSerializer.Serialize(doc);
        var loaded = JsonSerializer.Deserialize<CadDocument>(json);
        await Assert.That(loaded!.Entities[0].Style!.Linetype).IsEqualTo("Dashed");
        await Assert.That(loaded.Entities[0].Transform!.RotationY).IsEqualTo(45f);
        await Assert.That(loaded.Entities[0].BaseTransform!.Center![0]).IsEqualTo(0f);
    }

    [Test]
    public async Task CadDocument_JsonRoundTrip_PreservesHooksShapesAndSwing()
    {
        var hookId = Guid.NewGuid();
        var doc = new CadDocument
        {
            Shapes = [new CadShapeRef { Name = "ProfileA" }],
            Entities =
            [
                new CadEntity
                {
                    Kind = "opening",
                    Hooks =
                    [
                        new CadHook
                        {
                            Id = hookId,
                            Tag = "hinge",
                            Position = [0, 1, 0],
                            Normal = [0, 0, 1],
                        },
                    ],
                    Swing = new CadOpeningSwing
                    {
                        StartAngle = 0,
                        EndAngle = 90,
                        Direction = [0, 0, 1],
                    },
                },
            ],
        };
        var loaded = JsonSerializer.Deserialize<CadDocument>(JsonSerializer.Serialize(doc));
        await Assert.That(loaded!.Shapes![0].Name).IsEqualTo("ProfileA");
        await Assert.That(loaded.Entities[0].Hooks![0].Tag).IsEqualTo("hinge");
        await Assert.That(loaded.Entities[0].Swing!.EndAngle).IsEqualTo(90);
    }

    [Test]
    public async Task CylinderAxis_DefaultsToYAndNormalizesStoredAxis()
    {
        var upright = new CadEntity { Kind = "cylinder", Center = [0, 0, 0] };
        await Assert.That(CadCylinderAxis.Of(upright)).IsEqualTo(Vector3.UnitY);

        var alongX = new CadEntity { Kind = "cylinder", Center = [1, 2, 3], Normal = [2, 0, 0] };
        await Assert.That(CadCylinderAxis.Of(alongX)).IsEqualTo(Vector3.UnitX);
        var placed = Vector3.Transform(new Vector3(0, 1, 0), CadCylinderAxis.Placement(alongX));
        await Assert.That(placed.X).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(placed.Y).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(placed.Z).IsEqualTo(3f).Within(0.0001f);

        alongX.Radius = 0.07f;
        alongX.Height = 0.16f;
        CadCylinderAxis.GetBounds(alongX, out var min, out var max);
        await Assert.That(max.X - min.X).IsEqualTo(0.16f).Within(0.0001f);
        await Assert.That(max.Y - min.Y).IsEqualTo(0.14f).Within(0.0001f);
        await Assert.That(max.Z - min.Z).IsEqualTo(0.14f).Within(0.0001f);
    }

    [Test]
    public async Task DraftMesh_ProxiesOpenGratingProfiles()
    {
        var entity = new CadEntity
        {
            Name = "cargo-catwalk-d0",
            Kind = "mesh",
            SolidKernel = "fittedProfile",
            MeshVertices =
            [
                CadVec.Xyz(-1f, 0f, -1f),
                CadVec.Xyz(1f, 0f, -1f),
                CadVec.Xyz(1f, 0.1f, 1f),
                CadVec.Xyz(-1f, 0.1f, 1f),
            ],
            MeshIndices = [0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2],
            Properties = new Dictionary<string, System.Text.Json.JsonElement>
            {
                ["fittedProfile"] = System.Text.Json.JsonSerializer.SerializeToElement(new
                {
                    Kind = "box",
                    Operations = Enumerable.Range(0, 8).Select(i => new { Add = false, Detail = "open grating" }).ToArray(),
                }),
            },
        };
        var dense = new Novolis.Math.Geometry.EditableMesh(
            [
                new Vector3(-1f, 0f, -1f),
                new Vector3(1f, 0f, -1f),
                new Vector3(1f, 0.1f, 1f),
                new Vector3(-1f, 0.1f, 1f),
            ],
            [0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2, 0, 2, 3, 0, 1, 2]);

        await Assert.That(CadMeshPreview.UsesDraftProxy(entity)).IsTrue();
        var preview = CadMeshPreview.DraftMesh(entity, dense);
        await Assert.That(preview.TriangleCount).IsEqualTo(12);

        entity.SolidKernel = null;
        entity.Name = "deck-plate";
        entity.Properties = null;
        await Assert.That(CadMeshPreview.UsesDraftProxy(entity)).IsFalse();
        await Assert.That(CadMeshPreview.DraftMesh(entity, dense).TriangleCount).IsEqualTo(dense.TriangleCount);

        entity.SolidKernel = "fittedProfile";
        entity.Name = "cargo-catwalk-d0";
        entity.Properties = new Dictionary<string, System.Text.Json.JsonElement>
        {
            ["fittedProfile"] = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                kind = "box",
                operations = Enumerable.Range(0, 8).Select(i => new { add = false, detail = "open grating" }).ToArray(),
            }),
        };
        await Assert.That(CadMeshPreview.UsesDraftProxy(entity)).IsTrue();
    }
}
