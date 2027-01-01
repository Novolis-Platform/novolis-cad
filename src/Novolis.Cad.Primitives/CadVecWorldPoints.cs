using System.Numerics;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Primitives;

internal static class CadVecWorldPoints
{
    public static IEnumerable<Vector3> ForKind(CadEntity entity, string kind)
    {
        return kind switch
        {
            "line" => LinePoints(entity),
            "circle" or "sphere" => RadialPoints(entity),
            "arc" => ArcPoints(entity),
            "rect" => RectPoints(entity),
            "spline" => SplinePoints(entity),
            "box" or "wedge" => BoxPoints(entity),
            "wall" => WallPoints(entity),
            "space" => SpacePoints(entity),
            "opening" => OpeningPoints(entity),
            "elevator" => ElevatorPoints(entity),
            "cylinder" or "tube" or "cone" => CylinderConePoints(entity),
            "polyline" => PolylinePoints(entity),
            "mannequin" => MannequinPoints(entity),
            "mesh" or "extrude" or "revolve" or "sweep" or "loft" or "shell"
                or "hole" or "fillet" or "chamfer" or "boolean" => MeshPoints(entity),
            _ => FallbackPoints(entity),
        };
    }

    private static IEnumerable<Vector3> LinePoints(CadEntity entity)
    {
        yield return CadVec.To(entity.A);
        yield return CadVec.To(entity.B);
    }

    private static IEnumerable<Vector3> RadialPoints(CadEntity entity)
    {
        var c = CadVec.To(entity.Center);
        yield return c + new Vector3(entity.Radius, 0, 0);
        yield return c - new Vector3(entity.Radius, 0, 0);
        yield return c + new Vector3(0, 0, entity.Radius);
        yield return c - new Vector3(0, 0, entity.Radius);
        if (entity.Kind is "sphere" or "cylinder" or "tube" or "cone")
        {
            yield return c + new Vector3(0, entity.Radius, 0);
            yield return c - new Vector3(0, entity.Radius, 0);
        }
    }

    private static IEnumerable<Vector3> ArcPoints(CadEntity entity)
    {
        if (entity.Center is null)
            yield break;
        var c = CadVec.To(entity.Center);
        var start = entity.StartAngle;
        var end = entity.EndAngle;
        if (MathF.Abs(end - start) < 1e-5f)
            end = start + MathF.PI * 2f;
        if (end < start)
            end += MathF.PI * 2f;
        const int samples = 24;
        for (var i = 0; i <= samples; i++)
        {
            var t = start + (end - start) * (i / (float)samples);
            yield return c + new Vector3(MathF.Cos(t) * entity.Radius, 0, MathF.Sin(t) * entity.Radius);
        }
    }

    private static IEnumerable<Vector3> RectPoints(CadEntity entity)
    {
        if (entity.A is not null && entity.B is not null)
        {
            yield return CadVec.To(entity.A);
            yield return CadVec.To(entity.B);
            yield break;
        }

        if (entity.Min is not null && entity.Max is not null)
        {
            yield return CadVec.To(entity.Min);
            yield return CadVec.To(entity.Max);
            yield break;
        }

        if (entity.Center is not null && entity.HalfExtents is { Length: >= 2 })
        {
            var center = CadVec.To(entity.Center);
            var hx = entity.HalfExtents[0];
            var hz = entity.HalfExtents.Length > 2 ? entity.HalfExtents[2] : entity.HalfExtents[1];
            yield return center + new Vector3(hx, 0, hz);
            yield return center - new Vector3(hx, 0, hz);
        }
    }

    private static IEnumerable<Vector3> SplinePoints(CadEntity entity)
    {
        if (entity.ControlPoints is { Count: > 0 } cps && entity.Knots is { Length: > 0 })
        {
            foreach (var p in NurbsCurve.Tessellate(
                         entity.Degree <= 0 ? 3 : entity.Degree,
                         cps.Select(p => CadVec.To(p)).ToArray(),
                         entity.Knots,
                         entity.Weights,
                         sampleCount: 32))
                yield return p;
            yield break;
        }

        if (entity.FitPoints is { Count: > 0 })
        {
            foreach (var p in entity.FitPoints)
                yield return CadVec.To(p);
        }
    }

    private static IEnumerable<Vector3> BoxPoints(CadEntity entity)
    {
        if (!CadBoxGeometry.TryGetBox(entity, out var boxCenter, out var he))
            yield break;
        yield return boxCenter + he;
        yield return boxCenter - he;
    }

    private static IEnumerable<Vector3> WallPoints(CadEntity entity)
    {
        var lift = new Vector3(0, CadVec.PlanLift(entity), 0);
        if (entity.A is not null)
            yield return CadVec.To(entity.A) + lift;
        if (entity.B is not null)
            yield return CadVec.To(entity.B) + lift + new Vector3(0, System.Math.Max(0f, entity.Height), 0);
        if (entity.Points is null)
            yield break;
        foreach (var p in entity.Points)
            yield return CadVec.To(p) + lift;
    }

    private static IEnumerable<Vector3> SpacePoints(CadEntity entity)
    {
        if (entity.Points is null)
            yield break;
        var lift = new Vector3(0, CadVec.PlanLift(entity), 0);
        foreach (var p in entity.Points)
        {
            var v = CadVec.To(p) + lift;
            yield return v;
            yield return v + new Vector3(0, System.Math.Max(0f, entity.Height), 0);
        }
    }

    private static IEnumerable<Vector3> OpeningPoints(CadEntity entity)
    {
        var lift = new Vector3(0, CadVec.PlanLift(entity), 0);
        if (entity.Leaves is { Count: > 0 })
        {
            foreach (var leaf in entity.Leaves)
            {
                foreach (var corner in CadLeafPose.Corners(leaf))
                    yield return corner + lift;
            }
        }

        if (entity.Footprint is not null)
        {
            foreach (var p in entity.Footprint)
                yield return CadVec.To(p) + lift;
            yield break;
        }

        if (entity.Points is not null)
        {
            foreach (var p in entity.Points)
                yield return CadVec.To(p) + lift;
            yield break;
        }

        if (entity.A is not null && entity.B is not null)
        {
            yield return CadVec.To(entity.A) + lift;
            yield return CadVec.To(entity.B) + lift;
        }
    }

    private static IEnumerable<Vector3> ElevatorPoints(CadEntity entity)
    {
        if (entity.Footprint is null)
            yield break;
        var minY = entity.Travel?.Min ?? 0f;
        var maxY = entity.Travel?.Max ?? minY;
        var carY = entity.Travel?.Position() ?? minY;
        var carTop = carY + MathF.Max(0.2f, entity.Height);
        foreach (var p in entity.Footprint)
        {
            var v = CadVec.To(p);
            yield return new Vector3(v.X, minY, v.Z);
            yield return new Vector3(v.X, maxY, v.Z);
            yield return new Vector3(v.X, carY, v.Z);
            yield return new Vector3(v.X, carTop, v.Z);
        }
    }

    private static IEnumerable<Vector3> CylinderConePoints(CadEntity entity)
    {
        if (entity.Center is null)
            yield break;
        CadCylinderAxis.GetBounds(entity, out var min, out var max);
        yield return min;
        yield return new Vector3(min.X, min.Y, max.Z);
        yield return new Vector3(min.X, max.Y, min.Z);
        yield return new Vector3(min.X, max.Y, max.Z);
        yield return new Vector3(max.X, min.Y, min.Z);
        yield return new Vector3(max.X, min.Y, max.Z);
        yield return new Vector3(max.X, max.Y, min.Z);
        yield return max;
    }

    private static IEnumerable<Vector3> MannequinPoints(CadEntity entity)
    {
        var world = CadMannequinSolver.Solve(entity);
        var height = CadMannequin.HeightOf(entity);
        foreach (CadMannequinPart part in Enum.GetValues<CadMannequinPart>())
        {
            if (part == CadMannequinPart.Count)
                continue;
            var position = world.Position(part);
            var radius = CadMannequinBind.Radius(part, height);
            yield return position + new Vector3(radius);
            yield return position - new Vector3(radius);
        }
    }

    private static IEnumerable<Vector3> PolylinePoints(CadEntity entity)
    {
        if (entity.Points is null)
            yield break;
        foreach (var p in entity.Points)
            yield return CadVec.To(p);
    }

    private static IEnumerable<Vector3> MeshPoints(CadEntity entity)
    {
        if (entity.MeshVertices is { Count: > 0 })
        {
            foreach (var vertex in entity.MeshVertices)
                yield return CadVec.To(vertex);
            yield break;
        }

        foreach (var point in FallbackPoints(entity))
            yield return point;
    }

    private static IEnumerable<Vector3> FallbackPoints(CadEntity entity)
    {
        if (entity.MeshVertices is { Count: > 0 })
        {
            foreach (var vertex in entity.MeshVertices)
                yield return CadVec.To(vertex);
            yield break;
        }

        if (entity.Min is { Length: >= 3 } && entity.Max is { Length: >= 3 })
        {
            yield return CadVec.To(entity.Min);
            yield return CadVec.To(entity.Max);
            yield break;
        }

        if (CadBoxGeometry.TryGetBox(entity, out var center, out var halfExtents))
        {
            yield return center + halfExtents;
            yield return center - halfExtents;
            yield break;
        }

        if (entity.Points is { Count: > 0 })
        {
            foreach (var point in entity.Points)
                yield return CadVec.To(point);
            yield break;
        }

        if (entity.A is { Length: >= 3 })
            yield return CadVec.To(entity.A);
        if (entity.B is { Length: >= 3 })
            yield return CadVec.To(entity.B);
        if (entity.Center is { Length: >= 3 })
            yield return CadVec.To(entity.Center);
        if (entity.Hooks is { Count: > 0 })
        {
            foreach (var hook in entity.Hooks)
            {
                if (hook.Position is { Length: >= 3 })
                    yield return CadVec.To(hook.Position);
            }
        }
    }
}