using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;
using Novolis.Modeling;

namespace Novolis.Cad.Unit;

public sealed class CadSceneBridgeTests
{
    [Test]
    public async Task SolidTessellator_Box_HasEightVertices()
    {
        var mesh = CadSolidTessellator.Box(new Vector3(1, 0.5f, 1));
        await Assert.That(mesh.VertexCount).IsEqualTo(8);
        await Assert.That(mesh.TriangleCount).IsEqualTo(12);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            var centroid = (a + b + c) / 3f;
            await Assert.That(Vector3.Dot(normal, centroid)).IsGreaterThan(0f);
        }
    }

    [Test]
    public async Task SolidTessellator_SphereAndCylinder_ProduceMeshes()
    {
        var sphere = CadSolidTessellator.Sphere(1f, 12, 16);
        var cyl = CadSolidTessellator.Cylinder(0.5f, 2f, 24);
        await Assert.That(sphere.VertexCount).IsGreaterThan(10);
        await Assert.That(cyl.VertexCount).IsGreaterThan(10);
        await AssertOutward(cyl);
        await AssertOutward(sphere);
        await AssertOutward(CadSolidTessellator.Cone(0.5f, 2f, 24));
        await AssertOutward(CadSolidTessellator.Cone(1.3f, 0.15f, 24, 0.9f));
        await AssertOutward(CadSolidTessellator.Wedge(new Vector3(1f, 0.5f, 1f)));
    }

    private static async Task AssertOutward(EditableMesh mesh)
    {
        var interior = Vector3.Zero;
        for (var v = 0; v < mesh.VertexCount; v++)
            interior += mesh.Vertices[v];
        interior /= mesh.VertexCount;
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            if (normal.LengthSquared() < 1e-8f)
                continue;
            var centroid = (a + b + c) / 3f;
            await Assert.That(Vector3.Dot(normal, centroid - interior)).IsGreaterThan(0f);
        }
    }

    [Test]
    public async Task WallTessellator_AbSegment_ProducesSlab()
    {
        var wall = new CadEntity
        {
            Kind = "wall",
            A = [0, 0, 0],
            B = [4, 0, 0],
            Height = 2.4f,
            Thickness = 0.2f,
        };
        var mesh = CadWallTessellator.TryTessellate(wall);
        await Assert.That(mesh).IsNotNull();
        await Assert.That(mesh!.VertexCount).IsEqualTo(8);
    }

    [Test]
    public async Task ToSceneDocument_BoxWallMaterial_BuildsExpectedNodes()
    {
        var cad = new CadDocument { Name = "BridgeFixture" };
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Mass",
            Center = [0, 0.5f, 0],
            HalfExtents = [1, 0.5f, 1],
            Material = "Concrete",
        });
        cad.Entities.Add(new CadEntity
        {
            Kind = "wall",
            Name = "Bulkhead",
            A = [0, 0, 0],
            B = [3, 0, 0],
            Height = 2.4f,
            Thickness = 0.15f,
            Sides = new CadWallSides { A = new CadWallSide { ShapeId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee") } },
        });

        var scene = CadSceneBridge.ToSceneDocument(cad, new CadSceneBridgeOptions { EnsureStudioLights = true });
        await Assert.That(scene.Name).IsEqualTo("BridgeFixture");
        await Assert.That(scene.Nodes.OfType<MeshNode>().Count()).IsEqualTo(2);
        foreach (var entity in cad.Entities)
        {
            var mesh = scene.Nodes.OfType<MeshNode>().FirstOrDefault(node => node.Id == entity.Id);
            await Assert.That(mesh).IsNotNull();
            await Assert.That(mesh!.Name).IsEqualTo(entity.Name);
        }
        await Assert.That(scene.Nodes.OfType<MaterialNode>().Count()).IsGreaterThanOrEqualTo(1);
        await Assert.That(scene.Nodes.OfType<MaterialNode>().Any(material => material.RecipeId == "cad.stock.concrete")).IsTrue();
        await Assert.That(scene.CadLinks).IsNotNull();
        await Assert.That(scene.CadLinks!.Count).IsEqualTo(1);
        await Assert.That(scene.Nodes.OfType<LightNode>().Count()).IsEqualTo(4);
        await Assert.That(scene.Nodes.OfType<LightNode>().Any(light => light.Name == "Sun")).IsTrue();

        var tmp = Path.Combine(Path.GetTempPath(), $"cad-bridge-{Guid.NewGuid():N}.nov3djson");
        try
        {
            CadSceneBridge.SaveNov3dJson(cad, tmp);
            var loaded = SceneSerializer.Load(tmp);
            await Assert.That(loaded.Nodes.OfType<MeshNode>().Count()).IsEqualTo(2);
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }

    [Test]
    public async Task ToSceneDocument_GlassMaterial_WritesTransparentAlpha()
    {
        var cad = new CadDocument { Name = "GlassFixture" };
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Canopy",
            Center = [0, 1.2f, 0],
            HalfExtents = [0.6f, 0.4f, 0.02f],
            Material = "Glass",
        });

        var scene = CadSceneBridge.ToSceneDocument(cad);
        var glass = scene.Nodes.OfType<MaterialNode>().Single(node => node.Name == "Glass");
        await Assert.That(glass.Color.Length).IsEqualTo(4);
        await Assert.That(glass.Color[3]).IsEqualTo(56f / 255f).Within(0.001f);
    }

    [Test]
    public async Task ToSceneDocument_SkipsHiddenEntities()
    {
        var cad = new CadDocument { Name = "HiddenFixture" };
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Shown",
            Center = [0, 0.5f, 0],
            HalfExtents = [0.4f, 0.4f, 0.4f],
        });
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Hidden hatch slab",
            Center = [0, 1.5f, 0],
            HalfExtents = [0.4f, 0.8f, 0.05f],
            Visible = false,
        });

        var scene = CadSceneBridge.ToSceneDocument(cad);
        await Assert.That(scene.Nodes.OfType<MeshNode>().Select(node => node.Name)).Contains("Shown");
        await Assert.That(scene.Nodes.OfType<MeshNode>().Any(node => node.Name == "Hidden hatch slab")).IsFalse();
    }

    [Test]
    public async Task ToSceneDocument_ParentId_NestsChildMesh()
    {
        var parent = new CadEntity
        {
            Kind = "box",
            Name = "Hull",
            Center = [0, 0.5f, 0],
            HalfExtents = [1, 0.5f, 1],
        };
        var child = new CadEntity
        {
            Kind = "box",
            Name = "Hatch",
            ParentId = parent.Id,
            Center = [0, 1.2f, 0],
            HalfExtents = [0.3f, 0.1f, 0.3f],
        };
        var cad = new CadDocument { Name = "HierarchyFixture" };
        cad.Entities.Add(parent);
        cad.Entities.Add(child);

        var scene = CadSceneBridge.ToSceneDocument(cad);
        var hull = scene.Nodes.OfType<MeshNode>().Single(node => node.Id == parent.Id);
        var hatch = scene.Nodes.OfType<MeshNode>().Single(node => node.Id == child.Id);
        await Assert.That(hatch.ParentId).IsEqualTo(hull.Id);
        await Assert.That(scene.Nodes.OfType<GroupNode>().Any(group => group.Name == "Materials")).IsTrue();
        await Assert.That(scene.CadLinks![0].EntityIds).Contains(scene.Nodes.OfType<GroupNode>().First(group => group.Name == "Materials").Id);
    }

    [Test]
    public async Task ToSceneDocument_ImportedModel_NestsPartMeshes()
    {
        var model = new CadEntity
        {
            Kind = CadImportedModel.Kind,
            Name = "crate",
        };
        var body = new CadEntity
        {
            Kind = "mesh",
            Name = "body",
            ParentId = model.Id,
            MeshVertices = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(1, 0, 0), CadVec.Xyz(0, 1, 0)],
            MeshIndices = [0, 1, 2],
        };
        var cad = new CadDocument { Name = "ImportFixture" };
        cad.Entities.Add(model);
        cad.Entities.Add(body);

        var scene = CadSceneBridge.ToSceneDocument(cad);
        var group = scene.Nodes.OfType<GroupNode>().Single(node => node.Id == model.Id);
        var mesh = scene.Nodes.OfType<MeshNode>().Single(node => node.Id == body.Id);
        await Assert.That(group.Name).IsEqualTo("crate");
        await Assert.That(mesh.ParentId).IsEqualTo(group.Id);
    }

    [Test]
    public async Task ToSceneDocument_StageOptions_SkipCamerasAndSun()
    {
        var cad = new CadDocument { Name = "StageFixture" };
        cad.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "Hull",
            Center = [0, 0.5f, 0],
            HalfExtents = [1, 0.5f, 1],
        });
        cad.Entities.Add(new CadEntity
        {
            Kind = "camera",
            Name = "CadCamera",
            Center = [4, 3, 6],
        });

        var scene = CadSceneBridge.ToSceneDocument(cad, new CadSceneBridgeOptions
        {
            IncludeCameras = false,
            IncludeEnvironmentSun = false,
            EnsureStudioLights = false,
        });
        await Assert.That(scene.Nodes.OfType<CameraNode>().Any()).IsFalse();
        await Assert.That(scene.Nodes.OfType<LightNode>().Any(light => light.Name == "Sun")).IsFalse();
        await Assert.That(scene.Nodes.OfType<MeshNode>().Any(mesh => mesh.Name == "Hull")).IsTrue();
    }

    [Test]
    public async Task SolidTessellator_Tube_KeepsOpenBore()
    {
        var tube = CadSolidTessellator.Tube(1.43f, 1.25f, 0.79f, 24);
        await Assert.That(tube.VertexCount).IsEqualTo(96);
        await Assert.That(tube.TriangleCount).IsEqualTo(192);
        var inner = tube.Vertices.Count(v => MathF.Abs(MathF.Sqrt(v.X * v.X + v.Z * v.Z) - 1.25f) < 0.001f);
        await Assert.That(inner).IsEqualTo(48);
        var entity = new CadEntity
        {
            Kind = "tube",
            Center = [0, 1.3875f, -1.675f],
            Radius = 1.43f,
            RadiusTop = 1.25f,
            Height = 0.79f,
            Normal = [0, 0, 1],
        };
        var placed = CadSolidTessellator.TryTessellate(entity);
        await Assert.That(placed).IsNotNull();
        await Assert.That(placed!.VertexCount).IsEqualTo(96);
    }

    [Test]
    public async Task MeshCsg_UnionOfHubAndOverlappingTooth_IsClosed()
    {
        var hub = CadSolidTessellator.Cylinder(0.10f, 0.075f, 24);
        var tooth = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "box",
            Center = [0.11f, 0, 0],
            HalfExtents = [0.04f, 0.0375f, 0.02f],
        })!;

        var joined = CadMeshCsg.Apply(hub, tooth, MeshBooleanKind.Union);

        await Assert.That(joined.FindBoundaryEdges()).IsEmpty();
        await Assert.That(joined.Vertices.Any(v => v.X > 0.149f)).IsTrue();
        await Assert.That(joined.TriangleCount).IsGreaterThan(0);
    }

    [Test]
    public async Task MeshCsg_RepeatedHubUnions_RemainClosed()
    {
        var joined = CadSolidTessellator.Cylinder(0.10f, 0.075f, 24);
        foreach (var (center, halfExtents) in new[]
        {
            (new Vector3(0.11f, 0, 0), new Vector3(0.04f, 0.0375f, 0.02f)),
            (new Vector3(-0.11f, 0, 0), new Vector3(0.04f, 0.0375f, 0.02f)),
            (new Vector3(0, 0, 0.11f), new Vector3(0.02f, 0.0375f, 0.04f)),
            (new Vector3(0, 0, -0.11f), new Vector3(0.02f, 0.0375f, 0.04f)),
        })
        {
            var tooth = CadSolidTessellator.TryTessellate(new CadEntity
            {
                Kind = "box",
                Center = [center.X, center.Y, center.Z],
                HalfExtents = [halfExtents.X, halfExtents.Y, halfExtents.Z],
            })!;
            joined = CadMeshCsg.Apply(joined, tooth, MeshBooleanKind.Union);
        }

        await Assert.That(joined.FindBoundaryEdges()).IsEmpty();
        await Assert.That(joined.Vertices.Any(v => v.X > 0.149f)).IsTrue();
        await Assert.That(joined.Vertices.Any(v => v.X < -0.149f)).IsTrue();
        await Assert.That(joined.Vertices.Any(v => v.Z > 0.149f)).IsTrue();
        await Assert.That(joined.Vertices.Any(v => v.Z < -0.149f)).IsTrue();
    }

    [Test]
    public async Task MeshCsg_UnionOfHoledPlates_FinishesWithASeatOpening()
    {
        var outer = Plate(0.004f, 0.18f);
        var inner = Plate(0.012f, 0.22f);
        var started = DateTime.UtcNow;
        var welded = CadMeshCsg.Apply(outer, inner, MeshBooleanKind.Union);
        await Assert.That((DateTime.UtcNow - started).TotalSeconds).IsLessThan(5);
        await Assert.That(welded.TriangleCount).IsGreaterThan(12);
        await Assert.That(welded.Vertices.Any(v => MathF.Abs(v.X) < 0.05f && MathF.Abs(v.Z) < 0.05f)).IsFalse();
        await Assert.That(welded.Vertices.Any(v => v.X > 0.4f)).IsTrue();
    }

    private static EditableMesh Plate(float centerY, float hole)
    {
        var plate = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "box",
            Center = [0, centerY, 0],
            HalfExtents = [0.5f, 0.004f, 0.5f],
        })!;
        var cutter = CadSolidTessellator.TryTessellate(new CadEntity
        {
            Kind = "box",
            Center = [0, centerY, 0],
            HalfExtents = [hole, 0.02f, hole],
        })!;
        return CadMeshCsg.Apply(plate, cutter, MeshBooleanKind.Difference);
    }
}
