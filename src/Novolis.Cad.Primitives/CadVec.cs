using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Primitives;

public static class CadVec
{
    public static float[] Xz(float x, float z) => [x, 0f, z];

    public static float[] Xyz(float x, float y, float z) => [x, y, z];

    public static float[] Plan(float x, float z, float elevation) => [x, elevation, z];

    public static float[] From(Vector3 v) => [v.X, v.Y, v.Z];

    public static Vector3 To(float[]? v, Vector3 fallback = default) =>
        v is { Length: >= 3 } ? new Vector3(v[0], v[1], v[2]) : fallback;

    public static Vector3 OnPlane(float x, float z, float elevation) => new(x, elevation, z);

    public const float LevelSpacingMeters = 3.6f;

    /// <summary>True when the document uses stacked walls and spaces.</summary>
    public static bool LooksLikeStackedDocument(CadDocument document) =>
        document.Entities.Count > 0
        && document.Entities.Count(e => e.Kind is "wall" or "space") >= System.Math.Min(8, document.Entities.Count);

    /// <summary>Level index implied by drawing elevation (0, ±3.6, …).</summary>
    public static int LevelFromElevation(float elevation) =>
        (int)MathF.Round(elevation / LevelSpacingMeters);

    /// <summary>
    /// Extra Y applied when a wall, space, or opening is stored on the plan (Y ≈ 0)
    /// and stacked by <see cref="CadEntity.Level"/>. Geometry that already
    /// carries world Y is left in place.
    /// </summary>
    public static float PlanLift(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is not ("wall" or "space" or "opening" or "elevator"))
            return 0f;
        return HasWorldElevation(entity) ? 0f : entity.Level * LevelSpacingMeters;
    }

    /// <summary>Level index, or the elevation band when geometry already has world Y.</summary>
    public static int LevelIndexOf(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "wall" or "space" or "opening" or "elevator" && HasWorldElevation(entity))
            return LevelFromElevation(GeometryElevation(entity));
        return entity.Level;
    }

    /// <summary>Representative elevation (world Y) for level filtering.</summary>
    public static float ElevationOf(CadEntity entity) => entity.Kind.ToLowerInvariant() switch
    {
        "wall" or "space" or "opening" or "elevator" => HasWorldElevation(entity)
            ? GeometryElevation(entity)
            : entity.Level * LevelSpacingMeters,
        "line" => To(entity.A).Y,
        "rect" => To(entity.A).Y,
        "circle" or "arc" => To(entity.Center).Y,
        "spline" when entity.FitPoints is { Count: > 0 } => To(entity.FitPoints[0]).Y,
        "spline" when entity.ControlPoints is { Count: > 0 } => To(entity.ControlPoints[0]).Y,
        "box" when CadBoxGeometry.TryGetBox(entity, out var boxCenter, out _) =>
            IsLevelBandedBox(entity)
                ? entity.Level * LevelSpacingMeters
                : boxCenter.Y,
        "box" or "wedge" or "cylinder" or "cone" or "sphere" => To(entity.Center).Y,
        _ => To(entity.Center).Y,
    };

    public static bool MatchesLevel(CadEntity entity, float elevation, float tolerance)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "wall" or "space" or "opening" or "elevator")
        {
            if (entity.Level == LevelFromElevation(elevation))
                return true;
            if (HasWorldElevation(entity))
                return MathF.Abs(ElevationOf(entity) - elevation) <= System.Math.Max(0.001f, tolerance);
            return false;
        }

        if (kind == "box" && IsLevelBandedBox(entity))
        {
            if (entity.Level == LevelFromElevation(elevation))
                return true;
            if (CadBoxGeometry.TryGetBox(entity, out var boxCenter, out _))
                return MathF.Abs(boxCenter.Y - elevation) <= System.Math.Max(0.001f, tolerance);
            return false;
        }

        return MathF.Abs(ElevationOf(entity) - elevation) <= System.Math.Max(0.001f, tolerance);
    }

    /// <summary>
    /// Stacked volumes stamp points so level 0 is not mistaken for an unset level.
    /// </summary>
    private static bool HasWorldElevation(CadEntity entity) =>
        MathF.Abs(GeometryElevation(entity)) > 0.001f;

    private static float GeometryElevation(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "opening" or "elevator")
        {
            if (entity.Travel is not null)
                return entity.Travel.Position();
            if (entity.Footprint is { Count: > 0 })
                return To(entity.Footprint[0]).Y;
            if (entity.Points is { Count: > 0 })
                return To(entity.Points[0]).Y;
        }

        if (entity.Points is { Count: > 0 })
            return To(entity.Points[0]).Y;
        if (entity.A is { Length: >= 3 })
            return entity.A[1];
        if (entity.Footprint is { Count: > 0 })
            return To(entity.Footprint[0]).Y;
        return 0f;
    }

    public static bool IsLevelBandedBox(CadEntity entity) =>
        entity.Points is { Count: >= 2 }
        || !string.IsNullOrWhiteSpace(entity.OpeningType)
        || (entity.Properties is not null
            && entity.Properties.ContainsKey("levelBanded"));

    public static void Translate(float[]? v, float dx, float dy, float dz)
    {
        if (v is not { Length: >= 3 })
            return;
        v[0] += dx;
        v[1] += dy;
        v[2] += dz;
    }

    public static void TranslateAll(IList<float[]>? points, float dx, float dy, float dz)
    {
        if (points is null)
            return;
        foreach (var p in points)
            Translate(p, dx, dy, dz);
    }

    public static Guid EnsureDefaultLayer(CadDocument doc)
    {
        if (doc.Layers.Count == 0)
        {
            doc.Layers.Add(new CadLayer
            {
                Id = Guid.Parse("a0000000-0000-4000-8000-000000000001"),
                Name = "0",
                Visible = true,
                Color = [0.8f, 0.8f, 0.8f],
            });
        }

        return doc.Layers[0].Id;
    }

    public static CadEntity WithLayer(this CadEntity entity, CadDocument doc)
    {
        entity.LayerId ??= EnsureDefaultLayer(doc);
        return entity;
    }

    public static IEnumerable<Vector3> EnumerateWorldPoints(CadEntity entity) =>
        CadVecWorldPoints.ForKind(entity, entity.Kind.ToLowerInvariant());

    public static void TranslateEntity(CadEntity entity, float dx, float dy, float dz)
    {
        if (entity.SolidKernel != null)
        {
            CadDocumentXform.Apply(entity, new(dx, dy, dz), 0);
            return;
        }
        Translate(entity.A, dx, dy, dz);
        Translate(entity.B, dx, dy, dz);
        Translate(entity.Center, dx, dy, dz);
        Translate(entity.Min, dx, dy, dz);
        Translate(entity.Max, dx, dy, dz);
        Translate(entity.PlanePoint, dx, dy, dz);
        TranslateAll(entity.Points, dx, dy, dz);
        TranslateAll(entity.ControlPoints, dx, dy, dz);
        TranslateAll(entity.FitPoints, dx, dy, dz);
        TranslateAll(entity.Footprint, dx, dy, dz);
        TranslateAll(entity.MeshVertices, dx, dy, dz);
        if (entity.Leaves is not null)
        {
            foreach (var leaf in entity.Leaves)
            {
                Translate(leaf.Hinge, dx, dy, dz);
                Translate(leaf.Latch, dx, dy, dz);
            }
        }

        if (entity.Hooks is not null)
        {
            foreach (var hook in entity.Hooks)
                Translate(hook.Position, dx, dy, dz);
        }
    }
}
