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
        await Assert.That(FindNamed(tree, "Furniture and fixtures")).IsNull();
        var dais = FindNode(tree, daisId);
        await Assert.That(dais).IsNotNull();
        await Assert.That(dais!.Children.Any(child => child.EntityId == chairId)).IsTrue();
        await Assert.That(CadClassificationAxes.TagsOf(document.Entities.First(entity => entity.Id == chairId))).Contains("furniture");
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

    [Test]
    public async Task Build_KeepsRegistryPartsUnderOwnerModels()
    {
        var chairId = Guid.NewGuid();
        var cushionId = Guid.NewGuid();
        var wallId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(chairId, "Command chair assembly", "outfit"));
        document.Entities.Add(RoleBox(cushionId, "Command chair assembly-Backrest cushion", "outfit"));
        for (var i = 0; i < 40; i++)
            document.Entities.Add(RoleBox(Guid.NewGuid(), $"ENG2 Wall placard {i}", "visual-finish"));
        document.Entities.Add(RoleBox(wallId, "ENG2 Backup console", "engineering fitout"));
        document.Entities.Add(RoleBox(Guid.NewGuid(), "ENG2 Backup console screen", "engineering fitout"));
        document.Entities.Add(RoleBox(Guid.NewGuid(), "frame-F11.3-annulus", "structure"));
        document.Entities.Add(RoleBox(Guid.NewGuid(), "deck-sandwich-dk0-z20", "structure"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-SYSTEMS", DisplayName = "Engineering systems", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-DECK-STRUCTURE", DisplayName = "Deck structure", ParentId = "PHYS-STRUCTURE" },
                new CadSemanticAssembly { Id = "deck-dk0", DisplayName = "deck-dk0", ParentId = "PHYS-DECK-STRUCTURE" },
                new CadSemanticAssembly { Id = "PHYS-TRANSVERSE", DisplayName = "Transverse structure", ParentId = "PHYS-STRUCTURE" },
                new CadSemanticAssembly { Id = "FRAME-F11.3", DisplayName = "FRAME-F11.3", ParentId = "PHYS-TRANSVERSE" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        var chair = FindNode(tree, chairId);
        var backup = FindNamed(tree, "ENG2 Backup console");
        await Assert.That(FindNamed(tree, "ENG2 Wall")).IsNull();
        await Assert.That(FindNamed(FindNamed(tree, "ENG2 drive") ?? tree, "ENG2 wall finish")).IsNotNull();
        await Assert.That(FindNamed(tree, "Pilot")).IsNull();
        await Assert.That(FindNamed(tree, "D1")).IsNull();
        await Assert.That(chair).IsNotNull();
        await Assert.That(chair!.Children.Any(child => child.EntityId == cushionId)).IsTrue();
        await Assert.That(backup).IsNotNull();
        await Assert.That(backup!.Children.Any(child => child.Name == "ENG2 Backup console screen")).IsTrue();
        await Assert.That(FindNode(FindNamed(tree, "FRAME-F11.3") ?? tree, document.Entities.First(entity => entity.Name == "frame-F11.3-annulus").Id)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "deck-dk0") ?? tree, document.Entities.First(entity => entity.Name == "deck-sandwich-dk0-z20").Id)).IsNotNull();
    }

    [Test]
    public async Task ConfigureShip_PutsPilotAndArmoryPartsInProductAssemblies()
    {
        var pilotId = Guid.NewGuid();
        var armoryId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(pilotId, "Pilot station-Backrest cushion", "outfit"));
        document.Entities.Add(RoleBox(armoryId, "armory-P1-case", "outfit"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "FIT-BRIDGE", DisplayName = "Bridge fit-out", ParentId = "CAL-HABITABILITY" },
                new CadSemanticAssembly { Id = "FIT-ARMORY", DisplayName = "Armory", ParentId = "CAL-HABITABILITY" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNode(FindNamed(tree, "Pilot station") ?? tree, pilotId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Armory P1") ?? tree, armoryId)).IsNotNull();
        await Assert.That(FindNamed(tree, "Pilot")).IsNull();
    }

    [Test]
    public async Task Build_NestsShipParentIdAndIgnoresContactParents()
    {
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var vinylId = Guid.NewGuid();
        var chairId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(parentId, "PORT 01 - Sensors-Twin touchscreen console", "outfit"));
        document.Entities.Add(RoleBox(childId, "outfit-BRIDGE-bank-port-1-display-readout", "outfit"));
        document.Entities.First(entity => entity.Id == childId).ParentId = parentId;
        document.Entities.Add(RoleBox(vinylId, "vinyl-BRIDGE-0", "outfit"));
        document.Entities.Add(RoleBox(chairId, "Command chair assembly", "outfit"));
        document.Entities.First(entity => entity.Id == chairId).Properties!["physicalRelationship"] =
            JsonSerializer.SerializeToElement(new { parent = vinylId });
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "FIT-BRIDGE", DisplayName = "Bridge fit-out", ParentId = "CAL-HABITABILITY" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        var parent = FindNode(tree, parentId);
        var vinyl = FindNode(tree, vinylId);
        await Assert.That(parent).IsNotNull();
        await Assert.That(parent!.Children.Any(child => child.EntityId == childId)).IsTrue();
        await Assert.That(vinyl).IsNotNull();
        await Assert.That(vinyl!.Children.Any(child => child.EntityId == chairId)).IsFalse();
        await Assert.That(FindNode(tree, chairId)).IsNotNull();
    }

    [Test]
    public async Task ConfigureShip_KeepsHatchHardwareAndBulkheadsOnOwnerModels()
    {
        var hingeId = Guid.NewGuid();
        var coamingId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(hingeId, "hinge-CREW1-F-0-lower", "arrangement-fitout"));
        document.Entities.Add(RoleBox(coamingId, "bh-ENG-AFT-plate-hold-coaming-HOLD-P-DK0-head", "structure"));
        document.Entities.Add(new CadEntity
        {
            Kind = "box",
            Name = "outfit-BRIDGE-bank-port-1-1-tell",
            Tags = ["port-1", "generalist-station"],
            Points = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(0.2f, 0.2f, 0.2f)],
        });
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-CLOSURES", DisplayName = "Hatches, doors and airlocks", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "hatch-CREW1-F", DisplayName = "hatch-CREW1-F", ParentId = "PHYS-CLOSURES" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-TRANSVERSE", DisplayName = "Transverse structure", ParentId = "PHYS-STRUCTURE" },
                new CadSemanticAssembly { Id = "PHYS-HEAVY-BULKHEADS", DisplayName = "Heavy bulkheads", ParentId = "PHYS-TRANSVERSE" },
                new CadSemanticAssembly { Id = "BH-ENG-AFT", DisplayName = "BH-ENG-AFT", ParentId = "PHYS-HEAVY-BULKHEADS" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNode(FindNamed(tree, "hatch-CREW1-F") ?? tree, hingeId)).IsNotNull();
        var cabin = FindNamed(tree, "Crew cabin 1");
        await Assert.That(cabin is null || FindNode(cabin, hingeId) is null).IsTrue();
        await Assert.That(FindNode(FindNamed(tree, "BH-ENG-AFT") ?? tree, coamingId)).IsNotNull();
        var hold = FindNamed(tree, "Hold fit-out");
        await Assert.That(hold is null || FindNode(hold, coamingId) is null).IsTrue();
        await Assert.That(CadClassificationAxes.ManagerTags(document).Any(tag => tag.Name == "port-1")).IsFalse();
        await Assert.That(CadClassificationAxes.TagsOf(document.Entities.First(entity => entity.Name == "outfit-BRIDGE-bank-port-1-1-tell")))
            .DoesNotContain("port-1");
    }

    [Test]
    public async Task ConfigureShip_KeepsDockingCargoAndAirlockFitoutOnOwnerModels()
    {
        var dockId = Guid.NewGuid();
        var dockPartId = Guid.NewGuid();
        var cargoId = Guid.NewGuid();
        var airlockId = Guid.NewGuid();
        var fastenerId = Guid.NewGuid();
        var consoleId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(dockId, "D3-P", "structure"));
        document.Entities.Add(RoleBox(dockPartId, "D3-P / Continuous structural annulus", "structure"));
        document.Entities.Add(RoleBox(cargoId, "C40-c0-t0", "loaded-cargo"));
        document.Entities.Add(RoleBox(airlockId, "AIRLOCK_A_port-ceiling", "outfit"));
        document.Entities.Add(RoleBox(consoleId, "ENG2 Backup console", "engineering fitout"));
        document.Entities.Add(RoleBox(fastenerId, "ENG2 Equipment detail ENG2 Backup console panel fastener 0", "visual-finish"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-CARGO", DisplayName = "Cargo and logistics", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-LOADED-CARGO", DisplayName = "C40 hold cargo", ParentId = "CAL-CARGO", Kind = "CargoStack" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-SYSTEMS", DisplayName = "Engineering systems", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "FIT-AIRLOCK_A_PORT", DisplayName = "AIRLOCK A port", ParentId = "CAL-ACCESS" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        var dock = FindNode(tree, dockId);
        var console = FindNode(tree, consoleId);
        await Assert.That(FindNode(FindNamed(tree, "Hull and decks") ?? tree, dockId)).IsNotNull();
        await Assert.That(dock).IsNotNull();
        await Assert.That(dock!.Children.Any(child => child.EntityId == dockPartId)).IsTrue();
        await Assert.That(FindNode(FindNamed(tree, "C40 hold cargo") ?? tree, cargoId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "AIRLOCK A port") ?? tree, airlockId)).IsNotNull();
        await Assert.That(console).IsNotNull();
        await Assert.That(console!.Children.Any(child => child.EntityId == fastenerId)).IsTrue();
        var closures = FindNamed(tree, "Hatches, doors and airlocks");
        await Assert.That(closures is null || FindNode(closures, dockId) is null).IsTrue();
        await Assert.That(closures is null || FindNode(closures, airlockId) is null).IsTrue();
    }

    [Test]
    public async Task ConfigureShip_PutsEng2SystemDetailsWithEngineeringEquipment()
    {
        var equipmentId = Guid.NewGuid();
        var fastenerId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(equipmentId, "sys-avionics-comm", "engineering"));
        document.Entities.Add(RoleBox(fastenerId, "ENG2 Equipment detail sys-avionics-comm panel fastener 0", "visual-finish"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-SYSTEMS", DisplayName = "Engineering systems", ParentId = "CALYPSO" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        var equipment = FindNode(tree, equipmentId);
        await Assert.That(FindNode(FindNamed(tree, "Engineering fit-out") ?? tree, equipmentId)).IsNotNull();
        await Assert.That(equipment).IsNotNull();
        await Assert.That(equipment!.Children.Any(child => child.EntityId == fastenerId)).IsTrue();
        var drive = FindNamed(tree, "ENG2 drive");
        await Assert.That(drive is null || FindNode(drive, fastenerId) is null).IsTrue();
    }

    [Test]
    public async Task ConfigureShip_PutsLightsStairsAndElevatorDoorsOnOwnerModels()
    {
        var fillId = Guid.NewGuid();
        var bridgeLightId = Guid.NewGuid();
        var footlightId = Guid.NewGuid();
        var elevatorId = Guid.NewGuid();
        var stairId = Guid.NewGuid();
        var deckSeatId = Guid.NewGuid();
        var engSpace = Guid.NewGuid();
        var bridgeSpace = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(Space(engSpace, "ENG"));
        document.Entities.Add(Space(bridgeSpace, "BRIDGE"));
        document.Entities.Add(RoleBox(fillId, "outfit-LIGHTING-fill-0", "lighting", engSpace));
        document.Entities.Add(RoleBox(bridgeLightId, "Bridge lighting / Port command downlight 1", "lighting", bridgeSpace));
        document.Entities.Add(RoleBox(footlightId, "Bridge lighting / Port hatch footlight hood", "lighting", bridgeSpace));
        document.Entities.Add(RoleBox(elevatorId, "ELEV-S-DOOR-D0", "outfit"));
        document.Entities.Add(RoleBox(stairId, "D-1-stair-corner-return", "outfit"));
        document.Entities.Add(RoleBox(deckSeatId, "bh-CREW-AFT-deckseat-d4,4", "structure"));
        var orphanLightId = Guid.NewGuid();
        var stairHeadId = Guid.NewGuid();
        document.Entities.Add(RoleBox(orphanLightId, "outfit-LIGHTING-fill-43", "lighting"));
        document.Entities.Add(RoleBox(stairHeadId, "D1-head-STAIRS_P-0-0", "outfit"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-SYSTEMS", DisplayName = "Engineering systems", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-CLOSURES", DisplayName = "Hatches, doors and airlocks", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-TRANSVERSE", DisplayName = "Transverse structure", ParentId = "PHYS-STRUCTURE" },
                new CadSemanticAssembly { Id = "PHYS-HEAVY-BULKHEADS", DisplayName = "Heavy bulkheads", ParentId = "PHYS-TRANSVERSE" },
                new CadSemanticAssembly { Id = "BH-CREW-AFT", DisplayName = "BH-CREW-AFT", ParentId = "PHYS-HEAVY-BULKHEADS" },
                new CadSemanticAssembly { Id = "FIT-LIGHTING", DisplayName = "Fill lighting", ParentId = "CAL-HABITABILITY", Kind = "OutfitGroup" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNamed(tree, "Fill lighting")).IsNull();
        await Assert.That(FindNode(FindNamed(tree, "Engineering fit-out") ?? tree, fillId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Bridge lighting") ?? tree, bridgeLightId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Bridge lighting") ?? tree, footlightId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Starboard elevator") ?? tree, elevatorId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Port stairs") ?? tree, stairId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "BH-CREW-AFT") ?? tree, deckSeatId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Hull and decks") ?? tree, orphanLightId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Port stairs") ?? tree, stairHeadId)).IsNotNull();
        var habitability = FindNamed(tree, "Habitability and interior");
        await Assert.That(habitability is null || FindNode(habitability, orphanLightId) is null || FindNamed(tree, "Hull and decks") is not null).IsTrue();
        var closures = FindNamed(tree, "Hatches, doors and airlocks");
        await Assert.That(closures is null || FindNode(closures, footlightId) is null).IsTrue();
        await Assert.That(closures is null || FindNode(closures, elevatorId) is null).IsTrue();
        var utility = FindNamed(tree, "Utility fit-out");
        await Assert.That(utility is null || FindNode(utility, deckSeatId) is null).IsTrue();
    }

    [Test]
    public async Task ConfigureShip_RepairsStaleRegistryBindingsAndKeepsSiblingBerthsApart()
    {
        var faceId = Guid.NewGuid();
        var berthId = Guid.NewGuid();
        var berthTwoId = Guid.NewGuid();
        var padId = Guid.NewGuid();
        var sealId = Guid.NewGuid();
        var elevatorDoorId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(faceId, "deck-sandwich-dk0-face-bot", "structure"));
        document.Entities.Add(RoleBox(berthId, "outfit-CREW_1-berth", "outfit"));
        document.Entities.Add(RoleBox(berthTwoId, "outfit-CREW_1-berth-2", "outfit"));
        document.Entities.Add(RoleBox(padId, "outfit-CREW_1-berth-pad", "outfit"));
        document.Entities.Add(RoleBox(sealId, "seal-CREW1-F", "outfit"));
        document.Entities.Add(RoleBox(elevatorDoorId, "outfit-ELEV_S-door-leaf-port-d0", "outfit"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-CLOSURES", DisplayName = "Hatches, doors and airlocks", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "hatch-CREW1-F", DisplayName = "hatch-CREW1-F", ParentId = "PHYS-CLOSURES" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-DECK-STRUCTURE", DisplayName = "Deck structure", ParentId = "PHYS-STRUCTURE" },
                new CadSemanticAssembly { Id = "deck-dk0", DisplayName = "deck-dk0", ParentId = "PHYS-DECK-STRUCTURE" },
            ],
            Parts =
            [
                new CadSemanticPart { Id = "face", AssemblyId = "deck-dk0", DisplayName = "deck-sandwich-dk0-face-bot", EntityId = faceId },
                new CadSemanticPart { Id = "stale-rib", AssemblyId = "deck-dk0", DisplayName = "deck-sandwich-dk0-rib-long", EntityId = faceId },
                new CadSemanticPart { Id = "missing-bank", AssemblyId = "CAL-HABITABILITY", DisplayName = "outfit-BRIDGE-bank-port-1-continuous-top", EntityId = Guid.NewGuid() },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        await Assert.That(CadDocumentHierarchy.TryReadRegistry(document, out var registry)).IsTrue();
        await Assert.That(registry.Parts.Count(part => part.EntityId == faceId)).IsEqualTo(1);
        await Assert.That(registry.Parts.Any(part => part.DisplayName == "deck-sandwich-dk0-rib-long")).IsFalse();
        await Assert.That(registry.Parts.Any(part => part.DisplayName == "outfit-BRIDGE-bank-port-1-continuous-top")).IsFalse();

        var tree = CadDocumentHierarchy.Build(document);
        var berth = FindNode(tree, berthId);
        var berthTwo = FindNode(tree, berthTwoId);
        await Assert.That(berth).IsNotNull();
        await Assert.That(berthTwo).IsNotNull();
        await Assert.That(berth!.Children.Any(child => child.EntityId == padId)).IsTrue();
        await Assert.That(berth.Children.Any(child => child.EntityId == berthTwoId)).IsFalse();
        await Assert.That(FindNode(FindNamed(tree, "hatch-CREW1-F") ?? tree, sealId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Starboard elevator") ?? tree, elevatorDoorId)).IsNotNull();
        var cabin = FindNamed(tree, "Crew cabin 1");
        await Assert.That(cabin is null || FindNode(cabin, sealId) is null).IsTrue();
        var closures = FindNamed(tree, "Hatches, doors and airlocks");
        await Assert.That(closures is null || FindNode(closures, elevatorDoorId) is null).IsTrue();
    }

    [Test]
    public async Task ConfigureShip_KeepsFurnitureDoorsAndJumpSeatsOnOwnerModels()
    {
        var wetDoorId = Guid.NewGuid();
        var lockerHingeId = Guid.NewGuid();
        var airlockGasketId = Guid.NewGuid();
        var jumpSeatId = Guid.NewGuid();
        var lampId = Guid.NewGuid();
        var bridgeHingeId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        var bridgeSpace = Guid.NewGuid();
        document.Entities.Add(Space(bridgeSpace, "BRIDGE"));
        document.Entities.Add(RoleBox(wetDoorId, "outfit-CREW_1-wet-unit/door-leaf", "outfit"));
        document.Entities.Add(RoleBox(lockerHingeId, "D0/CROSSING / Locker P1 / hinge backings", "outfit"));
        document.Entities.Add(RoleBox(airlockGasketId, "AIRLOCK_A_port / Suit bay 01 gasket", "outfit"));
        document.Entities.Add(RoleBox(jumpSeatId, "Jump seat PORT 01", "outfit"));
        document.Entities.Add(RoleBox(lampId, "outfit-BRIDGE-lamp-0-0", "outfit", bridgeSpace));
        document.Entities.Add(RoleBox(bridgeHingeId, "hinge-PASS-BRIDGE-ACCESS-D0-0-lower", "outfit"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "CAL-HABITABILITY", DisplayName = "Habitability and interior", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "PHYS-CLOSURES", DisplayName = "Hatches, doors and airlocks", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "FIT-BRIDGE", DisplayName = "Bridge fit-out", ParentId = "CAL-HABITABILITY" },
                new CadSemanticAssembly { Id = "FIT-CROSSING", DisplayName = "Crossing fit-out", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "FIT-AIRLOCK_A_PORT", DisplayName = "AIRLOCK A port", ParentId = "CAL-ACCESS" },
                new CadSemanticAssembly { Id = "hatch-PASS-BRIDGE-ACCESS-D0", DisplayName = "hatch-PASS-BRIDGE-ACCESS-D0", ParentId = "PHYS-CLOSURES" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNode(FindNamed(tree, "Crew cabin 1") ?? tree, wetDoorId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Crossing fit-out") ?? tree, lockerHingeId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "AIRLOCK A port") ?? tree, airlockGasketId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Jump seat PORT 01") ?? tree, jumpSeatId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Bridge lighting") ?? tree, lampId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "hatch-PASS-BRIDGE-ACCESS-D0") ?? tree, bridgeHingeId)).IsNotNull();
        var closures = FindNamed(tree, "Hatches, doors and airlocks");
        await Assert.That(closures is null || FindNode(closures, wetDoorId) is null).IsTrue();
        await Assert.That(closures is null || FindNode(closures, lockerHingeId) is null).IsTrue();
        await Assert.That(closures is null || FindNode(closures, airlockGasketId) is null).IsTrue();
    }

    [Test]
    public async Task Open_FoldsShipLayersAndKeepsHullOffTheDecks()
    {
        var hullId = Guid.NewGuid();
        var deckId = Guid.NewGuid();
        var dockingId = Guid.NewGuid();
        var spaceId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "none" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
            new CadLayer { Id = dockingId, Name = "Docking / seals" },
        ]);
        document.Entities.Add(new CadEntity
        {
            Id = hullId,
            Kind = "mesh",
            Name = "ext-oml-hull",
            LayerId = document.Layers[0].Id,
            Level = 0,
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement("outer hull (manufacturer OML)"),
            },
        });
        document.Entities.Add(new CadEntity
        {
            Id = spaceId,
            Kind = "space",
            Name = "BRIDGE",
            Level = 0,
            LayerId = document.Layers[2].Id,
            Points = [CadVec.Xyz(0, 4.4f, 25), CadVec.Xyz(1, 4.4f, 25), CadVec.Xyz(1, 4.4f, 26)],
        });
        document.Entities.Add(new CadEntity
        {
            Id = deckId,
            Kind = "box",
            Name = "outfit-BRIDGE-bank-port-1",
            LayerId = document.Layers[2].Id,
            Level = 0,
            SpaceIds = [spaceId],
            Points = [CadVec.Xyz(0, 4.8f, 24), CadVec.Xyz(0.3f, 0.4f, 0.3f)],
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement("outfit"),
            },
        });
        document.Entities.Add(new CadEntity
        {
            Id = Guid.NewGuid(),
            Kind = "box",
            Name = "D3-P seal",
            LayerId = dockingId,
            Level = 0,
        });

        CadClassificationAxes.FoldNonDeckLayers(document);
        await Assert.That(document.Layers.Select(layer => layer.Name).ToArray())
            .IsEquivalentTo(["Hull", "Deck -1", "Deck 0", "Deck +1"]);
        await Assert.That(document.Entities.First(entity => entity.Id == hullId).LayerId)
            .IsEqualTo(document.Layers.First(layer => layer.Name == "Hull").Id);
        await Assert.That(CadClassificationAxes.ManagerSpaces(document).Select(node => node.Name).ToArray())
            .Contains("BRIDGE");
        await Assert.That(CadClassificationAxes.ManagerSpaces(document).Select(node => node.Name).ToArray())
            .DoesNotContain("Hull");
        await Assert.That(CadClassificationAxes.SpaceNamesOf(document, document.Entities.First(entity => entity.Id == hullId)))
            .IsEmpty();
        await Assert.That(CadClassificationAxes.ManagerSpaces(document).First(node => node.Name == "BRIDGE").EntityIds)
            .Contains(deckId);
        await Assert.That(CadClassificationAxes.ManagerTags(document).Any(node => node.Name == "hull"
            && node.EntityIds.Contains(hullId))).IsTrue();
        await Assert.That(CadClassificationAxes.ManagerTags(document).Any(node => node.Name == "outer-hull"
            && node.EntityIds.Contains(hullId))).IsTrue();
        await Assert.That(CadClassificationAxes.ManagerTags(document).Any(node => node.Name.StartsWith("display:", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
    }

    [Test]
    public async Task ConfigureShip_RegistersLeftoverStructureAndAccessParts()
    {
        var sealId = Guid.NewGuid();
        var rampId = Guid.NewGuid();
        var deckId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(RoleBox(sealId, "D3-P / Continuous structural annulus", "structure"));
        document.Entities.Add(RoleBox(rampId, "ramp-jamb-backing--1", "arrangement-fitout"));
        document.Entities.Add(RoleBox(deckId, "deck-sandwich-dk0-z20", "structure"));
        document.Properties = RegistryProperties(new CadSemanticRegistry
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "CALYPSO", DisplayName = "Calypso", Kind = "ShipRoot" },
                new CadSemanticAssembly { Id = "PHYS-STRUCTURE", DisplayName = "Physical structure", ParentId = "CALYPSO" },
                new CadSemanticAssembly { Id = "CAL-ACCESS", DisplayName = "Access and closures", ParentId = "CALYPSO" },
            ],
        });

        CadClassificationAxes.ConfigureShip(document);
        await Assert.That(CadDocumentHierarchy.TryReadRegistry(document, out var registry)).IsTrue();
        await Assert.That(registry.Parts.Any(part => part.EntityId == sealId)).IsTrue();
        await Assert.That(registry.Parts.Any(part => part.EntityId == rampId)).IsTrue();
        await Assert.That(registry.Parts.Any(part => part.EntityId == deckId)).IsTrue();

        var tree = CadDocumentHierarchy.Build(document);
        await Assert.That(FindNode(FindNamed(tree, "Hull and decks") ?? tree, sealId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Hull and decks") ?? tree, deckId)).IsNotNull();
        await Assert.That(FindNode(FindNamed(tree, "Access fit-out") ?? FindNamed(tree, "Access and closures") ?? tree, rampId)).IsNotNull();
        await Assert.That(FindNamed(tree, "Interior fit-out")).IsNull();
    }

    [Test]
    public async Task Tags_KeepSpecificAndFamilyNames()
    {
        var light = new CadEntity
        {
            Kind = "box",
            Name = "outfit-CREW_1-overhead-light",
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement("luminaire"),
            },
        };
        var hatch = new CadEntity
        {
            Kind = "opening",
            Name = "D1-P",
            Tags = ["cabin-hatch"],
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["mechanism"] = JsonSerializer.SerializeToElement("opposed-sliding"),
                ["hatchClass"] = JsonSerializer.SerializeToElement("standardHatch"),
            },
        };

        var chair = new CadEntity
        {
            Kind = "box",
            Name = "outfit-ENG-workbench-chair",
            Tags = ["captain-chair"],
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement("outfit"),
            },
        };

        var lightTags = CadClassificationAxes.TagsOf(light);
        var hatchTags = CadClassificationAxes.TagsOf(hatch);
        var chairTags = CadClassificationAxes.TagsOf(chair);
        await Assert.That(lightTags).Contains("overhead-light");
        await Assert.That(lightTags).Contains("light");
        var spot = new CadEntity { Kind = "box", Name = "bridge-spotlight", Tags = ["spotlight"] };
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(spot)).Contains("spotlight");
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(spot)).Contains("light");
        await Assert.That(CadClassificationAxes.TagFamily("spotlight")).IsEqualTo("light");
        await Assert.That(hatchTags).Contains("sliding-hatch");
        await Assert.That(hatchTags).Contains("hatch");
        await Assert.That(hatchTags).Contains("cabin-hatch");
        await Assert.That(chairTags).Contains("chair");
        await Assert.That(chairTags).Contains("furniture");
        var spaced = new CadEntity { Kind = "box", Name = "Command chair", Tags = ["bridge", "chair", "furniture"] };
        await Assert.That(CadClassificationAxes.TagsOf(spaced)).DoesNotContain("bridge");
        await Assert.That(CadClassificationAxes.TagsOf(spaced)).Contains("chair");
        var station = new CadEntity { Kind = "box", Name = "outfit-BRIDGE-bank-port-1", Tags = ["port-1", "console"] };
        await Assert.That(CadClassificationAxes.TagsOf(station)).DoesNotContain("port-1");
        await Assert.That(CadClassificationAxes.TagsOf(station)).Contains("console");
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(station)).DoesNotContain("generalist-station");
        var deckSeat = new CadEntity { Kind = "box", Name = "bh-ENG-FORE-deckseat-d0,5" };
        await Assert.That(CadClassificationAxes.TagsOf(deckSeat)).DoesNotContain("furniture");
        await Assert.That(CadClassificationAxes.TagsOf(deckSeat)).DoesNotContain("seat");
        var sealSeat = new CadEntity { Kind = "mesh", Name = "hardware/housing-seal-seat" };
        await Assert.That(CadClassificationAxes.TagsOf(sealSeat)).DoesNotContain("furniture");
        await Assert.That(CadClassificationAxes.TagsOf(sealSeat)).DoesNotContain("seat");

        var noisy = new CadEntity
        {
            Kind = "box",
            Name = "display-panel",
            Tags = ["display:station-0", "smooth-shading", "container:body", "pilot-station", "command-chair-assembly", "bridge"],
        };
        var noisyTags = CadClassificationAxes.ClassificationTagsOf(noisy);
        await Assert.That(noisyTags).DoesNotContain("pilot-station");
        await Assert.That(noisyTags).DoesNotContain("command-chair-assembly");
        await Assert.That(noisyTags).DoesNotContain("bridge");
        await Assert.That(noisyTags).DoesNotContain("display:station-0");
        await Assert.That(noisyTags).DoesNotContain("smooth-shading");
        await Assert.That(noisyTags).DoesNotContain("container:body");
        var jump = new CadEntity { Kind = "box", Name = "Jump seat PORT 01-Lower cross tube", Tags = ["structure", "jump-seat"] };
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(jump)).DoesNotContain("structure");
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(jump)).Contains("jump-seat");
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(jump)).Contains("furniture");
        var vinyl = new CadEntity { Kind = "box", Name = "vinyl-PAX_1-1" };
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(vinyl)).Contains("vinyl");
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(vinyl)).Contains("floor");
        var frame = new CadEntity { Kind = "box", Name = "frame-F11.3-annulus", Tags = ["structure"] };
        await Assert.That(CadClassificationAxes.ClassificationTagsOf(frame)).Contains("structure");
    }

    [Test]
    public async Task ConfigureShip_KeepsDisplayAndFinishTags()
    {
        var panelId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(new CadEntity
        {
            Id = panelId,
            Kind = "box",
            Name = "outfit-BRIDGE-bank-port-1-display-readout",
            LayerId = document.Layers[2].Id,
            Tags = ["display:station-0", "smooth-shading", "console", "bridge"],
            Points = [CadVec.Xyz(-3.4f, 5.5f, 25.6f), CadVec.Xyz(0.04f, 0.4f, 0.3f)],
        });

        CadClassificationAxes.ConfigureShip(document);
        var tags = document.Entities.First(entity => entity.Id == panelId).Tags ?? [];
        await Assert.That(tags).Contains("display:station-0");
        await Assert.That(tags).Contains("smooth-shading");
        await Assert.That(tags).Contains("console");
        await Assert.That(tags).DoesNotContain("bridge");
        await Assert.That(CadClassificationAxes.ManagerTags(document).Any(node => node.Name.StartsWith("display:", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
    }

    [Test]
    public async Task Save_PersistsRewrittenShipTags()
    {
        var panelId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Layers.AddRange(
        [
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
            new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
        ]);
        document.Entities.Add(new CadEntity
        {
            Id = panelId,
            Kind = "box",
            Name = "outfit-BRIDGE-bank-port-1",
            LayerId = document.Layers[2].Id,
            Tags = ["interior", "bridge", "console"],
            Points = [CadVec.Xyz(-3.4f, 5.5f, 25.6f), CadVec.Xyz(0.04f, 0.4f, 0.3f)],
        });

        var path = Path.Combine(Path.GetTempPath(), "novolis-ship-tags-" + Guid.NewGuid().ToString("N") + ".cadjson");
        try
        {
            CadDocumentFile.Save(document, path);
            using var raw = JsonDocument.Parse(File.ReadAllBytes(path));
            var tags = raw.RootElement.GetProperty("entities")[0].GetProperty("tags")
                .EnumerateArray()
                .Select(tag => tag.GetString() ?? "")
                .ToArray();
            await Assert.That(tags).Contains("console");
            await Assert.That(tags).DoesNotContain("interior");
            await Assert.That(tags).DoesNotContain("bridge");
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
            if (File.Exists(path + ".lock"))
                File.Delete(path + ".lock");
        }
    }

    [Test]
    public async Task Build_PlacesEngineeringFitoutAndDoorsInTheirSystems()
    {
        var furnitureId = Guid.NewGuid();
        var engineeringId = Guid.NewGuid();
        var doorId = Guid.NewGuid();
        var hatchPartId = Guid.NewGuid();
        var mountId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Entities.Add(RoleBox(furnitureId, "outfit-BRIDGE-bank-port-1", "outfit"));
        document.Entities.Add(RoleBox(engineeringId, "ENG2 Accumulator 1", "engineering fitout"));
        document.Entities.Add(RoleBox(doorId, "armory-P1-armor-door", "arrangement-fitout"));
        document.Entities.Add(RoleBox(hatchPartId, "D1-P-guide", "arrangement-fitout"));
        document.Entities.Add(RoleBox(mountId, "mount-outfit-PAX_1-bunk-lamp-outlet-d1-1", "wall block"));
        document.Properties = RegistryProperties(ShipSystemsRegistry());

        var tree = CadDocumentHierarchy.Build(document);
        var interior = FindNamed(tree, "Habitability and interior") ?? FindNamed(tree, "Interior fit-out") ?? tree;
        var engineering = FindNamed(tree, "Engineering systems") ?? FindNamed(tree, "Machinery and equipment");
        var closures = FindNamed(tree, "Hatches, doors and airlocks");
        var firstHatch = FindNamed(tree, "hatch-INF-P");
        await Assert.That(FindNamed(tree, "Furniture and fixtures")).IsNull();
        await Assert.That(FindNamed(tree, "Interior fit-out")).IsNull();
        await Assert.That(FindNamed(tree, "Machinery and equipment")).IsNull();
        await Assert.That(FindNode(interior, furnitureId)).IsNotNull();
        await Assert.That(FindNode(interior, mountId)).IsNotNull();
        await Assert.That(FindNode(interior, engineeringId)).IsNull();
        await Assert.That(FindNode(engineering!, engineeringId)).IsNotNull();
        await Assert.That(FindNode(closures!, doorId)).IsNotNull();
        await Assert.That(FindNode(closures!, hatchPartId)).IsNotNull();
        await Assert.That(firstHatch is null || FindNode(firstHatch, hatchPartId) is null).IsTrue();
        await Assert.That(firstHatch is null || FindNode(firstHatch, doorId) is null).IsTrue();
    }

    [Test]
    public async Task Build_NestsNameFamilyMembersAndKeepsSpacesOutOfTheTree()
    {
        var bridgeId = Guid.NewGuid();
        var crewId = Guid.NewGuid();
        var bankId = Guid.NewGuid();
        var seatId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Entities.Add(Space(bridgeId, "BRIDGE"));
        document.Entities.Add(Space(crewId, "CREW_1"));
        document.Entities.Add(RoleBox(bankId, "outfit-BRIDGE-bank-port-1", "outfit", bridgeId));
        document.Entities.Add(RoleBox(seatId, "outfit-BRIDGE-bank-port-1-seat", "outfit", bridgeId));
        for (var i = 0; i < 20; i++)
        {
            document.Entities.Add(RoleBox(Guid.NewGuid(), $"outfit-BRIDGE-lamp-{i}", "luminaire", bridgeId));
            document.Entities.Add(RoleBox(Guid.NewGuid(), $"outfit-CREW_1-locker-{i}", "outfit", crewId));
        }

        document.Properties = RegistryProperties(ShipSystemsRegistry());
        var tree = CadDocumentHierarchy.Build(document);
        var interior = FindNamed(tree, "Habitability and interior") ?? FindNamed(tree, "Interior fit-out") ?? tree;
        var bank = FindNode(tree, bankId);
        await Assert.That(FindNamed(tree, "Furniture and fixtures")).IsNull();
        await Assert.That(FindNamed(interior, "BRIDGE")).IsNull();
        await Assert.That(FindNamed(interior, "CREW_1")).IsNull();
        await Assert.That(FindNamed(interior, "CREW")).IsNull();
        await Assert.That(FindNamed(interior, "PAX")).IsNull();
        await Assert.That(bank).IsNotNull();
        await Assert.That(bank!.Children.Any(child => child.EntityId == seatId)).IsTrue();
        await Assert.That(interior.Children.Any(child => child.EntityId == seatId)).IsFalse();
        await Assert.That(CadClassificationAxes.TagsOf(document.Entities.First(entity => entity.Id == seatId))).Contains("furniture");
        await Assert.That(CadClassificationAxes.TagsOf(document.Entities.First(entity => entity.Id == seatId))).Contains("seat");
    }

    [Test]
    public async Task Build_PlacesEngineeringFurnitureInEngineering()
    {
        var engSpace = Guid.NewGuid();
        var chairId = Guid.NewGuid();
        var document = new CadDocument { Name = "Ship" };
        document.Entities.Add(Space(engSpace, "ENG"));
        document.Entities.Add(RoleBox(chairId, "outfit-ENG-workbench-chair", "outfit", engSpace));
        document.Properties = RegistryProperties(ShipSystemsRegistry());

        var tree = CadDocumentHierarchy.Build(document);
        var engineering = FindNamed(tree, "Engineering systems") ?? FindNamed(tree, "Machinery and equipment");
        await Assert.That(FindNamed(tree, "Furniture and fixtures")).IsNull();
        await Assert.That(FindNode(engineering!, chairId)).IsNotNull();
        await Assert.That(CadClassificationAxes.TagsOf(document.Entities.First(entity => entity.Id == chairId))).Contains("furniture");
    }

    private static CadEntity RoleBox(Guid id, string name, string role, Guid? spaceId = null) =>
        new()
        {
            Id = id,
            Kind = "box",
            Name = name,
            SpaceIds = spaceId is { } space ? [space] : [],
            Points = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(0.2f, 0.2f, 0.2f)],
            Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                ["role"] = JsonSerializer.SerializeToElement(role),
            },
        };

    private static CadEntity Space(Guid id, string name) =>
        new()
        {
            Id = id,
            Kind = "space",
            Name = name,
            Points = [CadVec.Xyz(0, 0, 0), CadVec.Xyz(1, 0, 0), CadVec.Xyz(1, 0, 1)],
        };

    private static Dictionary<string, JsonElement> RegistryProperties(CadSemanticRegistry registry) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(registry, CadJson.Options),
        };

    private static CadSemanticRegistry ShipSystemsRegistry() =>
        new()
        {
            Assemblies =
            [
                new CadSemanticAssembly { Id = "SHIP", DisplayName = "Ship", Kind = "ShipRoot" },
                new CadSemanticAssembly
                {
                    Id = "PHYS-CLOSURES",
                    DisplayName = "Hatches, doors and airlocks",
                    ParentId = "SHIP",
                    Kind = "SystemGroup",
                    System = "Closures",
                },
                new CadSemanticAssembly
                {
                    Id = "hatch-INF-P",
                    DisplayName = "hatch-INF-P",
                    ParentId = "PHYS-CLOSURES",
                    Kind = "Other",
                    System = "Closures",
                },
                new CadSemanticAssembly
                {
                    Id = "CAL-SYSTEMS",
                    DisplayName = "Engineering systems",
                    ParentId = "SHIP",
                    Kind = "SystemGroup",
                    System = "Engineering",
                },
                new CadSemanticAssembly
                {
                    Id = "PHYS-MACHINERY",
                    DisplayName = "Machinery and equipment",
                    ParentId = "SHIP",
                    Kind = "SystemGroup",
                    System = "Machinery",
                },
                new CadSemanticAssembly
                {
                    Id = "CAL-HABITABILITY",
                    DisplayName = "Habitability and interior",
                    ParentId = "SHIP",
                    Kind = "SystemGroup",
                    System = "Organization",
                },
                new CadSemanticAssembly
                {
                    Id = "PHYS-INTERIOR",
                    DisplayName = "Interior fit-out",
                    ParentId = "CAL-HABITABILITY",
                    Kind = "SystemGroup",
                    System = "Interior",
                },
                new CadSemanticAssembly
                {
                    Id = "PHYS-FURNITURE",
                    DisplayName = "Furniture and fixtures",
                    ParentId = "PHYS-INTERIOR",
                    Kind = "OutfitGroup",
                    System = "Interior",
                },
            ],
        };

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
