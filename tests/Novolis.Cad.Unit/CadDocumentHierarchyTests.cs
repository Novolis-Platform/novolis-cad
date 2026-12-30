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
    public async Task Build_KeepsLoadedCargoSeparateFromHoldGear()
    {
        var document = HoldCargoDocument(out var catwalkId, out var winchId, out var accessId, out var liftId);
        var tree = CadDocumentHierarchy.Build(document);
        var loaded = FindNamed(tree, "C40 hold cargo");
        var cargo = FindNamed(tree, "Cargo and logistics");
        var catwalks = FindNamed(tree, "Hold catwalks");
        var handling = FindNamed(tree, "Cargo handling");
        var refs = FindNamed(tree, "Reference geometry");
        await Assert.That(FindNamed(loaded!, "C40-c0-t0")).IsNotNull();
        await Assert.That(FindNamed(loaded!, "pallet-jack-chassis")).IsNull();
        await Assert.That(FindNamed(catwalks!, "pallet-jack-chassis")).IsNull();
        await Assert.That(FindNamed(handling!, "pallet-jack-chassis")).IsNull();
        await Assert.That(cargo!.Children.Any(child => child.Name == "pallet-jack-chassis")).IsTrue();
        await Assert.That(FindNode(catwalks!, catwalkId)).IsNotNull();
        await Assert.That(FindNode(handling!, winchId)).IsNotNull();
        await Assert.That(FindNode(handling!, liftId)).IsNotNull();
        await Assert.That(FindNode(catwalks!, winchId)).IsNull();
        await Assert.That(FindNode(refs!, accessId)).IsNotNull();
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

    private static CadDocument HoldCargoDocument(
        out Guid catwalkId,
        out Guid winchId,
        out Guid accessId,
        out Guid liftId)
    {
        catwalkId = Guid.NewGuid();
        winchId = Guid.NewGuid();
        accessId = Guid.NewGuid();
        liftId = Guid.NewGuid();
        var c40Root = Guid.NewGuid();
        var jackRoot = Guid.NewGuid();
        var c40Definition = Guid.NewGuid();
        var jackDefinition = Guid.NewGuid();
        var document = new CadDocument { Name = "Hold" };
        document.Definitions =
        [
            new CadDefinition(c40Definition, "C40 freight container"),
            new CadDefinition(jackDefinition, "Manual pallet jack"),
        ];
        document.Instances =
        [
            HoldInstance(c40Definition, "C40-c0-t0", c40Root),
            HoldInstance(jackDefinition, "pallet-jack-chassis", jackRoot),
        ];
        document.Entities.Add(HoldBox(c40Root, "C40-c0-t0-shell"));
        document.Entities.Add(HoldBox(jackRoot, "pallet-jack-chassis"));
        document.Entities.Add(HoldPart(catwalkId, "solid", "cargo-catwalk-d0-landing", "cargo-catwalk", "cargoCatwalk"));
        document.Entities.Add(HoldPart(winchId, "box", "hold-rigging-port-cargo-winch", "arrangement-fitout", "cargoRigging"));
        document.Entities.Add(HoldPart(liftId, "box", "pallet-lift-platform", "goods-only", "interiorOnly"));
        document.Entities.Add(new CadEntity { Id = accessId, Kind = "reference", Name = "ext-access-host-CARGO-AFT" });
        document.Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(HoldRegistry(), CadJson.Options),
        };
        return document;
    }

    private static CadInstance HoldInstance(Guid definitionId, string name, Guid root) =>
        new(Guid.NewGuid(), definitionId, name, [0, 0, 0], new Dictionary<Guid, Guid> { [root] = root }, RootMember: root);

    private static CadEntity HoldBox(Guid id, string name) =>
        new()
        {
            Id = id,
            Kind = "box",
            Name = name,
            Points = [CadVec.Xyz(0, 0.2f, 0), CadVec.Xyz(0.4f, 0.2f, 1)],
        };

    private static CadEntity HoldPart(Guid id, string kind, string name, string role, string flag) =>
        new()
        {
            Id = id,
            Kind = kind,
            Name = name,
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement(role),
                [flag] = JsonSerializer.SerializeToElement(true),
            },
        };

    private static CadSemanticRegistry HoldRegistry() =>
        new()
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "SHIP", DisplayName = "Ship", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CARGO", DisplayName = "Cargo and logistics", ParentId = "SHIP", Kind = "SystemGroup" },
                new CadSemanticAssembly
                {
                    Id = "CARGO-SYSTEMS",
                    DisplayName = "Cargo systems and hatch gear",
                    ParentId = "CARGO",
                    Kind = "SystemGroup",
                    System = "Cargo",
                },
                new CadSemanticAssembly
                {
                    Id = "LOADED",
                    DisplayName = "C40 hold cargo",
                    ParentId = "CARGO",
                    Kind = "CargoStack",
                    System = "Cargo",
                },
                new CadSemanticAssembly { Id = "REFS", DisplayName = "Reference geometry", ParentId = "SHIP", Kind = "ReferenceGeometry" },
            ],
        };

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
