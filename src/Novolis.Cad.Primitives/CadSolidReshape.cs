using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>In-place solid edits used by Studio: slope a stepped assembly, turn a box into a column.</summary>
public static class CadSolidReshape
{
    public static Guid Slope(CadDocument document, IReadOnlyList<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(ids);
        var solids = ids
            .Select(id => document.Entities.FirstOrDefault(entity => entity.Id == id))
            .Where(entity => entity is { IsSolid: true })
            .Cast<CadEntity>()
            .ToList();
        if (solids.Count == 0)
            throw new InvalidOperationException("Select one or more solids to slope.");

        if (!TryUnion(solids, out var min, out var max))
            throw new InvalidOperationException("Selected solids have no measurable bounds.");

        var host = solids[0];
        var center = (min + max) * 0.5f;
        if (TryCircularSlope(solids, out var bottomRadius, out var topRadius))
        {
            host.Kind = "cone";
            host.Center = CadVec.Xyz(center.X, center.Y, center.Z);
            host.Radius = bottomRadius;
            host.RadiusTop = topRadius;
            host.Height = MathF.Max(0.02f, max.Y - min.Y);
            host.HalfExtents = null;
            host.Points = null;
        }
        else
        {
            var half = (max - min) * 0.5f;
            host.Kind = "wedge";
            host.Center = CadVec.Xyz(center.X, center.Y, center.Z);
            host.HalfExtents = CadVec.Xyz(MathF.Max(half.X, 0.02f), MathF.Max(half.Y, 0.02f), MathF.Max(half.Z, 0.02f));
            host.Points = null;
            host.Radius = 0f;
            host.RadiusTop = 0f;
            host.Height = 0f;
        }

        var removed = solids.Skip(1).Select(entity => entity.Id).ToHashSet();
        if (removed.Count == 0)
            return host.Id;

        foreach (var entity in document.Entities)
        {
            if (CadEntityOwnership.ParentOf(entity) is { } parent && removed.Contains(parent))
                CadEntityOwnership.SetParent(entity, host.Id);
        }

        document.Entities.RemoveAll(entity => removed.Contains(entity.Id));
        return host.Id;
    }

    public static Guid Column(CadDocument document, Guid id)
    {
        ArgumentNullException.ThrowIfNull(document);
        var entity = document.Entities.FirstOrDefault(candidate => candidate.Id == id)
                     ?? throw new InvalidOperationException("Select a solid to turn into a column.");
        if (!entity.IsSolid)
            throw new InvalidOperationException("Select a solid to turn into a column.");
        if (!TryBounds(entity, out var min, out var max))
            throw new InvalidOperationException("Selected solid has no measurable bounds.");

        var center = (min + max) * 0.5f;
        var radius = MathF.Max(0.02f, MathF.Min(max.X - min.X, max.Z - min.Z) * 0.5f);
        var height = MathF.Max(0.02f, max.Y - min.Y);
        entity.Kind = "cylinder";
        entity.Center = CadVec.Xyz(center.X, center.Y, center.Z);
        entity.Radius = radius;
        entity.RadiusTop = 0f;
        entity.Height = height;
        entity.HalfExtents = null;
        entity.Points = null;
        return entity.Id;
    }

    private static bool TryUnion(IReadOnlyList<CadEntity> solids, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        var any = false;
        foreach (var solid in solids)
        {
            if (!TryBounds(solid, out var lo, out var hi))
                continue;
            if (!any)
            {
                min = lo;
                max = hi;
                any = true;
                continue;
            }

            min = Vector3.Min(min, lo);
            max = Vector3.Max(max, hi);
        }

        return any;
    }

    private static bool TryBounds(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = max = default;
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "box" or "wedge" && CadBoxGeometry.TryGetBox(entity, out var boxCenter, out var half))
        {
            min = boxCenter - half;
            max = boxCenter + half;
            return true;
        }

        if (entity.Center is null)
            return false;

        var center = CadVec.To(entity.Center);
        if (kind is "sphere")
        {
            var radius = new Vector3(entity.Radius);
            min = center - radius;
            max = center + radius;
            return true;
        }

        if (kind is "cylinder" or "cone")
        {
            var halfY = entity.Height * 0.5f;
            var radius = MathF.Max(entity.Radius, entity.RadiusTop);
            min = center - new Vector3(radius, halfY, radius);
            max = center + new Vector3(radius, halfY, radius);
            return true;
        }

        return false;
    }

    private static bool TryCircularSlope(
        IReadOnlyList<CadEntity> solids,
        out float bottomRadius,
        out float topRadius)
    {
        bottomRadius = 0f;
        topRadius = 0f;
        if (solids.Any(solid => !IsCircular(solid)))
            return false;

        var axis = CadVec.To(solids[0].Center!);
        foreach (var solid in solids)
        {
            var center = CadVec.To(solid.Center!);
            var dx = center.X - axis.X;
            var dz = center.Z - axis.Z;
            if ((dx * dx) + (dz * dz) > 0.0025f)
                return false;
            bottomRadius = MathF.Max(bottomRadius, MathF.Max(solid.Radius, solid.RadiusTop));
        }

        var highest = solids
            .OrderByDescending(solid => CadVec.To(solid.Center!).Y + (solid.Height * 0.5f))
            .First();
        topRadius = highest.Kind.Equals("cone", StringComparison.OrdinalIgnoreCase) && highest.RadiusTop > 0f
            ? highest.RadiusTop
            : highest.Radius;
        if (topRadius >= bottomRadius - 1e-4f)
            topRadius = MathF.Max(0.02f, bottomRadius * 0.5f);

        bottomRadius = MathF.Max(0.02f, bottomRadius);
        topRadius = MathF.Min(bottomRadius, MathF.Max(0.02f, topRadius));
        return true;
    }

    private static bool IsCircular(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        return kind is "cylinder" or "cone" && entity.Center is not null && entity.Radius > 0f;
    }
}
