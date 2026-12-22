using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Lightweight 2D sketch solver for driving dimensions and a small relation set.</summary>
public static class CadSketchSolver
{
    public static CadSketchSolveResult Solve(CadDocument document, Guid sketchId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sketch = document.Entities.FirstOrDefault(e => e.Id == sketchId)
                     ?? throw new InvalidOperationException($"Sketch {sketchId} is missing.");
        var frame = CadSketchFrame.FromSketch(sketch);
        var members = CadSketchProfile.Members(document, sketch);
        var relations = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is CadFeatureKinds.SketchRelation).ToList();
        var dimensions = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is CadFeatureKinds.Dimension).ToList();
        var geometry = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is not (CadFeatureKinds.SketchRelation or CadFeatureKinds.Dimension)).ToList();

        for (var iter = 0; iter < 24; iter++)
        {
            foreach (var relation in relations)
                ApplyRelation(document, frame, relation);
            foreach (var dim in dimensions)
                ApplyDimension(frame, dim, geometry);
        }

        var dof = EstimateDof(geometry, relations, dimensions);
        return new CadSketchSolveResult(dof <= 0, dof, geometry.Count, relations.Count, dimensions.Count);
    }

    public static CadSketchSolveResult Status(CadDocument document, Guid sketchId)
    {
        var sketch = document.Entities.First(e => e.Id == sketchId);
        var members = CadSketchProfile.Members(document, sketch);
        var relations = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is CadFeatureKinds.SketchRelation).ToList();
        var dimensions = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is CadFeatureKinds.Dimension).ToList();
        var geometry = members.Where(e => CadFeatureKinds.Normalize(e.Kind) is not (CadFeatureKinds.SketchRelation or CadFeatureKinds.Dimension)).ToList();
        var dof = EstimateDof(geometry, relations, dimensions);
        return new CadSketchSolveResult(dof <= 0, dof, geometry.Count, relations.Count, dimensions.Count);
    }

    private static int EstimateDof(List<CadEntity> geometry, List<CadEntity> relations, List<CadEntity> dimensions)
    {
        var dof = 0;
        foreach (var entity in geometry)
        {
            dof += CadFeatureKinds.Normalize(entity.Kind) switch
            {
                "line" => 4,
                "circle" => 3,
                "rect" => 4,
                "arc" => 5,
                "polyline" => System.Math.Max(0, (entity.Points?.Count ?? 0) * 2),
                _ => 2,
            };
        }

        foreach (var relation in relations)
        {
            dof -= CadFeatureKinds.Normalize(relation.Mode) switch
            {
                "coincident" or "concentric" => 2,
                "horizontal" or "vertical" => 1,
                "parallel" or "perpendicular" or "equal" => 1,
                _ => 1,
            };
        }

        dof -= dimensions.Count;
        return dof;
    }

    private static void ApplyRelation(CadDocument document, CadSketchFrame frame, CadEntity relation)
    {
        var ids = relation.MemberIds ?? [];
        if (ids.Count == 0 && relation.TargetId is { } t)
            ids = [t];
        var a = ids.Count > 0 ? Find(document, ids[0]) : null;
        var b = ids.Count > 1 ? Find(document, ids[1]) : null;
        switch (CadFeatureKinds.Normalize(relation.Mode))
        {
            case "horizontal" when a is not null:
                MakeHorizontal(frame, a);
                break;
            case "vertical" when a is not null:
                MakeVertical(frame, a);
                break;
            case "coincident" when a is not null && b is not null:
                Coincide(a, b);
                break;
            case "concentric" when a is not null && b is not null:
                Concentric(a, b);
                break;
            case "parallel" when a is not null && b is not null:
                Parallel(frame, a, b, perpendicular: false);
                break;
            case "perpendicular" when a is not null && b is not null:
                Parallel(frame, a, b, perpendicular: true);
                break;
            case "equal" when a is not null && b is not null:
                Equal(a, b);
                break;
        }
    }

    private static void ApplyDimension(CadSketchFrame frame, CadEntity dim, List<CadEntity> geometry)
    {
        var value = dim.Value > 0f ? dim.Value : dim.Radius > 0f ? dim.Radius * 2f : Distance(dim);
        if (value <= 0f)
            return;

        if (dim.SourceId is { } sourceId)
        {
            var source = geometry.FirstOrDefault(e => e.Id == sourceId);
            if (source is not null && CadFeatureKinds.Normalize(source.Kind) is "circle")
            {
                source.Radius = dim.Radius > 0f ? dim.Radius : value * 0.5f;
                return;
            }
        }

        if (dim.A is { Length: >= 3 } && dim.B is { Length: >= 3 })
        {
            var a = CadVec.To(dim.A);
            var b = CadVec.To(dim.B);
            var delta = b - a;
            var len = delta.Length();
            if (len < 1e-8f)
                return;
            var next = a + delta / len * value;
            dim.B = CadVec.From(next);
            SnapGeometryPoint(geometry, b, next);
        }
    }

    private static void MakeHorizontal(CadSketchFrame frame, CadEntity entity)
    {
        if (entity.A is not { Length: >= 3 } || entity.B is not { Length: >= 3 })
            return;
        frame.ToLocal(CadVec.To(entity.A), out var ax, out var ay);
        frame.ToLocal(CadVec.To(entity.B), out var bx, out _);
        entity.B = CadVec.From(frame.ToWorld(bx, ay));
        _ = ax;
    }

    private static void MakeVertical(CadSketchFrame frame, CadEntity entity)
    {
        if (entity.A is not { Length: >= 3 } || entity.B is not { Length: >= 3 })
            return;
        frame.ToLocal(CadVec.To(entity.A), out var ax, out _);
        frame.ToLocal(CadVec.To(entity.B), out _, out var by);
        entity.B = CadVec.From(frame.ToWorld(ax, by));
    }

    private static void Coincide(CadEntity a, CadEntity b)
    {
        var p = FirstPoint(a);
        SetFirstPoint(b, p);
    }

    private static void Concentric(CadEntity a, CadEntity b)
    {
        if (a.Center is { Length: >= 3 })
            b.Center = [a.Center[0], a.Center[1], a.Center[2]];
    }

    private static void Parallel(CadSketchFrame frame, CadEntity a, CadEntity b, bool perpendicular)
    {
        if (a.A is null || a.B is null || b.A is null || b.B is null)
            return;
        frame.ToLocal(CadVec.To(a.A), out var ax, out var ay);
        frame.ToLocal(CadVec.To(a.B), out var bx, out var by);
        var dx = bx - ax;
        var dy = by - ay;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1e-8f)
            return;
        dx /= len;
        dy /= len;
        if (perpendicular)
            (dx, dy) = (-dy, dx);

        frame.ToLocal(CadVec.To(b.A), out var cx, out var cy);
        frame.ToLocal(CadVec.To(b.B), out var dx2, out var dy2);
        var bl = MathF.Sqrt((dx2 - cx) * (dx2 - cx) + (dy2 - cy) * (dy2 - cy));
        b.B = CadVec.From(frame.ToWorld(cx + dx * bl, cy + dy * bl));
    }

    private static void Equal(CadEntity a, CadEntity b)
    {
        if (CadFeatureKinds.Normalize(a.Kind) is "circle" && CadFeatureKinds.Normalize(b.Kind) is "circle")
        {
            b.Radius = a.Radius;
            return;
        }

        if (a.A is null || a.B is null || b.A is null || b.B is null)
            return;
        var len = (CadVec.To(a.B) - CadVec.To(a.A)).Length();
        var dir = CadVec.To(b.B) - CadVec.To(b.A);
        var bl = dir.Length();
        if (bl < 1e-8f)
            return;
        b.B = CadVec.From(CadVec.To(b.A) + dir / bl * len);
    }

    private static void SnapGeometryPoint(List<CadEntity> geometry, Vector3 from, Vector3 to)
    {
        foreach (var entity in geometry)
        {
            Replace(entity, from, to);
        }
    }

    private static void Replace(CadEntity entity, Vector3 from, Vector3 to)
    {
        if (entity.A is { Length: >= 3 } && Near(CadVec.To(entity.A), from))
            entity.A = CadVec.From(to);
        if (entity.B is { Length: >= 3 } && Near(CadVec.To(entity.B), from))
            entity.B = CadVec.From(to);
        if (entity.Center is { Length: >= 3 } && Near(CadVec.To(entity.Center), from))
            entity.Center = CadVec.From(to);
    }

    private static Vector3 FirstPoint(CadEntity entity)
    {
        if (entity.Center is { Length: >= 3 })
            return CadVec.To(entity.Center);
        if (entity.A is { Length: >= 3 })
            return CadVec.To(entity.A);
        if (entity.Points is { Count: > 0 })
            return CadVec.To(entity.Points[0]);
        return Vector3.Zero;
    }

    private static void SetFirstPoint(CadEntity entity, Vector3 point)
    {
        if (entity.Center is { Length: >= 3 })
        {
            entity.Center = CadVec.From(point);
            return;
        }

        if (entity.A is { Length: >= 3 })
        {
            entity.A = CadVec.From(point);
            return;
        }

        if (entity.Points is { Count: > 0 })
            entity.Points[0] = CadVec.From(point);
    }

    private static float Distance(CadEntity dim)
    {
        if (dim.A is { Length: >= 3 } && dim.B is { Length: >= 3 })
            return (CadVec.To(dim.B) - CadVec.To(dim.A)).Length();
        return 0f;
    }

    private static CadEntity? Find(CadDocument document, Guid id) =>
        document.Entities.FirstOrDefault(e => e.Id == id);

    private static bool Near(Vector3 a, Vector3 b) => (a - b).LengthSquared() <= 1e-10f;
}
