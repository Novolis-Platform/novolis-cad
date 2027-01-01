using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Atlas;

public sealed record CadAtlasJob(
    string Id,
    string Group,
    string Title,
    CadAtlasPart[] Parts,
    float? Floor,
    float? Station,
    string Layout,
    string Note,
    float? CutFloor = null,
    CadAtlasPart[]? SectionParts = null,
    int? Level = null);

public static class CadAtlasResolver
{
    public static IReadOnlyList<CadAtlasJob> Resolve(CadAtlasDocument atlas, CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(document);
        var parts = Collect(atlas, document);
        var jobs = new List<CadAtlasJob>();
        if (atlas.Steps is { Count: > 0 })
        {
            foreach (var step in atlas.Steps)
            {
                if (step.Sheet is { } sheet)
                {
                    if (PropertyPresent(document, sheet.WhenProperty))
                        Add(jobs, ResolveSheet(atlas, document, parts, sheet));
                }
                else if (step.Expand is { } expand)
                    ExpandOne(atlas, document, parts, expand, jobs);
            }
        }
        else
        {
            foreach (var sheet in atlas.Sheets)
            {
                if (!PropertyPresent(document, sheet.WhenProperty))
                    continue;
                Add(jobs, ResolveSheet(atlas, document, parts, sheet));
            }

            foreach (var expand in atlas.Expand ?? [])
                ExpandOne(atlas, document, parts, expand, jobs);
        }

        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            jobs[i] = job with { Id = string.IsNullOrWhiteSpace(job.Id) ? $"{i + 1:000}" : job.Id };
        }

        return jobs;
    }

    static void ExpandOne(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasExpand expand, List<CadAtlasJob> jobs)
    {
        switch (expand.Kind)
        {
            case "selections":
                ExpandSelections(atlas, document, parts, expand, jobs);
                break;
            case "assemblies":
                ExpandAssemblies(document, parts, expand, jobs);
                break;
            case "stations":
                ExpandStations(atlas, document, parts, expand, jobs);
                break;
            case "bands":
                ExpandBands(atlas, parts, expand, jobs);
                break;
            default:
                throw new InvalidDataException("Unknown atlas expand " + expand.Kind);
        }
    }

    static void Add(List<CadAtlasJob> jobs, CadAtlasJob? job)
    {
        if (job is { Parts.Length: > 0 })
            jobs.Add(job);
    }

    static bool PropertyPresent(CadDocument document, string? key) =>
        string.IsNullOrWhiteSpace(key) || document.Properties is not null && document.Properties.ContainsKey(key);

    public static Dictionary<Guid, CadAtlasPart> Collect(CadAtlasDocument atlas, CadDocument document)
    {
        var entities = document.Entities.ToDictionary(e => e.Id);
        var phys = StaticColliders.Build(document);
        var meshes = phys.Meshes.ToDictionary(m => m.Id);
        var items = new Dictionary<Guid, CadAtlasPart>();
        foreach (var collider in phys.Colliders)
        {
            if (collider.EntityId is not { } entityId || !entities.TryGetValue(entityId, out var entity))
                continue;
            if (atlas.OmitProperties is { Count: > 0 } omit && omit.Any(key => CadAtlasGeom.HasProperty(entity, key)))
                continue;
            Vector3[] vertices;
            int[] triangles;
            if (collider.MeshId is { } meshId)
            {
                var mesh = meshes[meshId];
                vertices = mesh.Vertices.Select(CadAtlasGeom.Vec).ToArray();
                triangles = mesh.Indices.ToArray();
            }
            else if (collider.Center is not null && collider.HalfExtents is not null)
            {
                var center = CadAtlasGeom.Vec(collider.Center);
                var half = CadAtlasGeom.Vec(collider.HalfExtents);
                vertices = Enumerable.Range(0, 8).Select(i => center + half * new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)).ToArray();
                triangles = [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5];
            }
            else
            {
                continue;
            }

            if (vertices.Length == 0 || triangles.Length == 0)
                continue;
            items[entity.Id] = new CadAtlasPart
            {
                Entity = entity,
                Vertices = vertices,
                Triangles = triangles,
                Lo = vertices.Aggregate(Vector3.Min),
                Hi = vertices.Aggregate(Vector3.Max),
                Color = ColorOf(atlas, entity),
            };
        }

        foreach (var name in atlas.IncludeMeshes ?? [])
        {
            var entity = document.Entities.SingleOrDefault(e => e.Name == name)
                ?? throw new InvalidDataException("Missing mesh " + name);
            if (items.ContainsKey(entity.Id) || entity.MeshVertices is null || entity.MeshIndices is null)
                continue;
            var vertices = entity.MeshVertices.Select(CadAtlasGeom.Vec).ToArray();
            items[entity.Id] = new CadAtlasPart
            {
                Entity = entity,
                Vertices = vertices,
                Triangles = entity.MeshIndices.ToArray(),
                Lo = vertices.Aggregate(Vector3.Min),
                Hi = vertices.Aggregate(Vector3.Max),
                Color = ColorOf(atlas, entity),
            };
        }

        return items;
    }

    public static int ColorOf(CadAtlasDocument atlas, CadEntity entity)
    {
        var name = entity.Name ?? "";
        var color = atlas.DefaultColor;
        foreach (var rule in atlas.Palette ?? [])
        {
            if (rule.NameEquals is not null && name != rule.NameEquals)
                continue;
            if (rule.NamePrefix is not null && !name.StartsWith(rule.NamePrefix, StringComparison.Ordinal))
                continue;
            if (rule.NameContains is not null && !name.Contains(rule.NameContains, StringComparison.Ordinal))
                continue;
            color = rule.Rgb;
            break;
        }

        if (entity.Properties is not null && entity.Properties.TryGetValue("finishRGB", out var pigment) && pigment.ValueKind == JsonValueKind.Number)
            color = pigment.GetInt32();
        return color;
    }

    static CadAtlasJob? ResolveSheet(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasSheet sheet)
    {
        var selected = Subject(document, parts, sheet).ToArray();
        if (sheet.Include is not null)
            selected = selected.Where(p => CadAtlasGeom.Matches(document, p, sheet.Include)).ToArray();
        if (sheet.Exclude is not null)
            selected = selected.Where(p => !CadAtlasGeom.Matches(document, p, sheet.Exclude)).ToArray();
        if (sheet.OmitProperties is { Count: > 0 } omit && sheet.Module is null && sheet.Passage is null && sheet.Hold is null)
            selected = selected.Where(p => !omit.Any(key => CadAtlasGeom.HasProperty(p.Entity, key))).ToArray();
        var uncropped = selected;
        if (sheet.Module is not null)
            selected = ApplyModule(document, selected, sheet.Module);
        else if (sheet.Passage is not null)
            selected = ApplyPassage(document, sheet.Title, selected, sheet.Passage);
        else if (sheet.Hold is not null)
            selected = ApplyHold(selected, sheet.Hold);
        else if (sheet.Crop is not null || sheet.CropRules is { Count: > 0 })
            selected = ApplyCrop(selected, sheet);
        else if (sheet.OmitProperties is { Count: > 0 } lateOmit)
            selected = selected.Where(p => !lateOmit.Any(key => CadAtlasGeom.HasProperty(p.Entity, key))).ToArray();

        float? floor = sheet.Band?.Floor;
        if (sheet.Band is { } band)
        {
            var axis = CadAtlasGeom.AxisIndex(band.Axis);
            var min = band.Floor ?? band.Min ?? float.NegativeInfinity;
            var max = band.Floor is { } f ? f + band.Height : band.Max ?? float.PositiveInfinity;
            selected = selected.Where(p => CadAtlasGeom.Axis(p.Hi, axis) >= min - 0.01f && CadAtlasGeom.Axis(p.Lo, axis) < max).ToArray();
        }

        if (sheet.Subject == "entities" && sheet.Module is null && sheet.Passage is null && sheet.Hold is null && sheet.Crop is null && sheet.CropRules is not { Count: > 0 })
        {
            var ids = selected.Select(p => p.Entity.Id).ToHashSet();
            selected = parts.Values.Where(p => ids.Contains(p.Entity.Id)).ToArray();
        }

        Require(sheet, selected);
        float? station = sheet.Section?.Station;
        float? cut = null;
        CadAtlasPart[]? sectionParts = null;
        var layout = sheet.Layout;
        if (sheet.Passage is { Side: true })
        {
            layout = "passage";
            var plate = uncropped.FirstOrDefault(p => p.Name.StartsWith(sheet.Passage.SheetNamePrefix, StringComparison.Ordinal)
                && (sheet.Passage.SheetExcludeContains is null || !p.Name.Contains(sheet.Passage.SheetExcludeContains, StringComparison.Ordinal)));
            var croppedPlate = selected.FirstOrDefault(p => p.Name.StartsWith(sheet.Passage.SheetNamePrefix, StringComparison.Ordinal)
                && (sheet.Passage.SheetExcludeContains is null || !p.Name.Contains(sheet.Passage.SheetExcludeContains, StringComparison.Ordinal)));
            cut = croppedPlate?.Hi.Y ?? plate?.Hi.Y;
            sectionParts = uncropped.Select(p => parts[p.Entity.Id]).ToArray();
        }

        var note = sheet.Note ?? "Selected geometry";
        return new CadAtlasJob(sheet.Id ?? "", sheet.Group, sheet.Title, selected.ToArray(), floor, station, layout, note, cut, sectionParts);
    }

    static void Require(CadAtlasSheet sheet, CadAtlasPart[] parts)
    {
        if (sheet.RequireNames is { Count: > 0 } names && names.Any(name => parts.All(p => p.Name != name)))
            throw new InvalidDataException("Incomplete sheet " + sheet.Title);
        if (sheet.RequireCount is null)
            return;
        foreach (var (prefix, count) in sheet.RequireCount)
        {
            if (parts.Count(p => p.Name.StartsWith(prefix, StringComparison.Ordinal)) != count)
                throw new InvalidDataException("Incomplete sheet " + sheet.Title);
        }
    }

    static IEnumerable<CadAtlasPart> Subject(CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasSheet sheet)
    {
        IEnumerable<Guid> ids = sheet.Subject switch
        {
            "all" => parts.Keys,
            "selection" => SelectionIds(document, sheet.Selection ?? sheet.Title),
            "space" => SpaceIds(document, sheet.Space ?? sheet.Title),
            "assembly" => AssemblyIds(document, sheet.Assembly ?? sheet.Title),
            "entities" => NamedIds(document, sheet.Entities ?? []),
            "classification" => parts.Values.Where(p => CadAtlasGeom.Matches(document, p, sheet.Include)).Select(p => p.Entity.Id),
            _ => throw new InvalidDataException("Unknown atlas subject " + sheet.Subject),
        };
        foreach (var id in ids)
        {
            if (parts.TryGetValue(id, out var part))
                yield return part;
        }
    }

    static IEnumerable<Guid> SelectionIds(CadDocument document, string name)
    {
        var selections = CadSelections.Read(document);
        if (!selections.TryGetValue(name, out var ids))
            throw new InvalidDataException("Missing selection " + name);
        return ids;
    }

    static IEnumerable<Guid> SpaceIds(CadDocument document, string name)
    {
        var space = document.Entities.FirstOrDefault(e => e.Kind == "space" && e.Name == name)
            ?? throw new InvalidDataException("Missing space " + name);
        return CadClassification.ContentsOfSpace(document, space);
    }

    static IEnumerable<Guid> AssemblyIds(CadDocument document, string id)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            yield break;
        var assembly = registry.Assemblies.FirstOrDefault(a => a.Id == id);
        if (assembly is null)
            yield break;
        var parts = registry.Parts.ToDictionary(p => p.Id);
        foreach (var member in assembly.MemberPartIds)
        {
            if (parts.TryGetValue(member, out var part) && part.EntityId is { } entityId)
                yield return entityId;
        }
    }

    static IEnumerable<Guid> NamedIds(CadDocument document, IReadOnlyList<string> names)
    {
        foreach (var name in names)
        {
            if (Guid.TryParse(name, out var id))
            {
                yield return id;
                continue;
            }

            var entity = document.Entities.FirstOrDefault(e => e.Name == name);
            if (entity is not null)
                yield return entity.Id;
        }
    }

    static CadAtlasPart[] ApplyCrop(CadAtlasPart[] parts, CadAtlasSheet sheet)
    {
        if (sheet.CropRules is not { Count: > 0 })
            return CropAll(parts, sheet.Crop);
        return parts.Select(part =>
        {
            var rule = sheet.CropRules.FirstOrDefault(r => r.Match is null || CadAtlasGeom.Matches(null!, part, r.Match));
            if (rule is null)
                return part;
            var crop = rule.Crop ?? sheet.Crop;
            if (crop?.Min is null || crop.Max is null)
                return part;
            var lo = CadAtlasGeom.Vec(crop.Min) - CadAtlasGeom.Pad(rule.PadMin);
            var hi = CadAtlasGeom.Vec(crop.Max) + CadAtlasGeom.Pad(rule.PadMax);
            if (rule.MaxX is { } maxX)
                hi.X = maxX;
            if (rule.MinX is { } minX)
                lo.X = minX;
            return CadAtlasGeom.Crop(part, lo, hi);
        }).OfType<CadAtlasPart>().ToArray();
    }

    static CadAtlasPart[] CropAll(CadAtlasPart[] parts, CadAtlasCrop? crop)
    {
        if (crop?.Min is null || crop.Max is null)
            return parts;
        var lo = CadAtlasGeom.Vec(crop.Min) - CadAtlasGeom.Pad(crop.PadMin);
        var hi = CadAtlasGeom.Vec(crop.Max) + CadAtlasGeom.Pad(crop.PadMax);
        return parts.Select(p => CadAtlasGeom.Crop(p, lo, hi)).OfType<CadAtlasPart>().ToArray();
    }

    static CadAtlasPart[] ApplyModule(CadDocument document, CadAtlasPart[] selected, CadAtlasModule module)
    {
        var prefixes = module.LidNamePrefixes ?? [];
        var lid = selected.SingleOrDefault(p => prefixes.Any(p.Name.StartsWith));
        if (lid is null)
            throw new InvalidDataException("Incomplete module selection");
        var lo = lid.Lo - CadAtlasGeom.Pad(module.LidPadMin);
        var hi = lid.Hi + CadAtlasGeom.Pad(module.LidPadMax);
        var door = selected.Single(p => p.Name.EndsWith(module.DoorNameSuffix, StringComparison.Ordinal));
        var openingName = door.Entity.Properties is not null && door.Entity.Properties.TryGetValue(module.OpeningProperty, out var closure)
            ? closure.GetString()
            : null;
        var opening = document.Entities.Single(e => e.Name == openingName);
        Vector3 Position(string key) => CadAtlasGeom.Vec(opening.Properties![key].Deserialize<float[]>()!);
        var pivot = Position("pivot");
        var shut = Position("closedCenter") - pivot;
        var parked = Position("parkedCenter") - pivot;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(Vector3.Cross(parked, shut).Y, Vector3.Dot(parked, shut)));
        CadAtlasPart? Shelter(CadAtlasPart part)
        {
            if (part == door || part.Name.EndsWith(module.RotorNameSuffix, StringComparison.Ordinal))
            {
                var vertices = part.Vertices.Select(q => pivot + Vector3.Transform(q - pivot, turn)).ToArray();
                return part.WithMesh(vertices, part.Triangles);
            }

            if (module.FrameNamePrefix is not null && part.Name.StartsWith(module.FrameNamePrefix, StringComparison.Ordinal))
            {
                var pad = CadAtlasGeom.Pad(module.FramePad);
                return CadAtlasGeom.Crop(part, lo - pad, hi + pad);
            }

            var crop = (module.CropNamePrefix ?? []).Any(part.Name.StartsWith)
                || (module.CropNameContains ?? []).Any(part.Name.Contains);
            return crop ? CadAtlasGeom.Crop(part, lo, hi) : part;
        }

        var result = selected.Select(Shelter).OfType<CadAtlasPart>().ToArray();
        if (module.RequireNameContains is not null && !result.Any(p => p.Name.Contains(module.RequireNameContains, StringComparison.Ordinal)))
            throw new InvalidDataException("Incomplete module selection");
        if (module.RequireNamePrefix is not null && result.Count(p => p.Name.StartsWith(module.RequireNamePrefix, StringComparison.Ordinal)) != module.RequireNamePrefixCount)
            throw new InvalidDataException("Incomplete module selection");
        return result;
    }

    static CadAtlasPart[] ApplyPassage(CadDocument document, string title, CadAtlasPart[] selected, CadAtlasPassage passage)
    {
        var sheet = selected.FirstOrDefault(p => p.Name.StartsWith(passage.SheetNamePrefix, StringComparison.Ordinal)
            && (passage.SheetExcludeContains is null || !p.Name.Contains(passage.SheetExcludeContains, StringComparison.Ordinal)));
        if (sheet is null)
            return selected;
        var lo = sheet.Lo - CadAtlasGeom.Pad(passage.PadMin);
        var hi = sheet.Hi + CadAtlasGeom.Pad(passage.PadMax);
        if (passage.Side)
        {
            if (passage.XMin is { } xMin)
                lo.X = xMin;
            if (passage.XMax is { } xMax)
                hi.X = xMax;
        }

        if (passage.RequireProperty is not null && document.Properties is not null && document.Properties.ContainsKey(passage.RequireProperty)
            && passage.PostNameContains is not null && passage.PostNameSuffix is not null && passage.PostCount > 0)
        {
            var feet = selected.Where(p => p.Name.Contains(passage.PostNameContains, StringComparison.Ordinal) && p.Name.EndsWith(passage.PostNameSuffix, StringComparison.Ordinal)).ToArray();
            if (feet.Length != passage.PostCount || feet.Any(f => !selected.Any(p => p.Name == f.Name[..^passage.PostNameSuffix.Length])))
                throw new InvalidDataException("Incomplete passage posts " + title);
        }

        return selected.Where(p => p.Lo.Y < hi.Y && p.Hi.Y > lo.Y
            && (passage.ExcludeNamePrefix is null || !passage.ExcludeNamePrefix.Any(p.Name.StartsWith))
            && (passage.ExcludeNameContains is null || !passage.ExcludeNameContains.Any(p.Name.Contains))
            && (passage.ExcludeNameSuffix is null || !passage.ExcludeNameSuffix.Any(p.Name.EndsWith)))
            .Select(p =>
            {
                var min = lo;
                var max = hi;
                if (passage.Side && p.Name.Contains("-face-top", StringComparison.Ordinal))
                {
                    if (passage.FaceTopMaxX is { } faceMax)
                        max.X = faceMax;
                    if (passage.FaceTopMinX is { } faceMin)
                        min.X = faceMin;
                }

                return CadAtlasGeom.Crop(p, min, max);
            }).OfType<CadAtlasPart>().ToArray();
    }

    static CadAtlasPart[] ApplyHold(CadAtlasPart[] selected, CadAtlasHold hold)
    {
        var kept = selected.Where(p => (hold.OmitProperties is null || !hold.OmitProperties.Any(key => CadAtlasGeom.HasProperty(p.Entity, key)))
                && (hold.ExcludeNamePrefix is null || !hold.ExcludeNamePrefix.Any(p.Name.StartsWith)))
            .ToArray();
        if (hold.CropNamePrefix is null || hold.Crop?.Min is null || hold.Crop.Max is null)
            return kept;
        var min = CadAtlasGeom.Vec(hold.Crop.Min);
        var max = CadAtlasGeom.Vec(hold.Crop.Max);
        return kept.Select(p => p.Name.StartsWith(hold.CropNamePrefix, StringComparison.Ordinal)
                ? CadAtlasGeom.Crop(p, min, max)
                : p)
            .OfType<CadAtlasPart>()
            .ToArray();
    }

    static void ExpandSelections(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasExpand expand, List<CadAtlasJob> jobs)
    {
        foreach (var (name, _) in CadSelections.Read(document))
        {
            var recipe = (expand.Recipes ?? []).FirstOrDefault(r => RecipeMatches(parts, name, CadSelections.Read(document)[name], r));
            var group = recipe?.Group ?? GroupFor(expand, name);
            var sheet = new CadAtlasSheet
            {
                Group = group,
                Title = name,
                Subject = "selection",
                Selection = name,
                OmitProperties = expand.OmitProperties,
                Layout = recipe?.Layout ?? "standard",
                Module = recipe?.Module,
                Passage = recipe?.Passage,
                Hold = recipe?.Hold,
                Note = recipe?.Module is not null ? "Fixed shelter / shared plates cropped" : recipe?.Passage is not null || recipe?.Hold is not null || group == (expand.DefaultGroup ?? expand.Group) ? expand.DefaultNote ?? "Shared structure / see assembly sheets" : "Selected geometry",
            };
            Add(jobs, ResolveSheet(atlas, document, parts, sheet));
            if (recipe?.Also is { } also && recipe.Module is not null)
            {
                var extra = ResolveSheet(atlas, document, parts, sheet);
                if (extra is null)
                    continue;
                var fittings = extra.Parts.Where(p =>
                    also.Include is null || CadAtlasGeom.Matches(document, p, also.Include)).ToArray();
                var lidPrefixes = recipe.Module.LidNamePrefixes ?? [];
                fittings = fittings.Where(p => !lidPrefixes.Any(p.Name.StartsWith)).ToArray();
                Add(jobs, extra with
                {
                    Group = also.Group,
                    Title = name + " / fittings",
                    Parts = fittings,
                    Note = also.Note ?? "Selected geometry",
                    Layout = also.Layout,
                });
            }
        }
    }

    static bool RecipeMatches(Dictionary<Guid, CadAtlasPart> parts, string name, Guid[] ids, CadAtlasRecipe recipe)
    {
        if (recipe.WhenNameSuffix is { Count: > 0 } && !recipe.WhenNameSuffix.Any(name.EndsWith))
            return false;
        var selected = ids.Where(parts.ContainsKey).Select(id => parts[id]).ToArray();
        if (recipe.WhenHasNamePrefix is { Count: > 0 } && !selected.Any(p => recipe.WhenHasNamePrefix.Any(p.Name.StartsWith)))
            return false;
        if (recipe.WhenHasNameContains is { Count: > 0 } && !selected.Any(p => recipe.WhenHasNameContains.Any(p.Name.Contains)))
            return false;
        if (recipe.Passage is not null)
        {
            var sheet = selected.FirstOrDefault(p => p.Name.StartsWith(recipe.Passage.SheetNamePrefix, StringComparison.Ordinal)
                && (recipe.Passage.SheetExcludeContains is null || !p.Name.Contains(recipe.Passage.SheetExcludeContains, StringComparison.Ordinal)));
            if (sheet is null)
                return false;
        }

        return recipe.WhenNameSuffix is { Count: > 0 } || recipe.WhenHasNamePrefix is { Count: > 0 } || recipe.WhenHasNameContains is { Count: > 0 } || recipe.Hold is not null;
    }

    static string GroupFor(CadAtlasExpand expand, string title)
    {
        foreach (var rule in expand.GroupIfTitleContains ?? [])
        {
            if (title.Contains(rule.Contains, StringComparison.Ordinal))
                return rule.Group;
        }

        return expand.DefaultGroup ?? expand.Group ?? "Sheets";
    }

    static void ExpandAssemblies(CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasExpand expand, List<CadAtlasJob> jobs)
    {
        if (!CadDocumentHierarchy.TryReadRegistry(document, out var registry))
            return;
        var byId = registry.Parts.Where(p => p.EntityId is not null).ToLookup(p => p.Id, p => p.EntityId!.Value);
        foreach (var assembly in registry.Assemblies)
        {
            var selected = assembly.MemberPartIds.SelectMany(id => byId[id]).Where(parts.ContainsKey).Select(id => parts[id]).Distinct().ToArray();
            Add(jobs, new CadAtlasJob("", expand.Group ?? "Assemblies", assembly.Id, selected, null, null, "standard", "Selected geometry"));
        }
    }

    static void ExpandStations(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> parts, CadAtlasExpand expand, List<CadAtlasJob> jobs)
    {
        var values = expand.Values?.ToHashSet(StringComparer.Ordinal) ?? [];
        var property = expand.Property ?? "cadPartKind";
        var axis = CadAtlasGeom.AxisIndex(expand.Axis);
        var origin = expand.OriginM ?? atlas.StationOriginM ?? 0;
        var plates = document.Entities.Where(e => e.Properties is not null
            && e.Properties.TryGetValue(property, out var kind)
            && values.Contains(kind.GetString() ?? "")
            && parts.ContainsKey(e.Id))
            .OrderByDescending(e => CadAtlasGeom.Axis(parts[e.Id].Hi, axis))
            .ToArray();
        var extra = atlas.IncludeMeshes?.ToHashSet(StringComparer.Ordinal) ?? [];
        var all = parts.Values.Where(p => !extra.Contains(p.Name)).ToArray();
        foreach (var entity in plates)
        {
            var part = parts[entity.Id];
            var z = (CadAtlasGeom.Axis(part.Hi, axis) + CadAtlasGeom.Axis(part.Lo, axis)) * 0.5f;
            var selected = all.Where(p => CadAtlasGeom.Axis(p.Lo, axis) < z && CadAtlasGeom.Axis(p.Hi, axis) > z).ToArray();
            var station = origin - z;
            Add(jobs, new CadAtlasJob("", expand.Group ?? "Sections", $"Station {station:F3} m   /   {entity.Name}", selected, null, station, "station", "Station section"));
        }
    }

    static void ExpandBands(CadAtlasDocument atlas, Dictionary<Guid, CadAtlasPart> parts, CadAtlasExpand expand, List<CadAtlasJob> jobs)
    {
        var extra = atlas.IncludeMeshes?.ToHashSet(StringComparer.Ordinal) ?? [];
        var all = parts.Values.Where(p => !extra.Contains(p.Name)).ToArray();
        foreach (var band in expand.Bands ?? [])
        {
            var selected = all.Where(p => p.Hi.Y >= band.Floor - 0.01f && p.Lo.Y < band.Floor + band.Height).ToArray();
            Add(jobs, new CadAtlasJob("", expand.Group ?? "Decks", band.Title, selected, band.Floor, null, "deck", "Unused volume / unspecified utility equipment", Level: band.Level));
        }
    }
}
