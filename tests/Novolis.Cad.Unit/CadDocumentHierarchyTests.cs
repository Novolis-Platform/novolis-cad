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

        var ship = tree.Children.First(child => child.Name == "Ship");
        await Assert.That(ship.Children.Any(child => child.Name == "Bridge fit-out")).IsTrue();
        await Assert.That(ship.Children.Any(child => child.Name == "Unplaced")).IsTrue();
        await Assert.That(ship.Children.Any(child => child.Name == "bh-plate")).IsFalse();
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

    [Test]
    public async Task Build_NestsPhysicalRelationshipParents()
    {
        var daisId = Guid.NewGuid();
        var chairId = Guid.NewGuid();
        var document = new CadDocument { Name = "Bridge" };
        document.Entities.Add(new CadEntity
        {
            Id = daisId,
            Kind = "cylinder",
            Name = "command-dais",
            Center = CadVec.Xyz(0, 0.05f, 0),
            Radius = 1.2f,
            Height = 0.1f,
        });
        document.Entities.Add(new CadEntity
        {
            Id = chairId,
            Kind = "box",
            Name = "captain-chair",
            Points = [CadVec.Xyz(0, 0.4f, 0), CadVec.Xyz(0.2f, 0.2f, 0.2f)],
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["physicalRelationship"] = JsonSerializer.SerializeToElement(new { parent = daisId }),
            },
        });

        var tree = CadDocumentHierarchy.Build(document);
        var dais = FindNode(tree, daisId);
        await Assert.That(dais).IsNotNull();
        await Assert.That(dais!.Children.Any(child => child.EntityId == chairId)).IsTrue();
        await Assert.That(tree.Children.Any(child => child.Name is "Unplaced" or "Objects" or "Other assemblies")).IsFalse();
    }

    [Test]
    public async Task Build_NestsUnregisteredChildrenUnderRegisteredParents()
    {
        var plateId = Guid.NewGuid();
        var daisId = Guid.NewGuid();
        var chairId = Guid.NewGuid();
        var document = new CadDocument { Name = "Cabin" };
        document.Entities.Add(new CadEntity
        {
            Id = plateId,
            Kind = "box",
            Name = "deck-face",
            Center = CadVec.Xyz(0, 0, 0),
            HalfExtents = CadVec.Xyz(2, 0.05f, 2),
        });
        document.Entities.Add(new CadEntity
        {
            Id = daisId,
            Kind = "cylinder",
            Name = "command-dais",
            Center = CadVec.Xyz(0, 0.1f, 0),
            Radius = 1.2f,
            Height = 0.1f,
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["physicalRelationship"] = JsonSerializer.SerializeToElement(new { parent = plateId }),
                ["role"] = JsonSerializer.SerializeToElement("outfit"),
            },
        });
        document.Entities.Add(new CadEntity
        {
            Id = chairId,
            Kind = "box",
            Name = "captain-chair",
            Center = CadVec.Xyz(0, 0.4f, 0),
            HalfExtents = CadVec.Xyz(0.2f, 0.2f, 0.2f),
            ParentId = daisId,
        });
        document.Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(
                new CadSemanticRegistry
                {
                    Assemblies =
                    [
                        new CadSemanticAssembly { Id = "ROOT", DisplayName = "Model", Kind = "Root" },
                        new CadSemanticAssembly
                        {
                            Id = "DECK",
                            DisplayName = "Deck structure",
                            ParentId = "ROOT",
                            Kind = "PhysicalStructure",
                        },
                        new CadSemanticAssembly
                        {
                            Id = "FURNITURE",
                            DisplayName = "Furniture and fixtures",
                            ParentId = "ROOT",
                            Kind = "OutfitGroup",
                        },
                    ],
                    Parts =
                    [
                        new CadSemanticPart
                        {
                            Id = "PLATE",
                            AssemblyId = "DECK",
                            DisplayName = "deck-face",
                            EntityId = plateId,
                        },
                    ],
                },
                CadJson.Options),
        };

        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNamed(tree, "Other assemblies")).IsNull();
        await Assert.That(FindNamed(tree, "Objects")).IsNull();
        await Assert.That(FindNamed(tree, "Unplaced")).IsNull();
        var plate = FindNode(tree, plateId);
        await Assert.That(plate).IsNotNull();
        await Assert.That(plate!.Children.Any(child => child.EntityId == daisId)).IsFalse();
        var furniture = FindNamed(tree, "Furniture and fixtures");
        await Assert.That(furniture).IsNotNull();
        await Assert.That(FindNode(furniture!, daisId)).IsNotNull();
        var dais = FindNode(tree, daisId);
        await Assert.That(dais!.Children.Any(child => child.EntityId == chairId)).IsTrue();
    }

    [Test]
    public async Task Build_GroupsCrowdedUniqueRolesByKind()
    {
        var document = new CadDocument { Name = "Courier" };
        for (var i = 0; i < 20; i++)
        {
            document.Entities.Add(new CadEntity
            {
                Id = Guid.NewGuid(),
                Kind = "box",
                Name = $"web-{i}",
                Points = [CadVec.Xyz(i, 0, 0), CadVec.Xyz(0.2f, 0.2f, 0.2f)],
                Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["role"] = JsonSerializer.SerializeToElement($"AIR {i}"),
                },
            });
            document.Entities.Add(new CadEntity
            {
                Id = Guid.NewGuid(),
                Kind = "mesh",
                Name = $"fairing-{i}",
                Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["role"] = JsonSerializer.SerializeToElement($"fairing {i}"),
                },
            });
        }

        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(tree.Children.Any(child => child.Name == "box")).IsTrue();
        await Assert.That(tree.Children.Any(child => child.Name == "mesh")).IsTrue();
        await Assert.That(tree.Children.Any(child => child.Name.StartsWith("AIR ", StringComparison.Ordinal))).IsFalse();
        var boxes = tree.Children.First(child => child.Name == "box");
        await Assert.That(boxes.Children.Count).IsEqualTo(20);
    }

    [Test]
    public async Task Build_SplitsCrowdedSameRoleNames()
    {
        var document = new CadDocument { Name = "Engine" };
        for (var i = 0; i < 40; i++)
        {
            document.Entities.Add(new CadEntity
            {
                Kind = "mesh",
                Name = i < 20 ? $"ENG2 Wall placard {i}" : $"ENG2 Decal power {i}",
                Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["role"] = JsonSerializer.SerializeToElement("visual-finish"),
                },
            });
        }

        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(MaxChildren(tree)).IsLessThanOrEqualTo(32);
        await Assert.That(FindNamed(tree, "ENG2 Wall")).IsNotNull();
        await Assert.That(FindNamed(tree, "ENG2 Decal")).IsNotNull();
    }

    private static int MaxChildren(CadHierarchyNode node)
    {
        var max = node.Children.Count;
        foreach (var child in node.Children)
            max = System.Math.Max(max, MaxChildren(child));
        return max;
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

    private static CadHierarchyNode? FindNode(CadHierarchyNode node, Guid id)
    {
        if (node.EntityId == id)
            return node;
        foreach (var child in node.Children)
        {
            if (FindNode(child, id) is { } hit)
                return hit;
        }

        return null;
    }
}
