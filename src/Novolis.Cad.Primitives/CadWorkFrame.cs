using System.Numerics;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Working-set isolate and commit. Document space is the parent document frame.
/// Local space rebases the working set so an assembly or named space sits near the origin.
/// </summary>
public static class CadWorkFrame
{
    public const string IdsProperty = "workingSetIds";
    public const string OriginProperty = "workingSetOrigin";
    public const string ModeProperty = "workingSetSpaceMode";
    public const string SpaceProperty = "workingSetSpace";
    public const string LocalMode = "local";
    public const string DocumentMode = "document";

    public static HashSet<Guid> Expand(CadDocument document, IEnumerable<Guid> seeds, bool related)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(seeds);
        var ids = new HashSet<Guid>();
        var index = Index(document);
        foreach (var seed in seeds)
        {
            if (index.ContainsKey(seed))
                AddGraph(document, index[seed], ids, index);
        }

        if (related)
            ExpandRelated(document, ids, index);

        return ids;
    }

    public static CadDocument Isolate(
        CadDocument document,
        IEnumerable<Guid> ids,
        string? label = null,
        bool local = false,
        float[]? origin = null,
        string? spaceName = null,
        bool related = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        var selectedIds = Expand(document, ids, related);
        if (selectedIds.Count == 0)
            throw new InvalidOperationException("No entities matched the working set.");

        var selected = document.Entities.Where(entity => selectedIds.Contains(entity.Id)).ToList();
        var frameOrigin = origin ?? OriginFor(document, selected, spaceName);
        var isolated = new CadDocument
        {
            Format = document.Format,
            SchemaVersion = document.SchemaVersion,
            Name = IsolatedName(document, label ?? spaceName ?? selected[0].Name ?? "selection"),
            Generator = Clone(document.Generator),
            CreatedAt = DateTime.UtcNow.ToString("O"),
            ModifiedAt = DateTime.UtcNow.ToString("O"),
            UnitScaleMeters = document.UnitScaleMeters,
            LinearUnit = document.LinearUnit,
            AngleUnit = document.AngleUnit,
            CoordinateSystem = Clone(document.CoordinateSystem),
            Layers = document.Layers.Select(Clone).ToList(),
            Linetypes = document.Linetypes.Select(Clone).ToList(),
            Shapes = document.Shapes?.Select(Clone).ToList(),
            Camera = Clone(document.Camera),
            Entities = selected.Select(Clone).ToList(),
            Properties = document.Properties is null
                ? new Dictionary<string, JsonElement>(StringComparer.Ordinal)
                : new Dictionary<string, JsonElement>(document.Properties, StringComparer.Ordinal),
        };
        isolated.Properties[IdsProperty] = JsonSerializer.SerializeToElement(selected.Select(entity => entity.Id).ToArray(), CadJson.Options);
        isolated.Properties[OriginProperty] = JsonSerializer.SerializeToElement(frameOrigin, CadJson.Options);
        isolated.Properties[ModeProperty] = JsonSerializer.SerializeToElement(local ? LocalMode : DocumentMode, CadJson.Options);
        if (!string.IsNullOrWhiteSpace(spaceName))
            isolated.Properties[SpaceProperty] = JsonSerializer.SerializeToElement(spaceName, CadJson.Options);

        CadVec.EnsureDefaultLayer(isolated);
        if (local)
            Translate(isolated, Negate(frameOrigin));
        return isolated;
    }

    public static void Commit(CadDocument parent, CadDocument isolated)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(isolated);

        var mapped = IsLocal(isolated) ? ToDocumentClone(isolated) : isolated;
        var original = ReadIds(mapped);
        var existing = parent.Entities.Select(entity => entity.Id).ToHashSet();
        var live = mapped.Entities.Select(entity => entity.Id).ToHashSet();
        if (original.Count == 0)
            throw new InvalidOperationException("Working set does not belong to this parent or its source entities have been removed.");
        foreach (var id in original)
        {
            // Save may already have flushed a deletion into the parent. Missing IDs are
            // allowed only when the working set also dropped them.
            if (!existing.Contains(id) && live.Contains(id))
                throw new InvalidOperationException("Working set does not belong to this parent or its source entities have been removed.");
        }

        var edits = new Dictionary<Guid, CadEntity>();
        foreach (var entity in mapped.Entities)
        {
            if (entity.Id == Guid.Empty || (existing.Contains(entity.Id) && !original.Contains(entity.Id))
                || !edits.TryAdd(entity.Id, Clone(entity)))
                throw new InvalidOperationException($"Invalid or conflicting working-set ID {entity.Id}.");
        }

        var layers = mapped.Layers.Where(layer => parent.Layers.All(parentLayer => parentLayer.Id != layer.Id)).Select(Clone).ToArray();
        var result = new List<CadEntity>();
        foreach (var entity in parent.Entities)
        {
            if (!original.Contains(entity.Id))
                result.Add(entity);
            else if (edits.Remove(entity.Id, out var replacement))
                result.Add(replacement);
        }

        result.AddRange(edits.Values);
        parent.Entities = result;
        parent.Layers.AddRange(layers);
        parent.ModifiedAt = DateTime.UtcNow.ToString("O");
    }

    public static bool IsWorkingSet(CadDocument document) =>
        document.Properties is not null && document.Properties.ContainsKey(IdsProperty);

    public static bool IsLocal(CadDocument document) =>
        string.Equals(ModeOf(document), LocalMode, StringComparison.OrdinalIgnoreCase);

    public static string ModeOf(CadDocument document)
    {
        if (document.Properties is not null
            && document.Properties.TryGetValue(ModeProperty, out var value)
            && value.ValueKind == JsonValueKind.String
            && value.GetString() is { } mode
            && !string.IsNullOrWhiteSpace(mode))
            return mode;
        return DocumentMode;
    }

    public static float[] OriginOf(CadDocument document)
    {
        if (document.Properties is not null
            && document.Properties.TryGetValue(OriginProperty, out var value)
            && value.ValueKind == JsonValueKind.Array)
        {
            var origin = value.EnumerateArray().Select(item => item.GetSingle()).ToArray();
            if (origin.Length >= 3)
                return [origin[0], origin[1], origin[2]];
        }

        return [0f, 0f, 0f];
    }

    public static string? SpaceOf(CadDocument document)
    {
        if (document.Properties is not null
            && document.Properties.TryGetValue(SpaceProperty, out var value)
            && value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }

    /// <summary>
    /// Add the bearing parents the current working set stands on.
    /// Stops at spaces, walls, openings, and large floor plates.
    /// Sibling parts on those supports stay out of the working set.
    /// </summary>
    public static int IncludeSupports(CadDocument parent, CadDocument isolated)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(isolated);
        if (!IsWorkingSet(isolated))
            throw new InvalidOperationException("Include support applies to an isolated working set.");

        var ids = ReadIds(isolated);
        if (ids.Count == 0)
            ids = isolated.Entities.Select(entity => entity.Id).ToHashSet();

        var parentIndex = Index(parent);
        var setSpan = HorizontalSpan(ids.Select(id => parentIndex.TryGetValue(id, out var entity) ? entity : null));
        var added = new List<CadEntity>();
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var id in ids.ToArray())
            {
                if (!parentIndex.TryGetValue(id, out var member))
                    continue;
                var parentId = member.ParentId ?? RelationshipParent(member);
                if (parentId is not { } supportId || ids.Contains(supportId))
                    continue;
                if (!parentIndex.TryGetValue(supportId, out var support))
                    continue;
                if (IsSupportBoundary(support, setSpan))
                    continue;

                ids.Add(supportId);
                added.Add(Clone(support));
                grew = true;
            }
        }

        if (added.Count == 0)
            return 0;

        if (IsLocal(isolated))
        {
            var delta = Negate(OriginOf(isolated));
            foreach (var entity in added)
                CadDocumentXform.Apply(entity, delta, 0f);
        }

        isolated.Entities.AddRange(added);
        isolated.Properties ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        isolated.Properties[IdsProperty] = JsonSerializer.SerializeToElement(ids.ToArray(), CadJson.Options);
        isolated.ModifiedAt = DateTime.UtcNow.ToString("O");
        return added.Count;
    }

    public static void SetMode(CadDocument document, bool local)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!IsWorkingSet(document))
            throw new InvalidOperationException("Local and document space apply to an isolated working set.");

        var origin = OriginOf(document);
        if (local == IsLocal(document))
            return;

        Translate(document, local ? Negate(origin) : CadVec.To(origin));
        document.Properties ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        document.Properties[ModeProperty] = JsonSerializer.SerializeToElement(local ? LocalMode : DocumentMode, CadJson.Options);
        document.ModifiedAt = DateTime.UtcNow.ToString("O");
    }

    public static CadDocument ToDocumentClone(CadDocument isolated)
    {
        var clone = Clone(isolated);
        if (IsLocal(clone))
            SetMode(clone, local: false);
        return clone;
    }

    public static float[] OriginFor(CadDocument document, IReadOnlyList<CadEntity> selected, string? spaceName)
    {
        if (!string.IsNullOrWhiteSpace(spaceName))
        {
            var spaces = CadClassification.SpacesNamed(document, spaceName);
            if (spaces.Count == 1)
                return OriginForSpace(spaces[0]);
        }

        var space = selected.FirstOrDefault(entity =>
            string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase));
        if (space is not null && selected.Count(entity =>
                string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)) == 1
            && selected.All(entity => CadClassification.SpaceMembership(entity).Contains(space.Id)
                || entity.Id == space.Id))
            return OriginForSpace(space);

        var seed = selected.FirstOrDefault(entity => CadClassification.HasTag(entity, "plinth"))
                   ?? selected.FirstOrDefault(entity => !string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                   ?? selected[0];
        if (TryPose(seed, out var pose))
            return pose;

        return Centroid(selected);
    }

    public static float[] OriginForSpace(CadEntity space)
    {
        ArgumentNullException.ThrowIfNull(space);
        var hook = space.Hooks?.FirstOrDefault(item => item.Position is { Length: >= 3 })?.Position;
        var floor = FloorY(space);
        if (hook is { Length: >= 3 })
            return [hook[0], floor ?? hook[1], hook[2]];
        if (TryPose(space, out var pose))
            return [pose[0], floor ?? pose[1], pose[2]];
        return [0f, floor ?? 0f, 0f];
    }

    /// <summary>Finished overhead of a named space, in the space entity's current frame.</summary>
    public static bool TryCeilingY(CadEntity space, out float ceiling)
    {
        ArgumentNullException.ThrowIfNull(space);
        ceiling = 0f;
        float? top = null;
        foreach (var point in CadVec.EnumerateWorldPoints(space))
            top = top is { } current ? MathF.Max(current, point.Y) : point.Y;

        if (top is null && FloorY(space) is { } floor && space.Height is { } height && height > 0f)
            top = floor + height;
        if (top is not { } value)
            return false;
        ceiling = value;
        return true;
    }

    public static bool TryPose(CadEntity entity, out float[] pose)
    {
        pose = [0f, 0f, 0f];
        if (CadBoxGeometry.TryGetBox(entity, out var center, out _))
        {
            pose = CadVec.From(center);
            return true;
        }

        if (entity.Center is { Length: >= 3 })
        {
            pose = [entity.Center[0], entity.Center[1], entity.Center[2]];
            return true;
        }

        if (entity.Points is { Count: > 0 } && entity.Points[0] is { Length: >= 3 } point)
        {
            pose = [point[0], point[1], point[2]];
            return true;
        }

        if (entity.A is { Length: >= 3 })
        {
            pose = [entity.A[0], entity.A[1], entity.A[2]];
            return true;
        }

        if (entity.Footprint is { Count: > 0 })
        {
            var sx = 0f;
            var sy = 0f;
            var sz = 0f;
            var n = 0;
            foreach (var corner in entity.Footprint)
            {
                if (corner is not { Length: >= 3 })
                    continue;
                sx += corner[0];
                sy += corner[1];
                sz += corner[2];
                n++;
            }

            if (n > 0)
            {
                pose = [sx / n, sy / n, sz / n];
                return true;
            }
        }

        return false;
    }

    public static float[] DocumentPose(CadDocument document, float[] localOrDocumentPose)
    {
        if (!IsLocal(document))
            return [localOrDocumentPose[0], localOrDocumentPose[1], localOrDocumentPose[2]];
        var origin = OriginOf(document);
        return
        [
            localOrDocumentPose[0] + origin[0],
            localOrDocumentPose[1] + origin[1],
            localOrDocumentPose[2] + origin[2],
        ];
    }

    public static void Translate(CadDocument document, Vector3 delta)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (delta.LengthSquared() < 1e-16f)
        {
            TranslateCamera(document, delta);
            return;
        }

        foreach (var entity in document.Entities)
            CadDocumentXform.Apply(entity, delta, 0f);
        TranslateCamera(document, delta);
    }

    private static void TranslateCamera(CadDocument document, Vector3 delta)
    {
        if (document.Camera.Target is not { Length: >= 3 } target)
            return;
        document.Camera.Target = [target[0] + delta.X, target[1] + delta.Y, target[2] + delta.Z];
    }

    private static void AddGraph(
        CadDocument document,
        CadEntity seed,
        HashSet<Guid> ids,
        Dictionary<Guid, CadEntity> index)
    {
        var root = seed;
        var consumed = CadConsumedOperands.Collect(document);
        if (consumed.Contains(seed.Id))
        {
            foreach (var candidate in document.Entities)
            {
                if (!CadEntityKinds.IsSolid(candidate) || consumed.Contains(candidate.Id))
                    continue;
                var graph = new HashSet<Guid>();
                CollectOperands(candidate, graph, index);
                if (graph.Contains(seed.Id))
                {
                    root = candidate;
                    break;
                }
            }
        }

        CollectOperands(root, ids, index);
        if (root.SourceId is { } source && index.TryGetValue(source, out var sourceEntity)
            && string.Equals(sourceEntity.Kind, "sketch", StringComparison.OrdinalIgnoreCase))
            ids.Add(source);
    }

    private static void CollectOperands(CadEntity entity, HashSet<Guid> ids, Dictionary<Guid, CadEntity> index)
    {
        if (!ids.Add(entity.Id))
            return;
        foreach (var operand in Operands(entity))
        {
            if (index.TryGetValue(operand, out var child))
                CollectOperands(child, ids, index);
        }
    }

    private static IEnumerable<Guid> Operands(CadEntity entity)
    {
        if ((entity.TargetId ?? entity.LeftId) is { } left)
            yield return left;
        if ((entity.CutterId ?? entity.RightId) is { } right)
            yield return right;
        if (entity.SourceId is { } source)
            yield return source;
    }

    private static void ExpandRelated(CadDocument document, HashSet<Guid> ids, Dictionary<Guid, CadEntity> index)
    {
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var entity in document.Entities)
            {
                if (ids.Contains(entity.Id))
                    continue;
                var parent = entity.ParentId ?? RelationshipParent(entity);
                if (parent is not { } parentId || !ids.Contains(parentId))
                    continue;
                AddGraph(document, entity, ids, index);
                grew = true;
            }
        }
    }

    private static bool IsSupportBoundary(CadEntity entity, float setSpan)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "space" or "wall" or "opening" or "elevator")
            return true;

        var span = HorizontalSpan(entity);
        return span >= 4f && span >= MathF.Max(2.5f * setSpan, setSpan + 1f);
    }

    private static float HorizontalSpan(IEnumerable<CadEntity?> entities)
    {
        var span = 0f;
        foreach (var entity in entities)
        {
            if (entity is null)
                continue;
            span = MathF.Max(span, HorizontalSpan(entity));
        }

        return span;
    }

    private static float HorizontalSpan(CadEntity entity)
    {
        if (CadBoxGeometry.TryGetBox(entity, out _, out var half))
            return 2f * MathF.Max(half.X, half.Z);

        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "cylinder" or "cone" or "sphere" or "circle" && entity.Radius > 0f)
            return 2f * entity.Radius;

        if (entity.Points is { Count: > 0 })
        {
            var minX = float.PositiveInfinity;
            var maxX = float.NegativeInfinity;
            var minZ = float.PositiveInfinity;
            var maxZ = float.NegativeInfinity;
            foreach (var point in entity.Points)
            {
                if (point is not { Length: >= 3 })
                    continue;
                minX = MathF.Min(minX, point[0]);
                maxX = MathF.Max(maxX, point[0]);
                minZ = MathF.Min(minZ, point[2]);
                maxZ = MathF.Max(maxZ, point[2]);
            }

            if (minX < maxX || minZ < maxZ)
                return MathF.Max(maxX - minX, maxZ - minZ);
        }

        return 0f;
    }

    private static Guid? RelationshipParent(CadEntity entity)
    {
        if (entity.Properties is null
            || !entity.Properties.TryGetValue("physicalRelationship", out var relationship)
            || relationship.ValueKind != JsonValueKind.Object
            || !relationship.TryGetProperty("parent", out var parent))
            return null;

        if (parent.ValueKind == JsonValueKind.String && Guid.TryParse(parent.GetString(), out var id))
            return id;
        return null;
    }

    private static HashSet<Guid> ReadIds(CadDocument isolated)
    {
        var ids = new HashSet<Guid>();
        if (isolated.Properties is null
            || !isolated.Properties.TryGetValue(IdsProperty, out var value)
            || value.ValueKind != JsonValueKind.Array)
            return ids;

        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && Guid.TryParse(item.GetString(), out var id))
                ids.Add(id);
        }

        return ids;
    }

    private static Dictionary<Guid, CadEntity> Index(CadDocument document)
    {
        var index = new Dictionary<Guid, CadEntity>(document.Entities.Count);
        foreach (var entity in document.Entities)
            index.TryAdd(entity.Id, entity);
        return index;
    }

    private static float[] Centroid(IReadOnlyList<CadEntity> selected)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        var any = false;
        foreach (var entity in selected)
        {
            if (!TryPose(entity, out var pose))
                continue;
            var point = CadVec.To(pose);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
            any = true;
        }

        if (!any)
            return [0f, 0f, 0f];
        return CadVec.From((min + max) * 0.5f);
    }

    private static float? FloorY(CadEntity space)
    {
        float? floor = null;
        void Consider(float[]? point)
        {
            if (point is not { Length: >= 3 })
                return;
            floor = floor is { } current ? MathF.Min(current, point[1]) : point[1];
        }

        if (space.Points is not null)
        {
            foreach (var point in space.Points)
                Consider(point);
        }

        if (space.Footprint is not null)
        {
            foreach (var point in space.Footprint)
                Consider(point);
        }

        Consider(space.Min);
        return floor;
    }

    private static Vector3 Negate(float[] origin) => new(-origin[0], -origin[1], -origin[2]);

    private static string IsolatedName(CadDocument document, string label) =>
        string.IsNullOrWhiteSpace(document.Name) ? label : document.Name + " / " + label;

    private static T Clone<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, CadJson.Options), CadJson.Options)
        ?? throw new InvalidOperationException("Failed to clone CAD data.");
}
