using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Membership helpers for the three include/exclude axes beside hierarchy:
/// layer, space, and tag.
/// </summary>
public static class CadClassification
{
    public static bool HasTag(CadEntity entity, string tag)
    {
        if (entity.Tags is null || string.IsNullOrWhiteSpace(tag))
            return false;
        foreach (var existing in entity.Tags)
        {
            if (string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static IReadOnlyList<Guid> SpaceMembership(CadEntity entity)
    {
        var ids = new List<Guid>();
        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            ids.Add(entity.Id);
        if (entity.SpaceIds is null)
            return ids;
        foreach (var id in entity.SpaceIds)
        {
            if (!ids.Contains(id))
                ids.Add(id);
        }

        return ids;
    }

    public static CadLayer? FindLayerByName(CadDocument document, string name) =>
        document.Layers.FirstOrDefault(layer =>
            string.Equals(layer.Name, name, StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<CadEntity> SpacesNamed(CadDocument document, string name) =>
        document.Entities
            .Where(entity =>
                string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase)
                && string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToArray();

    /// <summary>
    /// Recompute cached <see cref="CadEntity.SpaceIds"/> from space volumes.
    /// Whole objects inside a volume belong to that space. Boundary walls and
    /// openings that bound a volume keep those space ids. Large hull plates that
    /// only graze a volume stay out.
    /// </summary>
    public static void RefreshMembership(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var spaces = document.Entities
            .Where(entity => string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        foreach (var space in spaces)
            space.SpaceIds = [space.Id];

        foreach (var entity in document.Entities)
        {
            if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                continue;
            var membership = new List<Guid>();
            foreach (var space in spaces)
            {
                if (CadSpaceVolume.WholeObjectInside(entity, space)
                    || (IsBoundary(entity) && CadSpaceVolume.Overlaps(entity, space) && !IsHullSized(entity, space)))
                    membership.Add(space.Id);
            }

            entity.SpaceIds = membership.Count == 0 ? null : membership;
        }

        AttachOwnedDescendants(document, spaces);
    }

    /// <summary>
    /// Space isolate contents: cached volume members, solids that still sit in the
    /// volume, and ownership descendants that still belong to this space. Large
    /// hull plates that only graze the volume stay out. Bars and hollow rings that
    /// only pass through the volume stay out. Shared bulkheads and deck plates do
    /// not pull neighbouring rooms.
    /// </summary>
    public static HashSet<Guid> ContentsOfSpace(CadDocument document, CadEntity space)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(space);

        var ids = new HashSet<Guid> { space.Id };
        AddTaggedMembers(document, space, ids);
        AddVolumeMembers(document, space, ids);
        AddOwnedDescendants(document, space, ids);
        return ids;
    }

    static void AttachOwnedDescendants(CadDocument document, IReadOnlyList<CadEntity> spaces)
    {
        var byId = document.Entities.ToDictionary(entity => entity.Id);
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var entity in document.Entities)
            {
                if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (CadEntityOwnership.ParentOf(entity) is not { } parentId || !byId.TryGetValue(parentId, out var parent))
                    continue;
                if (parent.SpaceIds is not { Count: > 0 })
                    continue;
                entity.SpaceIds ??= [];
                foreach (var spaceId in parent.SpaceIds)
                {
                    if (entity.SpaceIds.Contains(spaceId))
                        continue;
                    var space = spaces.FirstOrDefault(candidate => candidate.Id == spaceId);
                    if (space is null || !CadSpaceVolume.Overlaps(entity, space))
                        continue;
                    entity.SpaceIds.Add(spaceId);
                    grew = true;
                }

                if (entity.SpaceIds.Count == 0)
                    entity.SpaceIds = null;
            }
        }
    }

    static bool IsBoundary(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "wall" or "opening" or "airlock")
            return true;
        var name = entity.Name ?? "";
        return name.StartsWith("w-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bulkhead", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("bh-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("partition", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsHullSized(CadEntity entity, CadEntity space)
    {
        if (!TryBounds(entity, out var emin, out var emax) || !CadSpaceVolume.TryVolumeBounds(space, out var smin, out var smax))
            return false;
        return (emax - emin).Length() > (smax - smin).Length() * 1.35f;
    }

    static void AddTaggedMembers(CadDocument document, CadEntity space, HashSet<Guid> ids)
    {
        foreach (var entity in document.Entities)
        {
            if (SpaceMembership(entity).Contains(space.Id))
                ids.Add(entity.Id);
        }
    }

    const float VolumeXzMargin = 0.45f;
    const float VolumeYMargin = 0.08f;

    static void AddVolumeMembers(CadDocument document, CadEntity space, HashSet<Guid> ids)
    {
        if (!TryBounds(space, out var min, out var max))
            return;

        var spaceDiag = (max - min).Length();
        foreach (var entity in document.Entities)
        {
            if (!CanJoinVolume(entity, ids, spaceDiag, min, max))
                continue;
            ids.Add(entity.Id);
        }
    }

    static bool CanJoinVolume(
        CadEntity entity,
        HashSet<Guid> ids,
        float spaceDiag,
        Vector3 spaceMin,
        Vector3 spaceMax)
    {
        if (ids.Contains(entity.Id))
            return false;
        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!TryBounds(entity, out var emin, out var emax))
            return false;
        if ((emax - emin).Length() > spaceDiag * 1.35f)
            return false;
        if (IsPassingMember(entity, emin, emax))
            return false;
        if (!OverlapsSpace(emin, emax, spaceMin, spaceMax))
            return false;
        var center = (emin + emax) * 0.5f;
        return center.X >= spaceMin.X - VolumeXzMargin && center.X <= spaceMax.X + VolumeXzMargin
            && center.Y >= spaceMin.Y - VolumeYMargin && center.Y <= spaceMax.Y + VolumeYMargin
            && center.Z >= spaceMin.Z - VolumeXzMargin && center.Z <= spaceMax.Z + VolumeXzMargin;
    }

    static bool OverlapsSpace(Vector3 emin, Vector3 emax, Vector3 spaceMin, Vector3 spaceMax) =>
        emax.X >= spaceMin.X - VolumeXzMargin && emin.X <= spaceMax.X + VolumeXzMargin
        && emax.Y >= spaceMin.Y - VolumeYMargin && emin.Y <= spaceMax.Y + VolumeYMargin
        && emax.Z >= spaceMin.Z - VolumeXzMargin && emin.Z <= spaceMax.Z + VolumeXzMargin;

    static bool IsPassingMember(CadEntity entity, Vector3 min, Vector3 max)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is not ("box" or "mesh"))
            return false;
        var size = max - min;
        var dims = new[] { size.X, size.Y, size.Z };
        Array.Sort(dims);
        if (dims[0] < 0.22f && dims[1] < 0.40f && dims[2] > 0.9f)
            return true;
        return kind == "mesh" && dims[0] < 0.28f && MeshFill(entity) is { } fill && fill < 0.28f;
    }

    static float? MeshFill(CadEntity entity)
    {
        if (entity.MeshVertices is not { Count: > 0 } vertices
            || entity.MeshIndices is not { Count: >= 3 } indices)
            return null;
        if (!TryBounds(entity, out var min, out var max))
            return null;
        var size = max - min;
        var aabb = MathF.Max(1e-9f, size.X * size.Y * size.Z);
        return MathF.Abs(MeshVolume(vertices, indices)) / aabb;
    }

    static float MeshVolume(List<float[]> vertices, List<int> indices)
    {
        double volume = 0;
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            var a = Point(vertices, indices[i]);
            var b = Point(vertices, indices[i + 1]);
            var c = Point(vertices, indices[i + 2]);
            volume += Vector3.Dot(a, Vector3.Cross(b, c));
        }

        return (float)volume / 6f;
    }

    static Vector3 Point(List<float[]> vertices, int index)
    {
        if (index < 0 || index >= vertices.Count || vertices[index] is not { Length: >= 3 } point)
            return Vector3.Zero;
        return new Vector3(point[0], point[1], point[2]);
    }

    static void AddOwnedDescendants(CadDocument document, CadEntity space, HashSet<Guid> ids)
    {
        var hasBounds = TryBounds(space, out var spaceMin, out var spaceMax);
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var entity in document.Entities)
            {
                if (ids.Contains(entity.Id))
                    continue;
                if (CadEntityOwnership.ParentOf(entity) is not { } parent || !ids.Contains(parent))
                    continue;
                if (!CanJoinOwnedDescendant(entity, space, hasBounds, spaceMin, spaceMax))
                    continue;
                ids.Add(entity.Id);
                grew = true;
            }
        }
    }

    static bool CanJoinOwnedDescendant(
        CadEntity entity,
        CadEntity space,
        bool hasBounds,
        Vector3 spaceMin,
        Vector3 spaceMax)
    {
        if (string.Equals(entity.Kind, "space", StringComparison.OrdinalIgnoreCase))
            return false;

        var membership = SpaceMembership(entity);
        if (membership.Count > 0)
            return membership.Contains(space.Id);

        if (!hasBounds)
            return true;
        if (!TryBounds(entity, out var emin, out var emax))
            return false;
        return OverlapsSpace(emin, emax, spaceMin, spaceMax);
    }

    internal static bool TryBounds(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        var points = CadVec.EnumerateWorldPoints(entity).ToArray();
        if (points.Length == 0)
            return false;
        min = points[0];
        max = points[0];
        foreach (var point in points)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        return true;
    }
}
