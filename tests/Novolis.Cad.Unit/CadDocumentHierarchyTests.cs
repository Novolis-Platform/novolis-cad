using System.Text.Json;
using Novolis.Cad.Hierarchy;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadDocumentHierarchyTests
{
    [Test]
    public async Task Build_ReadsSemanticRegistryAndSpaces()
    {
        var plateId = Guid.NewGuid();
        var spaceId = Guid.NewGuid();
        var chairId = Guid.NewGuid();
        var document = new CadDocument { Name = "Cabin" };
        document.Entities.Add(new CadEntity
        {
            Id = spaceId,
            Kind = "space",
            Name = "BRIDGE",
            Level = 0,
            Points = [CadVec.Xyz(0, 4.4f, 25), CadVec.Xyz(1, 4.4f, 25), CadVec.Xyz(1, 4.4f, 26)],
        });
        document.Entities.Add(new CadEntity
        {
            Id = chairId,
            Kind = "box",
            Name = "outfit-BRIDGE-captain-chair",
            SpaceIds = [spaceId],
            Points = [CadVec.Xyz(0, 4.8f, 24), CadVec.Xyz(0.3f, 0.4f, 0.3f)],
        });
        document.Entities.Add(new CadEntity
        {
            Id = plateId,
            Kind = "box",
            Name = "bh-plate",
            Points = [CadVec.Xyz(0, 6, 15), CadVec.Xyz(1, 1, 0.05f)],
        });
        document.Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(
                new CadSemanticRegistry
                {
                    Assemblies =
                    [
                        new CadSemanticAssembly { Id = "SHIP", DisplayName = "Ship", Kind = "ShipRoot" },
                        new CadSemanticAssembly
                        {
                            Id = "BRIDGE-FIT",
                            DisplayName = "Bridge fit-out",
                            ParentId = "SHIP",
                        },
                    ],
                    Parts =
                    [
                        new CadSemanticPart
                        {
                            Id = "CHAIR",
                            AssemblyId = "BRIDGE-FIT",
                            DisplayName = "captain-chair",
                            EntityId = chairId,
                        },
                    ],
                },
                CadJson.Options),
        };

        var tree = CadQuery.Hierarchy(document);
        await Assert.That(tree.Children.Any(child => child.Name == "Ship")).IsTrue();
        await Assert.That(tree.Children.Any(child => child.Name is "Spaces" or "Layers")).IsFalse();
        var members = CadQuery.Members(document, "captain-chair");
        await Assert.That(members.Count).IsEqualTo(1);
        await Assert.That(members[0].Id).IsEqualTo(chairId);

        var space = CadQuery.Members(document, "BRIDGE");
        await Assert.That(space.Any(entity => entity.Id == chairId)).IsTrue();
        await Assert.That(CadDocumentHierarchy.Spaces(document).Any(node => node.Name == "BRIDGE")).IsTrue();

        var registry = CadHierarchyRegistry.FromDocument(document);
        await Assert.That(registry.TryGetAssembly(AssemblyId.Of("SHIP"), out _)).IsTrue();
        await Assert.That(registry.Parts.Any(part => part.EntityId == chairId)).IsTrue();
    }

    [Test]
    public async Task Pick_FallsBackToAssemblyName()
    {
        var entityId = Guid.NewGuid();
        var document = new CadDocument();
        document.Entities.Add(new CadEntity
        {
            Id = entityId,
            Kind = "box",
            Name = "seat",
            Points = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(0.2f, 0.2f, 0.2f)],
        });
        document.Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(
                new CadSemanticRegistry
                {
                    Assemblies = [new CadSemanticAssembly { Id = "CHAIR", DisplayName = "captain-chair" }],
                    Parts =
                    [
                        new CadSemanticPart
                        {
                            Id = "SEAT",
                            AssemblyId = "CHAIR",
                            DisplayName = "seat",
                            EntityId = entityId,
                        },
                    ],
                },
                CadJson.Options),
        };

        var picked = CadQuery.Pick(document, CadPick.Named("captain-chair"));
        await Assert.That(picked.Count).IsEqualTo(1);
        await Assert.That(picked[0].Id).IsEqualTo(entityId);
    }

    [Test]
    public async Task EnumerateWorldPoints_IncludesMeshAndSolidKinds()
    {
        var mesh = CadVec.EnumerateWorldPoints(new CadEntity
        {
            Kind = "mesh",
            MeshVertices = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(2, 1, 3)],
        }).ToArray();
        await Assert.That(mesh.Length).IsEqualTo(2);

        var solid = CadVec.EnumerateWorldPoints(new CadEntity
        {
            Kind = "solid",
            MeshVertices = [CadVec.Xyz(-1, 0, -1), CadVec.Xyz(1, 2, 1)],
        }).ToArray();
        await Assert.That(solid.Length).IsEqualTo(2);
    }

    [Test]
    public async Task MatchesLevel_StackedSpaceKeepsLevelWhenFloorYIsWorld()
    {
        var space = new CadEntity
        {
            Kind = "space",
            Level = 0,
            Points = [CadVec.Xyz(0, 4.4f, 16), CadVec.Xyz(1, 4.4f, 16)],
        };
        await Assert.That(CadVec.MatchesLevel(space, 0f, 0.05f)).IsTrue();
        await Assert.That(CadVec.MatchesLevel(space, CadVec.LevelSpacingMeters, 0.05f)).IsFalse();
        var document = new CadDocument { Entities = [space] };
        await Assert.That(CadDocumentHierarchy.LevelIndexFromElevation(document, 4.4f)).IsEqualTo(0);
    }
}
