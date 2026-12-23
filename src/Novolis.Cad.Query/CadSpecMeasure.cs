using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>AABB measurement for cadspec checks. Mesh leftover <c>points</c> are ignored.</summary>
internal static class CadSpecMeasure
{
    public static bool TryGet(CadDocument document, CadEntity entity, out CadQueryBounds bounds)
    {
        bounds = default;
        var box = Box.Empty;
        var kind = entity.Kind.ToLowerInvariant();

        if (entity.MeshVertices is { Count: > 0 })
        {
            foreach (var vertex in entity.MeshVertices)
                box = box.Include(CadVec.To(vertex));
        }

        if (entity.Footprint is { Count: > 0 })
        {
            var lift = CadVec.PlanLift(entity);
            foreach (var point in entity.Footprint)
                box = box.Include(Lift(CadVec.To(point), lift));
        }

        if (kind is "box" or "wedge" && CadShipGeometry.TryGetBox(entity, out var center, out var half))
            box = box.Union(Aabb(center, Abs(half)));
        else if (kind is "sphere" && entity.Center is not null)
        {
            var c = CadVec.To(entity.Center);
            var r = entity.Radius;
            box = box.Union(Aabb(c, new Vector3(r)));
        }
        else if (kind is "cylinder" or "cone" && entity.Center is not null)
        {
            var c = CadVec.To(entity.Center);
            box = box.Union(Aabb(c, new Vector3(entity.Radius, entity.Height * 0.5f, entity.Radius)));
        }
        else if (kind is "wall" or "reference")
            box = box.Union(Wall(entity));
        else if (kind == "space")
            box = box.Union(Space(entity));
        else if (kind is not ("box" or "mesh") && entity.Points is { Count: > 0 } && entity.MeshVertices is not { Count: > 0 })
        {
            foreach (var point in entity.Points)
                box = box.Include(CadVec.To(point));
        }

        if (!box.HasValue && CadSolidBounds.TryGet(document, entity, out var min, out var max))
            box = new Box(min, max, true);

        if (!box.HasValue)
            return false;
        bounds = new CadQueryBounds(box.Min, box.Max);
        return true;
    }

    public static bool TryGetAll(CadDocument document, out CadQueryBounds bounds)
    {
        bounds = default;
        var box = Box.Empty;
        foreach (var entity in document.Entities)
        {
            if (TryGet(document, entity, out var measured))
                box = box.Union(new Box(measured.Min, measured.Max, true));
        }

        if (!box.HasValue)
            return false;
        bounds = new CadQueryBounds(box.Min, box.Max);
        return true;
    }

    static Box Wall(CadEntity entity)
    {
        var points = WallPoints(entity);
        var box = Box.Empty;
        var t = entity.Thickness > 0 ? entity.Thickness * 0.5f : 0f;
        var height = MathF.Max(0f, entity.Height);
        var lift = CadVec.PlanLift(entity);
        foreach (var point in points)
        {
            var p = Lift(point, lift);
            box = box.Include(new Vector3(p.X - t, p.Y, p.Z - t));
            box = box.Include(new Vector3(p.X + t, p.Y + height, p.Z + t));
        }

        return box;
    }

    static Box Space(CadEntity entity)
    {
        var box = Box.Empty;
        if (entity.Points is null)
            return box;
        var height = MathF.Max(0f, entity.Height);
        var lift = CadVec.PlanLift(entity);
        foreach (var point in entity.Points)
        {
            var p = Lift(CadVec.To(point), lift);
            box = box.Include(p);
            box = box.Include(p + new Vector3(0, height, 0));
        }

        return box;
    }

    static Vector3[] WallPoints(CadEntity entity)
    {
        if (entity.Points is { Count: >= 2 })
            return entity.Points.Select(p => CadVec.To(p)).ToArray();
        var list = new List<Vector3>();
        if (entity.A is not null)
            list.Add(CadVec.To(entity.A));
        if (entity.B is not null)
            list.Add(CadVec.To(entity.B));
        return [.. list];
    }

    static Vector3 Lift(Vector3 point, float lift) => point + new Vector3(0, lift, 0);

    static Vector3 Abs(Vector3 value) => new(MathF.Abs(value.X), MathF.Abs(value.Y), MathF.Abs(value.Z));

    static Box Aabb(Vector3 center, Vector3 half) => new(center - half, center + half, true);

    readonly struct Box
    {
        public readonly Vector3 Min;
        public readonly Vector3 Max;
        public readonly bool HasValue;
        public static Box Empty => new(default, default, false);

        public Box(Vector3 min, Vector3 max, bool hasValue)
        {
            Min = min;
            Max = max;
            HasValue = hasValue;
        }

        public Box Include(Vector3 point)
        {
            if (!HasValue)
                return new(point, point, true);
            return new(Vector3.Min(Min, point), Vector3.Max(Max, point), true);
        }

        public Box Union(Box other)
        {
            if (!other.HasValue)
                return this;
            if (!HasValue)
                return other;
            return Include(other.Min).Include(other.Max);
        }
    }
}
