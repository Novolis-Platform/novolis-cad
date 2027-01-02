using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Ship classification axes: four layers (Hull + three decks), named space
/// volumes, and specific plus family tags. Hull is a layer. A space is a volume.
/// </summary>
public static class CadClassificationAxes
{
    public const string HullLayerName = "Hull";
    public const string DeckMinusOne = "Deck -1";
    public const string DeckZero = "Deck 0";
    public const string DeckPlusOne = "Deck +1";

    public static readonly string[] DeckLayerNames = [DeckMinusOne, DeckZero, DeckPlusOne];

    public static bool HasDeckLayers(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return DeckLayerNames.All(name => CadClassification.FindLayerByName(document, name) is not null);
    }

    public static void ConfigureShip(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!HasDeckLayers(document))
            return;

        FoldNonDeckLayers(document);
        CleanRegistry(document);
        RepairRegistryBindings(document);
        CadClassification.RefreshMembership(document);
        EnsureOwnershipAssemblies(document);
        EnsureProductAssemblies(document);
        RewriteClassificationTags(document);
        CadClassification.RefreshMembership(document);
        WriteInstanceClassification(document);
    }

    public static void RewriteClassificationTags(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        WriteLocalTags(document);
        WriteDefinitionTags(document);
        StripSpaceTags(document);
    }

    public static IReadOnlyList<string> ClassificationTagsOf(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in entity.Tags ?? [])
        {
            if (!IsClassificationTag(tag))
                continue;
            if (string.Equals(tag, "structure", StringComparison.OrdinalIgnoreCase) && !IsStructurePart(entity))
                continue;
            tags.Add(tag);
            AddParentTags(tags, tag);
        }

        var role = RoleOf(entity);
        var kind = entity.Kind.ToLowerInvariant();
        var name = entity.Name ?? "";
        var text = $"{role} {name} {kind} {entity.OpeningType} {entity.LightType} {Property(entity, "mechanism")} {Property(entity, "fitoutFunction")} {Property(entity, "hatchClass")} {Property(entity, "livingFunction")}";
        AddDerivedTags(tags, kind, text);
        return tags.OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void FoldNonDeckLayers(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!HasDeckLayers(document))
            return;

        var hull = EnsureHullLayer(document);
        var keep = document.Layers
            .Where(layer =>
                layer.Id == hull.Id
                || DeckLayerNames.Any(name => string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase)))
            .Select(layer => layer.Id)
            .ToHashSet();

        foreach (var entity in document.Entities)
        {
            if (entity.LayerId is { } layerId && keep.Contains(layerId))
                continue;
            entity.LayerId = hull.Id;
        }

        document.Layers.RemoveAll(layer => !keep.Contains(layer.Id));
        document.Layers.Sort(CompareLayers);
    }

    public static IReadOnlyList<CadHierarchyNode> SpaceGroups(CadDocument document) =>
        ManagerSpaces(document);

    public static IReadOnlyList<CadHierarchyNode> ManagerSpaces(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return CadDocumentHierarchy.Spaces(document);
    }

    public static IReadOnlyList<CadHierarchyNode> ManagerTags(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!HasDeckLayers(document))
            return CadDocumentHierarchy.Tags(document);

        return document.Entities
            .SelectMany(ClassificationTagsOf)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)
            .Select(tag => new CadHierarchyNode
            {
                Id = "tag:" + tag,
                Name = tag,
                Kind = "tag",
                EntityIds = document.Entities.Where(entity => HasSystemTag(entity, tag)).Select(entity => entity.Id).ToList(),
            })
            .Where(node => node.EntityIds.Count > 0)
            .ToArray();
    }

    public static bool HasSystemTag(CadEntity entity, string tag)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return TagsOf(entity).Any(existing => string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase))
            || ClassificationTagsOf(entity).Any(existing => string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<string> TagsOf(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in entity.Tags ?? [])
        {
            if (!IsManagerTag(tag) || IsSpaceAxisTag(tag) || IsInstanceLabelTag(tag))
                continue;
            if (string.Equals(tag, "structure", StringComparison.OrdinalIgnoreCase) && !IsStructurePart(entity))
                continue;
            tags.Add(tag);
            AddParentTags(tags, tag);
        }

        var role = RoleOf(entity);
        var kind = entity.Kind.ToLowerInvariant();
        var name = entity.Name ?? "";
        var text = $"{role} {name} {kind} {entity.OpeningType} {entity.LightType} {Property(entity, "mechanism")} {Property(entity, "fitoutFunction")} {Property(entity, "hatchClass")} {Property(entity, "livingFunction")}";
        AddDerivedTags(tags, kind, text);
        return tags.OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static string SystemTagOf(CadEntity entity) =>
        TagsOf(entity).FirstOrDefault() ?? "";

    public static CadEntity? FindManagedSpace(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var spaces = document.Entities
            .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var unique = spaces.Where(space =>
            string.Equals(UniqueSpaceName(document, space), name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (unique.Length == 1)
            return unique[0];

        var named = CadClassification.SpacesNamed(document, name);
        return named.Count == 1 ? named[0] : null;
    }

    public static IReadOnlyList<string> SpaceNamesOf(CadDocument document, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.SpaceIds is not { Count: > 0 })
            return [];

        return entity.SpaceIds
            .Select(id => document.Entities.FirstOrDefault(candidate => candidate.Id == id))
            .Where(space => space is not null)
            .Select(space => UniqueSpaceName(document, space!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string TagFamily(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return "";
        if (tag.EndsWith("-light", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-lamp", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "spotlight", StringComparison.OrdinalIgnoreCase))
            return "light";
        if (tag.EndsWith("-hatch", StringComparison.OrdinalIgnoreCase))
            return "hatch";
        if (tag.EndsWith("-door", StringComparison.OrdinalIgnoreCase))
            return "door";
        if (tag.EndsWith("-hull", StringComparison.OrdinalIgnoreCase))
            return "hull";
        if (tag is "chair" or "seat" or "bunk" or "locker" or "table"
            || tag.EndsWith("-chair", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-seat", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-bunk", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-locker", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-table", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "captain-chair", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "jump-seat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "wall-seat", StringComparison.OrdinalIgnoreCase))
            return "furniture";
        if (tag is "vinyl" or "carpet" or "grating" or "cargo-plate" or "deck-finish")
            return "floor";
        return tag;
    }

    public static string UniqueSpaceName(CadDocument document, CadEntity space)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(space);
        var name = string.IsNullOrWhiteSpace(space.Name) ? "space" : space.Name;
        var duplicates = document.Entities.Count(entity =>
            string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)
            && string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase));
        return duplicates > 1 ? DeckName(space.Level) + " " + name : name;
    }

    public static string DeckName(int level) =>
        level switch
        {
            -1 => DeckMinusOne,
            1 => DeckPlusOne,
            _ => DeckZero,
        };

    private static void WriteLocalTags(CadDocument document)
    {
        foreach (var entity in document.Entities)
            entity.Tags = EmptyToNull(ShipTagsOf(entity));
    }

    private static void WriteDefinitionTags(CadDocument document)
    {
        if (document.Definitions is not { Count: > 0 })
            return;

        foreach (var definition in document.Definitions)
        {
            if (definition.Entities is not { Count: > 0 })
                continue;
            foreach (var entity in definition.Entities)
                entity.Tags = EmptyToNull(ShipTagsOf(entity));
        }
    }

    private static List<string> ShipTagsOf(CadEntity entity)
    {
        var tags = ClassificationTagsOf(entity).ToList();
        foreach (var tag in entity.Tags ?? [])
        {
            if (IsClassificationTag(tag) || IsManagerTag(tag) || string.IsNullOrWhiteSpace(tag))
                continue;
            if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                tags.Add(tag);
        }

        return tags;
    }

    private static void WriteInstanceClassification(CadDocument document)
    {
        if (document.Instances is not { Count: > 0 })
            return;

        var byId = document.Entities.ToDictionary(entity => entity.Id);
        document.Instances = document.Instances.Select(instance =>
        {
            var members = instance.Members.Values
                .Select(id => byId.GetValueOrDefault(id))
                .Where(entity => entity is not null)
                .Cast<CadEntity>()
                .ToArray();
            var root = instance.RootMember is { } rootKey && instance.Members.TryGetValue(rootKey, out var rootId)
                ? byId.GetValueOrDefault(rootId)
                : members.FirstOrDefault();
            var tags = root is null
                ? StripSpaceTagList(instance.Tags)
                : ClassificationTagsOf(root).ToList();
            return instance with
            {
                LayerId = root?.LayerId ?? instance.LayerId,
                Level = root?.Level ?? instance.Level,
                SpaceIds = root?.SpaceIds is { Count: > 0 } ? [..root.SpaceIds] : instance.SpaceIds,
                Tags = tags is { Count: > 0 } ? tags : StripSpaceTagList(instance.Tags),
            };
        }).ToList();
    }

    private static HashSet<Guid> InstanceMemberIds(CadDocument document) =>
        (document.Instances ?? [])
            .SelectMany(instance => instance.Members.Values)
            .ToHashSet();

    private static void CleanRegistry(CadDocument document)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            return;

        var drop = registry.Assemblies
            .Where(IsAxisAssembly)
            .Select(assembly => assembly.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (drop.Count == 0)
            return;

        string? ParentOf(string id) =>
            registry.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Id, id, StringComparison.OrdinalIgnoreCase))?.ParentId;

        string? SurvivingParent(string? parent)
        {
            var current = parent;
            var guard = 0;
            while (!string.IsNullOrWhiteSpace(current) && drop.Contains(current) && guard++ < 32)
                current = ParentOf(current);
            return current;
        }

        foreach (var assembly in registry.Assemblies)
            assembly.ParentId = SurvivingParent(assembly.ParentId);
        foreach (var part in registry.Parts)
            part.AssemblyId = SurvivingParent(part.AssemblyId) ?? part.AssemblyId;

        registry.Assemblies.RemoveAll(assembly => drop.Contains(assembly.Id));
        registry.Parts.RemoveAll(part => drop.Contains(part.AssemblyId));
        document.Properties ??= new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        document.Properties[CadSemanticRegistry.DocumentPropertyKey] =
            JsonSerializer.SerializeToElement(registry, CadJson.Options);
    }

    private static void RepairRegistryBindings(CadDocument document)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            return;

        var byId = document.Entities.ToDictionary(entity => entity.Id);
        var byName = document.Entities
            .Where(entity => !string.IsNullOrWhiteSpace(entity.Name))
            .GroupBy(entity => entity.Name!, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var part in registry.Parts)
        {
            CadEntity? bound = null;
            if (part.EntityId is { } id)
                byId.TryGetValue(id, out bound);

            if (bound is not null
                && (string.IsNullOrWhiteSpace(part.DisplayName)
                    || string.Equals(bound.Name, part.DisplayName, StringComparison.OrdinalIgnoreCase)))
            {
                part.DisplayName = bound.Name ?? part.DisplayName;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(part.DisplayName)
                && byName.TryGetValue(part.DisplayName, out var named))
            {
                part.EntityId = named.Id;
                part.DisplayName = named.Name ?? part.DisplayName;
                continue;
            }

            part.EntityId = null;
        }

        registry.Parts.RemoveAll(part => part.EntityId is null || !byId.ContainsKey(part.EntityId.Value));

        var kept = new HashSet<Guid>();
        registry.Parts.RemoveAll(part =>
        {
            if (part.EntityId is not { } id || !kept.Add(id))
                return true;
            if (byId.TryGetValue(id, out var entity))
                part.DisplayName = entity.Name ?? part.DisplayName;
            return false;
        });

        document.Properties ??= new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        document.Properties[CadSemanticRegistry.DocumentPropertyKey] =
            JsonSerializer.SerializeToElement(registry, CadJson.Options);
    }

    private static bool IsLayerAssembly(CadSemanticAssembly assembly)
    {
        var name = assembly.DisplayName ?? "";
        var id = assembly.Id ?? "";
        return id.StartsWith("PHYS-", StringComparison.OrdinalIgnoreCase)
            && (string.Equals(name, HullLayerName, StringComparison.OrdinalIgnoreCase)
                || DeckLayerNames.Any(layer => string.Equals(name, layer, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool IsAxisAssembly(CadSemanticAssembly assembly)
    {
        var name = assembly.DisplayName ?? "";
        var id = assembly.Id ?? "";
        return string.Equals(assembly.Kind, "OutfitGroup", StringComparison.OrdinalIgnoreCase)
                && name.Contains("Furniture", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Furniture", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Compartments and spaces", StringComparison.OrdinalIgnoreCase)
            || name.Contains("spaces", StringComparison.OrdinalIgnoreCase)
            || id.StartsWith("REF-SPACES", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "REF-COMPARTMENT-ENVELOPES", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "PHYS-FURNITURE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "FIT-LIGHTING", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Fill lighting", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "PHYS-INTERIOR", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Interior fit-out", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "PHYS-MACHINERY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Machinery and equipment", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Machinery", StringComparison.OrdinalIgnoreCase)
            || IsLayerAssembly(assembly);
    }

    private static CadLayer EnsureHullLayer(CadDocument document)
    {
        var hull = CadClassification.FindLayerByName(document, HullLayerName)
            ?? CadClassification.FindLayerByName(document, "none")
            ?? CadClassification.FindLayerByName(document, "0");
        if (hull is null)
        {
            hull = new CadLayer
            {
                Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"),
                Name = HullLayerName,
                Visible = true,
                Color = [0.42f, 0.48f, 0.55f],
            };
            document.Layers.Insert(0, hull);
            return hull;
        }

        hull.Name = HullLayerName;
        return hull;
    }

    private static int CompareLayers(CadLayer left, CadLayer right) =>
        LayerOrder(left.Name).CompareTo(LayerOrder(right.Name));

    private static int LayerOrder(string? name) =>
        name switch
        {
            HullLayerName => 0,
            DeckMinusOne => 1,
            DeckZero => 2,
            DeckPlusOne => 3,
            _ => 10,
        };

    private static void AddDerivedTags(HashSet<string> tags, string kind, string text)
    {
        if (ContainsAny(text, "outer hull", "oml-hull"))
            Add(tags, "outer-hull", "hull");
        else if (ContainsAny(text, "inner mold", "iml-hull"))
            Add(tags, "inner-hull", "hull");
        else if (ContainsAny(text, "hull"))
            tags.Add("hull");

        if (IsLight(text))
        {
            tags.Add("light");
            if (ContainsAny(text, "overhead", "downlight", "ceiling"))
                tags.Add("overhead-light");
            if (ContainsAny(text, "reading"))
                tags.Add("reading-light");
            if (ContainsAny(text, "brow-light", "brow light"))
                tags.Add("brow-light");
            if (ContainsAny(text, "status-lamp", "status lamp"))
                tags.Add("status-light");
            if (ContainsAny(text, "spotlight", "spot light"))
                tags.Add("spotlight");
        }

        var hatch = kind is "opening" or "airlock" || ContainsAny(text, "hatch");
        var door = ContainsAny(text, "door") && !hatch;
        if (hatch)
        {
            tags.Add("hatch");
            if (ContainsAny(text, "slid"))
                tags.Add("sliding-hatch");
            if (ContainsAny(text, "pressure-hatch", "pressure hatch"))
                tags.Add("pressure-hatch");
            if (ContainsAny(text, "vacuum-hatch", "vacuum hatch"))
                tags.Add("vacuum-hatch");
            if (ContainsAny(text, "cabin-hatch", "cabin hatch"))
                tags.Add("cabin-hatch");
        }
        else if (door)
        {
            tags.Add("door");
            if (ContainsAny(text, "slid"))
                tags.Add("sliding-door");
        }

        if (ContainsAny(text, "cargo", "c40", "freight", "pallet-jack"))
            tags.Add("cargo");
        if (ContainsAny(text, "frame-", "bulkhead", "bh-"))
            tags.Add("structure");
        if (ContainsAny(text, "jump seat", "jump-seat"))
        {
            tags.Add("jump-seat");
            tags.Add("wall-seat");
            tags.Add("seat");
            tags.Add("furniture");
        }
        if (IsFurniture(text))
        {
            tags.Add("furniture");
            if (ContainsAny(text, "chair"))
                tags.Add("chair");
            if (ContainsAny(text, "seat") && !IsMechanicalSeat(text))
                tags.Add("seat");
            if (ContainsAny(text, "bunk", "berth"))
                tags.Add("bunk");
            if (ContainsAny(text, "locker"))
                tags.Add("locker");
            if (ContainsAny(text, "table"))
                tags.Add("table");
        }

        AddFloorTags(tags, text);
    }

    private static void AddFloorTags(HashSet<string> tags, string text)
    {
        if (tags.Contains("furniture") || tags.Contains("jump-seat"))
            return;
        if (ContainsAny(text, "passage-sheet") && ContainsAny(text, "seat"))
            return;
        if (ContainsAny(text, "vinyl-", "coin-dot", "coin vinyl", "med-vinyl"))
            Add(tags, "vinyl", "floor");
        else if (ContainsAny(text, "carpet", "floor-carpet"))
            Add(tags, "carpet", "floor");
        else if (ContainsAny(text, "grating", "eng-floor", "finish-eng-floor"))
            Add(tags, "grating", "floor");
        else if (ContainsAny(text, "cargo-plate", "cargo plate"))
            Add(tags, "cargo-plate", "floor");
        else if (ContainsAny(text, "passage-sheet", "anti-skid", "airlock") && ContainsAny(text, "deck", "passage-sheet", "floor"))
            Add(tags, "deck-finish", "floor");
        else if (ContainsAny(text, "floor"))
            tags.Add("floor");
    }

    private static bool IsStructurePart(CadEntity entity)
    {
        var text = $"{RoleOf(entity)} {entity.Name} {entity.Kind}";
        return ContainsAny(text, "frame-", "bulkhead", "bh-", "deck-sandwich", "stringer", "shell-panel");
    }

    private static bool IsLight(string text) =>
        ContainsAny(text, "light", "lamp", "luminaire", "downlight", "spotlight")
        && !ContainsAny(text, "flight", "highlight");

    private static bool IsFurniture(string text) =>
        (ContainsAny(text, "furniture", "chair", "bunk", "berth", "locker", "table", "cabinet", "bench", "stool", "sofa", "couch", "workbench", "wardrobe")
         || (ContainsAny(text, "seat") && !IsMechanicalSeat(text)))
        && !IsLight(text)
        && !ContainsAny(text, "hatch", "door");

    private static bool IsMechanicalSeat(string text) =>
        ContainsAny(text, "deckseat", "seatToward", "hatch-seat", "seal-seat", "bulkhead-seat", "seat-annulus", "housing-seal-seat");

    public static string? OwnerToken(string? name, IReadOnlyCollection<string> spaceNames)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        if (name.StartsWith("ENG2", StringComparison.OrdinalIgnoreCase))
            return "ENG2";
        if (name.StartsWith("armory-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("armory ", StringComparison.OrdinalIgnoreCase))
            return "ARMORY";
        if (LeftoverOwnerToken(name) is { } leftover)
            return leftover;

        var text = name;
        if (text.StartsWith("mount-outfit-", StringComparison.OrdinalIgnoreCase))
            text = text["mount-outfit-".Length..];
        else if (text.StartsWith("outfit-", StringComparison.OrdinalIgnoreCase))
            text = text["outfit-".Length..];
        else if (text.StartsWith("w-", StringComparison.OrdinalIgnoreCase))
            text = text[2..];

        var matched = MatchSpaceToken(text, spaceNames);
        if (matched is not null)
            return matched;
        if (text.StartsWith("LIGHTING-", StringComparison.OrdinalIgnoreCase)
            || text.Equals("LIGHTING", StringComparison.OrdinalIgnoreCase))
            return "LIGHTING";
        if (text.StartsWith("CREW", StringComparison.OrdinalIgnoreCase)
            && text.Length > 4
            && char.IsDigit(text[4]))
            return "CREW_" + text[4];
        if (text.StartsWith("PAX", StringComparison.OrdinalIgnoreCase)
            && text.Length > 3
            && char.IsDigit(text[3]))
            return "PAX_" + text[3];
        if (text.StartsWith("GALLEY", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("GAL-", StringComparison.OrdinalIgnoreCase))
            return "GALLEY";
        if (text.StartsWith("INFIRMARY", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("INF-", StringComparison.OrdinalIgnoreCase))
            return "INFIRMARY";
        if (text.StartsWith("LOUNGE", StringComparison.OrdinalIgnoreCase))
            return "LOUNGE";
        if (text.StartsWith("CORR_P", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("CORR-P", StringComparison.OrdinalIgnoreCase))
            return "CORR_P";
        if (text.StartsWith("CORR_S", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("CORR-S", StringComparison.OrdinalIgnoreCase))
            return "CORR_S";
        if (text.StartsWith("HOLD", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("hold-", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("cargo-", StringComparison.OrdinalIgnoreCase))
            return "HOLD";
        return null;
    }

    public static string OwnerDisplayName(string token) =>
        token.ToUpperInvariant() switch
        {
            "BRIDGE" => "Bridge fit-out",
            "BRIDGE-LIGHTING" => "Bridge lighting",
            "ARMORY" => "Armory",
            "LIGHTING" => "Fill lighting",
            "PHYS" => "Hull and decks",
            "STRUCTURE" => "Hull and decks",
            "LOUNGE" => "Lounge fit-out",
            "GALLEY" => "Galley fit-out",
            "INFIRMARY" => "Infirmary fit-out",
            "ENG" => "Engineering fit-out",
            "ENG2" => "ENG2 drive",
            "FUEL" => "Fuel fit-out",
            "HOLD" => "Hold fit-out",
            "CORR_P" => "Port corridor fit-out",
            "CORR_S" => "Starboard corridor fit-out",
            "STAIRS_P" => "Port stairs",
            "ELEV_S" => "Starboard elevator",
            "ACCESS" => "Access fit-out",
            "CROSSING" => "Crossing fit-out",
            "STORE_P1" => "Store fit-out",
            "UTILITY_M1" => "Utility fit-out",
            "WC" => "WC fit-out",
            _ when token.StartsWith("CREW_", StringComparison.OrdinalIgnoreCase)
                => "Crew cabin " + token["CREW_".Length..],
            _ when token.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase)
                => "Passenger cabin " + token["PAX_".Length..],
            _ when token.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase)
                => token.Replace('_', ' '),
            _ => token.Replace('_', ' ') + " fit-out",
        };

    public static string OwnerAssemblyId(string token) => "FIT-" + token.ToUpperInvariant();

    private static string? LeftoverOwnerToken(string name)
    {
        if (name.StartsWith("D3", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("deck-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("shell-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("ext-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("int-", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Habitable", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Technical", StringComparison.OrdinalIgnoreCase))
            return "PHYS";
        if (name.StartsWith("ELEV", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("elev-", StringComparison.OrdinalIgnoreCase))
            return "ELEV_S";
        if (name.StartsWith("STAIRS_P", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("STAIR", StringComparison.OrdinalIgnoreCase)
            || name.Contains("stairs-p", StringComparison.OrdinalIgnoreCase)
            || name.Contains("stair-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("STAIRS_P", StringComparison.OrdinalIgnoreCase))
            return "STAIRS_P";
        if (name.Contains("STORE_P1", StringComparison.OrdinalIgnoreCase))
            return "STORE_P1";
        if (name.Contains("hold-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-HOLD", StringComparison.OrdinalIgnoreCase))
            return "HOLD";
        if (name.Contains("-ENG-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("-ENG", StringComparison.OrdinalIgnoreCase) && name.Contains("head-", StringComparison.OrdinalIgnoreCase))
            return "ENG";
        if (name.StartsWith("ramp-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D-1", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D0-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D2-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("L-Airlock", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("coaming-", StringComparison.OrdinalIgnoreCase))
            return "ACCESS";
        if (name.StartsWith("sys-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("service-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("brown-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Pump-", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Fuel volume", StringComparison.OrdinalIgnoreCase))
            return "ENG";
        if (name.StartsWith("UTILITY", StringComparison.OrdinalIgnoreCase))
            return "UTILITY_M1";
        if (name.StartsWith("EXT-CARGO", StringComparison.OrdinalIgnoreCase))
            return "HOLD";
        if (name.StartsWith("Cabin CREW_", StringComparison.OrdinalIgnoreCase) && name.Length >= 12)
            return "CREW_" + name["Cabin CREW_".Length];
        if (name.StartsWith("Cabin PAX_", StringComparison.OrdinalIgnoreCase) && name.Length >= 11)
            return "PAX_" + name["Cabin PAX_".Length];
        if (name.StartsWith("Dressing ", StringComparison.OrdinalIgnoreCase))
            return "LOUNGE";
        if (name.StartsWith("liner-port", StringComparison.OrdinalIgnoreCase))
            return "CORR_P";
        if (name.StartsWith("liner-starboard", StringComparison.OrdinalIgnoreCase))
            return "CORR_S";
        if (name.StartsWith("wc-", StringComparison.OrdinalIgnoreCase))
            return "WC";
        if (name.Contains("CROSSING", StringComparison.OrdinalIgnoreCase))
            return "CROSSING";
        return null;
    }

    private static string? MatchSpaceToken(string text, IReadOnlyCollection<string> spaceNames) =>
        spaceNames
            .Where(space =>
                text.Equals(space, StringComparison.OrdinalIgnoreCase)
                || text.StartsWith(space + "-", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith(space + "_", StringComparison.OrdinalIgnoreCase)
                || text.Contains("-" + space + "-", StringComparison.OrdinalIgnoreCase)
                || text.Contains("-" + space, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(space => space.Length)
            .FirstOrDefault();

    private static string? TokenFromSpaces(CadDocument document, CadEntity entity, IReadOnlyCollection<string> spaceNames)
    {
        if (entity.SpaceIds is not { Count: > 0 })
            return null;
        var space = document.Entities.FirstOrDefault(candidate => candidate.Id == entity.SpaceIds[0]);
        var name = space?.Name;
        return string.IsNullOrWhiteSpace(name) || !spaceNames.Contains(name) ? null : name;
    }

    private static void EnsureOwnershipAssemblies(CadDocument document)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            return;

        var spaceNames = document.Entities
            .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            .Select(entity => entity.Name ?? "")
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var partsByEntity = registry.Parts
            .Where(part => part.EntityId is not null)
            .GroupBy(part => part.EntityId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var entity in document.Entities)
        {
            if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                continue;
            var structure = FindStructureAssembly(registry, entity.Name);
            if (structure is not null)
            {
                AssignPart(registry, partsByEntity, entity, structure);
                continue;
            }

            if (IsLoadedCargo(entity.Name))
            {
                var cargo = registry.Assemblies.FirstOrDefault(assembly =>
                    string.Equals(assembly.Id, "PHYS-LOADED-CARGO", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(assembly.Kind, "CargoStack", StringComparison.OrdinalIgnoreCase)
                    || (assembly.DisplayName ?? "").StartsWith("C40 hold cargo", StringComparison.OrdinalIgnoreCase));
                if (cargo is not null)
                    AssignPart(registry, partsByEntity, entity, cargo);
                continue;
            }

            if (IsElevatorPart(entity.Name))
            {
                AssignPart(registry, partsByEntity, entity, EnsureOwnerAssembly(registry, "ELEV_S"));
                continue;
            }

            if (IsStairPart(entity.Name))
            {
                AssignPart(registry, partsByEntity, entity, EnsureOwnerAssembly(registry, "STAIRS_P"));
                continue;
            }

            if (IsLightPart(entity) || IsFillLight(entity.Name))
            {
                var lightToken = TokenFromSpaces(document, entity, spaceNames)
                    ?? MatchSpaceToken(entity.Name ?? "", spaceNames)
                    ?? "PHYS";
                if (lightToken is "BRIDGE")
                {
                    AssignPart(registry, partsByEntity, entity, EnsureBridgeLighting(registry));
                    continue;
                }

                if (lightToken is not "LIGHTING")
                    AssignPart(registry, partsByEntity, entity, EnsureOwnerAssembly(registry, lightToken));
                continue;
            }

            if (IsClosurePart(entity))
            {
                var closure = FindClosureAssembly(registry, entity.Name)
                    ?? registry.Assemblies.FirstOrDefault(assembly =>
                        string.Equals(assembly.Id, "PHYS-CLOSURES", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(assembly.DisplayName, "Hatches, doors and airlocks", StringComparison.OrdinalIgnoreCase));
                if (closure is not null)
                    AssignPart(registry, partsByEntity, entity, closure);
                continue;
            }

            var token = OwnerToken(entity.Name, spaceNames);
            if (token is "LIGHTING")
                token = TokenFromSpaces(document, entity, spaceNames);
            else if (token is null)
                token = TokenFromSpaces(document, entity, spaceNames);
            if ((entity.Name ?? "").StartsWith("ENG2", StringComparison.OrdinalIgnoreCase)
                && (entity.Name ?? "").Contains("sys-", StringComparison.OrdinalIgnoreCase))
                token = "ENG";
            if (token is null)
                continue;

            var assembly = EnsureOwnerAssembly(registry, token);
            AssignPart(registry, partsByEntity, entity, assembly);
        }

        document.Properties ??= new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        document.Properties[CadSemanticRegistry.DocumentPropertyKey] =
            JsonSerializer.SerializeToElement(registry, CadJson.Options);
    }

    private static void EnsureProductAssemblies(CadDocument document)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            return;

        var partsByEntity = registry.Parts
            .Where(part => part.EntityId is not null)
            .GroupBy(part => part.EntityId!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var entity in document.Entities)
        {
            if (ProductAssembly(entity.Name) is not { } product)
                continue;
            var parent = registry.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Id, product.ParentId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(assembly.DisplayName, product.ParentName, StringComparison.OrdinalIgnoreCase));
            if (parent is null && product.ParentId.StartsWith("FIT-", StringComparison.OrdinalIgnoreCase))
                parent = EnsureOwnerAssembly(registry, product.ParentId["FIT-".Length..]);
            if (parent is null)
                continue;

            var assembly = registry.Assemblies.FirstOrDefault(item =>
                string.Equals(item.Id, product.Id, StringComparison.OrdinalIgnoreCase));
            if (assembly is null)
            {
                assembly = new CadSemanticAssembly
                {
                    Id = product.Id,
                    DisplayName = product.DisplayName,
                    Kind = "OutfitGroup",
                    System = "Ownership",
                    ParentId = parent.Id,
                };
                registry.Assemblies.Add(assembly);
            }

            AssignPart(registry, partsByEntity, entity, assembly);
        }

        document.Properties ??= new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        document.Properties[CadSemanticRegistry.DocumentPropertyKey] =
            JsonSerializer.SerializeToElement(registry, CadJson.Options);
    }

    private static (string Id, string DisplayName, string ParentId, string ParentName)? ProductAssembly(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        if (name.StartsWith("Pilot station", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-PILOT", "Pilot station", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Jump seat PORT 01", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-JUMP-PORT-01", "Jump seat PORT 01", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Jump seat PORT 02", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-JUMP-PORT-02", "Jump seat PORT 02", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Jump seat STBD 01", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-JUMP-STBD-01", "Jump seat STBD 01", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Jump seat STBD 02", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-JUMP-STBD-02", "Jump seat STBD 02", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Command chair", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-COMMAND", "Command chair assembly", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Owner lock", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-OWNER-LOCK", "Owner lock", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("Bridge lighting", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-LIGHTING", "Bridge lighting", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("PORT 01", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bank-port-1", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-PORT-01", "PORT 01", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("PORT 02", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bank-port-2", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-PORT-02", "PORT 02", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("STBD 01", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bank-stbd-1", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-STBD-01", "STBD 01", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("STBD 02", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bank-stbd-2", StringComparison.OrdinalIgnoreCase))
            return ("FIT-BRIDGE-STBD-02", "STBD 02", "FIT-BRIDGE", "Bridge fit-out");
        if (name.StartsWith("ENG2 Ladderway", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-LADDERWAY", "ENG2 ladderway", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Ladder", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-LADDER", "ENG2 ladder", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Wall", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-WALL", "ENG2 wall finish", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Decal", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-DECAL", "ENG2 decals", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Core", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-CORE", "ENG2 core", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Yard", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-YARD", "ENG2 yard", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Stage", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-STAGE", "ENG2 stage", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Watch", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-WATCH", "ENG2 watch", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Service", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-SERVICE", "ENG2 service", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("ENG2 Grating", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ENG2-GRATING", "ENG2 grating", "FIT-ENG2", "ENG2 drive");
        if (name.StartsWith("armory-P1", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ARMORY-P1", "Armory P1", "FIT-ARMORY", "Armory");
        if (name.StartsWith("armory-P2", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ARMORY-P2", "Armory P2", "FIT-ARMORY", "Armory");
        if (name.StartsWith("armory-S1", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ARMORY-S1", "Armory S1", "FIT-ARMORY", "Armory");
        if (name.StartsWith("armory-S2", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ARMORY-S2", "Armory S2", "FIT-ARMORY", "Armory");
        if (name.StartsWith("ramp-", StringComparison.OrdinalIgnoreCase))
            return ("FIT-ACCESS-RAMP", "Aft ramp", "FIT-ACCESS", "Access fit-out");
        return null;
    }

    private static void AssignPart(
        CadSemanticRegistry registry,
        Dictionary<Guid, CadSemanticPart> partsByEntity,
        CadEntity entity,
        CadSemanticAssembly assembly)
    {
        if (partsByEntity.TryGetValue(entity.Id, out var part))
        {
            part.AssemblyId = assembly.Id;
            part.DisplayName = entity.Name ?? part.DisplayName;
            return;
        }

        var created = new CadSemanticPart
        {
            Id = "FITPART-" + entity.Id.ToString("N"),
            AssemblyId = assembly.Id,
            DisplayName = entity.Name ?? entity.Id.ToString("N"),
            EntityId = entity.Id,
            Kind = entity.Kind,
        };
        registry.Parts.Add(created);
        partsByEntity[entity.Id] = created;
    }

    private static CadSemanticAssembly? FindStructureAssembly(CadSemanticRegistry registry, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        CadSemanticAssembly? Find(params string[] keys) =>
            registry.Assemblies.FirstOrDefault(assembly =>
                keys.Any(key =>
                    string.Equals(assembly.Id, key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(assembly.DisplayName, key, StringComparison.OrdinalIgnoreCase)));

        if (name.StartsWith("frame-", StringComparison.OrdinalIgnoreCase))
        {
            var rest = name["frame-".Length..];
            var station = rest.Split('-', 2)[0];
            return Find("FRAME-" + station, "FRAME-" + station.TrimEnd('0').TrimEnd('.'));
        }

        if (name.StartsWith("shell-", StringComparison.OrdinalIgnoreCase))
            return Find("PHYS-HULL-SHELL", "Pressure hull shell", "bay-shell");

        if (name.StartsWith("deck-", StringComparison.OrdinalIgnoreCase))
        {
            if (name.Contains("dkm1", StringComparison.OrdinalIgnoreCase))
                return Find("deck-dkm1");
            if (name.Contains("dk2", StringComparison.OrdinalIgnoreCase))
                return Find("deck-dk2");
            if (name.Contains("dk1", StringComparison.OrdinalIgnoreCase))
                return Find("deck-dk1");
            if (name.Contains("dk0", StringComparison.OrdinalIgnoreCase))
                return Find("deck-dk0");
        }

        if (name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase))
        {
            return registry.Assemblies
                .Where(assembly => (assembly.Id ?? "").StartsWith("BH-", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(assembly => assembly.Id.Length)
                .FirstOrDefault(assembly =>
                    name.StartsWith("bh-" + assembly.Id["BH-".Length..], StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith(assembly.Id, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static CadSemanticAssembly? FindClosureAssembly(CadSemanticRegistry registry, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var hatch = registry.Assemblies
            .Where(assembly => (assembly.Id ?? "").StartsWith("hatch-", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(assembly => assembly.Id.Length)
            .FirstOrDefault(assembly =>
            {
                var token = assembly.Id["hatch-".Length..];
                return token.Length >= 4 && name.Contains(token, StringComparison.OrdinalIgnoreCase);
            });
        if (hatch is not null)
            return hatch;

        foreach (var (token, assemblyId) in AirlockOwners)
        {
            if (!name.Contains(token, StringComparison.OrdinalIgnoreCase))
                continue;
            var airlock = registry.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Id, assemblyId, StringComparison.OrdinalIgnoreCase));
            if (airlock is not null)
                return airlock;
        }

        if (name.Contains("PASS-BRIDGE", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bridge-hatch", StringComparison.OrdinalIgnoreCase)
            || name.Contains("BRIDGE-hatch", StringComparison.OrdinalIgnoreCase))
        {
            return registry.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Id, "hatch-PASS-BRIDGE-ACCESS-D0", StringComparison.OrdinalIgnoreCase));
        }

        if (name.Contains("CROSSING", StringComparison.OrdinalIgnoreCase)
            || name.Contains("PASS-ACCESS-CROSS", StringComparison.OrdinalIgnoreCase)
            || name.Contains("PASS-CROSS", StringComparison.OrdinalIgnoreCase))
        {
            return registry.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.Id, "FIT-CROSSING", StringComparison.OrdinalIgnoreCase)
                || string.Equals(assembly.DisplayName, "Crossing fit-out", StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static readonly (string Token, string AssemblyId)[] AirlockOwners =
    [
        ("AIRLOCK_A_PORT", "FIT-AIRLOCK_A_PORT"),
        ("AIRLOCK A port", "FIT-AIRLOCK_A_PORT"),
        ("AIRLOCK_A_STBD", "FIT-AIRLOCK_A_STBD"),
        ("AIRLOCK A stbd", "FIT-AIRLOCK_A_STBD"),
        ("AIRLOCK_B_PORT", "FIT-AIRLOCK_B_PORT"),
        ("AIRLOCK B port", "FIT-AIRLOCK_B_PORT"),
        ("AIRLOCK_B_STBD", "FIT-AIRLOCK_B_STBD"),
        ("AIRLOCK B stbd", "FIT-AIRLOCK_B_STBD"),
        ("L-Airlock port", "FIT-AIRLOCK_A_PORT"),
        ("L-Airlock stbd", "FIT-AIRLOCK_A_STBD"),
    ];

    private static bool IsClosurePart(CadEntity entity)
    {
        var kind = entity.Kind ?? "";
        var name = entity.Name ?? "";
        if (name.StartsWith("D3-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("D3 ", StringComparison.OrdinalIgnoreCase))
            return false;
        if (IsLightPart(entity) || IsElevatorPart(name) || IsStairPart(name) || IsFurnitureClosure(name))
            return false;
        if (kind is "opening" or "airlock")
            return true;
        if (name.StartsWith("seal-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("hatch", StringComparison.OrdinalIgnoreCase)
            || name.Contains("airlock", StringComparison.OrdinalIgnoreCase)
            || name.Contains("swing-leaf", StringComparison.OrdinalIgnoreCase)
            || name.Contains("pressure-leaf", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("PASS-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("hatch-host-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("hinge-PASS-", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("hinge-hatch-", StringComparison.OrdinalIgnoreCase))
            return true;
        if ((name.Contains("hinge", StringComparison.OrdinalIgnoreCase)
                || name.Contains("gasket", StringComparison.OrdinalIgnoreCase)
                || name.Contains("door", StringComparison.OrdinalIgnoreCase))
            && (name.Contains("hatch", StringComparison.OrdinalIgnoreCase)
                || name.Contains("airlock", StringComparison.OrdinalIgnoreCase)
                || name.Contains("AIRLOCK", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("D0-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("D1-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("D2-", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("D-1", StringComparison.OrdinalIgnoreCase)))
            return true;
        if (name.Length >= 4
            && name[0] is 'D' or 'd'
            && name[1] is '0' or '1' or '2'
            && name[2] == '-'
            && name[3] is 'P' or 'S' or 'p' or 's'
            && (name.Length == 4 || name[4] is '-' or ' '))
            return true;
        if (name.Length < 4 || name[0] is not ('D' or 'd') || name[1] is not ('0' or '1' or '2'))
            return false;
        var dash = name.IndexOf('-');
        return dash > 1
            && dash + 2 < name.Length
            && name[dash + 1] is 'P' or 'S' or 'p' or 's'
            && name[dash + 2] == '-';
    }

    private static CadSemanticAssembly EnsureBridgeLighting(CadSemanticRegistry registry)
    {
        var existing = registry.Assemblies.FirstOrDefault(assembly =>
            string.Equals(assembly.Id, "FIT-BRIDGE-LIGHTING", StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing;

        var bridge = EnsureOwnerAssembly(registry, "BRIDGE");
        var lighting = new CadSemanticAssembly
        {
            Id = "FIT-BRIDGE-LIGHTING",
            DisplayName = "Bridge lighting",
            Kind = "OutfitGroup",
            System = "Ownership",
            ParentId = bridge.Id,
        };
        registry.Assemblies.Add(lighting);
        return lighting;
    }

    private static CadSemanticAssembly EnsureOwnerAssembly(CadSemanticRegistry registry, string token)
    {
        var id = OwnerAssemblyId(token);
        var existing = registry.Assemblies.FirstOrDefault(assembly =>
            string.Equals(assembly.Id, id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing;

        var assembly = new CadSemanticAssembly
        {
            Id = id,
            DisplayName = OwnerDisplayName(token),
            Kind = "OutfitGroup",
            System = "Ownership",
            ParentId = OwnerParentId(registry, token),
        };
        registry.Assemblies.Add(assembly);
        return assembly;
    }

    private static string OwnerParentId(CadSemanticRegistry registry, string token)
    {
        string? Find(params string[] keys) =>
            registry.Assemblies.FirstOrDefault(assembly =>
                keys.Any(key =>
                    string.Equals(assembly.Id, key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(assembly.DisplayName, key, StringComparison.OrdinalIgnoreCase)))?.Id;

        if (token is "PHYS" or "STRUCTURE")
            return Find("PHYS-STRUCTURE", "Physical structure", "CAL-STRUCTURE") ?? "CALYPSO";
        if (token is "ENG" or "ENG2" or "FUEL")
            return Find("CAL-SYSTEMS", "Engineering systems", "PHYS-MACHINERY") ?? "CALYPSO";
        if (token is "HOLD")
            return Find("CAL-CARGO", "Cargo and logistics") ?? "CALYPSO";
        if (token is "ACCESS" or "CROSSING" or "STAIRS_P" or "ELEV_S"
            || token.StartsWith("AIRLOCK_", StringComparison.OrdinalIgnoreCase))
            return Find("CAL-ACCESS", "Access and closures") ?? "CALYPSO";
        return Find("CAL-HABITABILITY", "Habitability and interior") ?? "CALYPSO";
    }

    private static void StripSpaceTags(CadDocument document)
    {
        foreach (var entity in document.Entities)
            entity.Tags = StripSpaceTagList(entity.Tags);
        if (document.Instances is not { Count: > 0 })
            return;
        document.Instances = document.Instances
            .Select(instance => instance with { Tags = StripSpaceTagList(instance.Tags) })
            .ToList();
    }

    private static List<string>? StripSpaceTagList(IEnumerable<string>? tags)
    {
        if (tags is null)
            return null;
        var kept = tags.Where(tag => IsClassificationTag(tag) || (!IsManagerTag(tag) && !string.IsNullOrWhiteSpace(tag)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in kept.ToArray())
            AddParentTags(kept, tag);
        return kept.Count == 0 ? null : kept.OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string>? EmptyToNull(IReadOnlyList<string> tags) =>
        tags.Count == 0 ? null : tags.ToList();

    private static bool IsClassificationTag(string? tag)
    {
        if (!IsManagerTag(tag) || IsSpaceAxisTag(tag) || IsInstanceLabelTag(tag) || string.IsNullOrWhiteSpace(tag))
            return false;
        if (FamilyTags.Contains(tag))
            return true;
        return tag.EndsWith("-light", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-lamp", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-hatch", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-door", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-hull", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-chair", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-seat", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-bunk", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-locker", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-table", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("captain-chair", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("jump-seat", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("wall-seat", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("spotlight", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("vinyl", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("carpet", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("grating", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("cargo-plate", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("deck-finish", StringComparison.OrdinalIgnoreCase);
    }

    private static readonly HashSet<string> FamilyTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "furniture", "light", "hatch", "door", "hull", "cargo", "structure",
        "chair", "seat", "bunk", "locker", "table", "console", "lift", "floor",
    };

    private static bool IsSpaceAxisTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        var value = tag.Replace('-', '_');
        return value.Equals("bridge", StringComparison.OrdinalIgnoreCase)
            || value.Equals("hold", StringComparison.OrdinalIgnoreCase)
            || value.Equals("eng", StringComparison.OrdinalIgnoreCase)
            || value.Equals("fuel", StringComparison.OrdinalIgnoreCase)
            || value.Equals("lounge", StringComparison.OrdinalIgnoreCase)
            || value.Equals("galley", StringComparison.OrdinalIgnoreCase)
            || value.Equals("infirmary", StringComparison.OrdinalIgnoreCase)
            || value.Equals("access", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("crew_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("pax_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("corr_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("airlock_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("stairs_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("elev_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLightPart(CadEntity entity)
    {
        var text = $"{entity.Name} {entity.Kind} {entity.LightType}";
        return IsLight(text);
    }

    private static bool IsFillLight(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.Contains("LIGHTING-fill", StringComparison.OrdinalIgnoreCase);

    private static bool IsFurnitureClosure(string name) =>
        name.Contains("wet-unit", StringComparison.OrdinalIgnoreCase)
        || name.Contains("locker", StringComparison.OrdinalIgnoreCase)
        || name.Contains("mirror-door", StringComparison.OrdinalIgnoreCase)
        || name.Contains("prep-door", StringComparison.OrdinalIgnoreCase)
        || name.Contains("prep-hinge", StringComparison.OrdinalIgnoreCase)
        || name.Contains("serving-door", StringComparison.OrdinalIgnoreCase)
        || name.Contains("serving-hinge", StringComparison.OrdinalIgnoreCase);

    private static bool IsElevatorPart(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && (name.StartsWith("ELEV", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("elev-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ELEV_S", StringComparison.OrdinalIgnoreCase)
            || name.Contains("outfit-ELEV", StringComparison.OrdinalIgnoreCase));

    private static bool IsStairPart(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && (name.StartsWith("STAIRS_P", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("STAIR", StringComparison.OrdinalIgnoreCase)
            || name.Contains("stairs-p", StringComparison.OrdinalIgnoreCase)
            || name.Contains("stair-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("STAIRS_P", StringComparison.OrdinalIgnoreCase));

    private static bool IsLoadedCargo(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && (name.StartsWith("C40", StringComparison.OrdinalIgnoreCase)
            || name.Contains("freight container", StringComparison.OrdinalIgnoreCase)
            || name.Contains("freight-container", StringComparison.OrdinalIgnoreCase));

    private static bool IsInstanceLabelTag(string? tag) =>
        tag is "port-1" or "port-2" or "stbd-1" or "stbd-2";

    private static bool IsManagerTag(string? tag) =>
        !string.IsNullOrWhiteSpace(tag)
        && !tag.StartsWith("display:", StringComparison.OrdinalIgnoreCase)
        && !tag.Contains(':')
        && !string.Equals(tag, "smooth-shading", StringComparison.OrdinalIgnoreCase);

    private static void AddParentTags(HashSet<string> tags, string tag)
    {
        if (tag.EndsWith("-light", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-lamp", StringComparison.OrdinalIgnoreCase)
            || tag.Equals("spotlight", StringComparison.OrdinalIgnoreCase))
            tags.Add("light");
        if (tag.EndsWith("-hatch", StringComparison.OrdinalIgnoreCase))
            tags.Add("hatch");
        if (tag.EndsWith("-door", StringComparison.OrdinalIgnoreCase))
            tags.Add("door");
        if (tag.EndsWith("-hull", StringComparison.OrdinalIgnoreCase))
            tags.Add("hull");
        if (tag.EndsWith("-chair", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-seat", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-bunk", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-locker", StringComparison.OrdinalIgnoreCase)
            || tag.EndsWith("-table", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "chair", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "seat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "bunk", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "locker", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "table", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "captain-chair", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "jump-seat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tag, "wall-seat", StringComparison.OrdinalIgnoreCase))
            tags.Add("furniture");
        if (tag is "vinyl" or "carpet" or "grating" or "cargo-plate" or "deck-finish"
            || string.Equals(tag, "floor", StringComparison.OrdinalIgnoreCase))
            tags.Add("floor");
    }

    private static void Add(HashSet<string> tags, params string[] values)
    {
        foreach (var value in values)
            tags.Add(value);
    }

    private static string Property(CadEntity entity, string key)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue(key, out var value)
            || value.ValueKind != System.Text.Json.JsonValueKind.String)
            return "";
        return value.GetString() ?? "";
    }

    private static string RoleOf(CadEntity entity)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("role", out var role)
            || role.ValueKind != System.Text.Json.JsonValueKind.String)
            return "";
        return role.GetString() ?? "";
    }

    private static bool ContainsAny(string text, params string[] keys) =>
        keys.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase));
}
