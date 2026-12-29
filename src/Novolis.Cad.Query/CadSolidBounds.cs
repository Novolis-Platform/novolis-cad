using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

internal static class CadSolidBounds
{
    public static bool TryGet(CadDocument document, CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        if (CadMannequin.Is(entity))
            return CadMannequinMesh.TryBounds(entity, out min, out max);

        if (CadImportedModel.Is(entity))
            return TryGetOwned(document, entity.Id, out min, out max);

        if (!CadSolidGraph.TryOrder(document, entity.Id, out var order, out _))
            return false;

        // A null entry means a proven empty intersection. An unmeasurable input fails the query.
        var bounds = new Dictionary<Guid, CadQueryBounds?>(order.Count);
        foreach (var (solid, left, right) in order)
        {
            if (left is { } a && right is { } b)
            {
                var lhs = bounds[a];
                var rhs = bounds[b];
                bounds[solid.Id] = solid.Operation?.ToLowerInvariant() switch
                {
                    "subtract" or "difference" => lhs,
                    "intersect" or "intersection" => Overlap(lhs, rhs),
                    _ => Enclose(lhs, rhs), // Evaluation defaults to union.
                };
            }
            else if (left is { } host)
            {
                bounds[solid.Id] = bounds[host];
            }
            else
            {
                if (!TryPrimitive(solid, out var lo, out var hi) && !TryEvaluated(document, solid, out lo, out hi))
                    return false;
                bounds[solid.Id] = new CadQueryBounds(lo, hi);
            }
        }

        if (bounds[entity.Id] is not { } result)
            return false;
        (min, max) = result;
        return true;
    }

    private static CadQueryBounds? Enclose(CadQueryBounds? a, CadQueryBounds? b)
    {
        if (a is not { } x) return b;
        if (b is not { } y) return a;
        return new CadQueryBounds(Vector3.Min(x.Min, y.Min), Vector3.Max(x.Max, y.Max));
    }

    private static CadQueryBounds? Overlap(CadQueryBounds? a, CadQueryBounds? b)
    {
        if (a is not { } x || b is not { } y) return null;
        var min = Vector3.Max(x.Min, y.Min);
        var max = Vector3.Min(x.Max, y.Max);
        return min.X > max.X || min.Y > max.Y || min.Z > max.Z
            ? null
            : new CadQueryBounds(min, max);
    }

    private static bool TryPrimitive(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = max = default;
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "box" or "wedge" && CadBoxGeometry.TryGetBox(entity, out var boxCenter, out var he))
        {
            min = boxCenter - he;
            max = boxCenter + he;
            return true;
        }

        if (kind is "mesh" && entity.MeshVertices is { Count: > 0 })
        {
            min = CadVec.To(entity.MeshVertices[0]);
            max = min;
            foreach (var vertex in entity.MeshVertices)
            {
                var p = CadVec.To(vertex);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }

            return true;
        }

        if (entity.Center is null)
            return false;

        var c = CadVec.To(entity.Center);
        if (kind is "sphere")
        {
            var r = new Vector3(entity.Radius);
            min = c - r;
            max = c + r;
            return true;
        }

        if (kind is "cylinder" or "tube" or "cone")
        {
            CadCylinderAxis.GetBounds(entity, out min, out max);
            return true;
        }

        return false;
    }

    private static bool TryEvaluated(CadDocument document, CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = max = default;
        var mesh = CadStlWriter.Collect(document, entity.Id);
        if (mesh.VertexCount == 0)
            return false;
        min = mesh.Vertices[0];
        max = min;
        foreach (var vertex in mesh.Vertices)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }

        return true;
    }

    private static bool TryGetOwned(CadDocument document, Guid parentId, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        var any = false;
        foreach (var child in CadImportedModel.Children(document, parentId))
        {
            if (!TryGet(document, child, out var lo, out var hi))
                continue;
            min = Vector3.Min(min, lo);
            max = Vector3.Max(max, hi);
            any = true;
        }

        return any;
    }

    public static bool TryGetDocument(CadDocument document, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        var any = false;
        foreach (var entity in document.Entities)
        {
            foreach (var p in CadVec.EnumerateWorldPoints(entity))
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                any = true;
            }

            // The document envelope includes construction geometry and every operand.
            // No supported Boolean can enlarge it beyond those operands.
            if (TryPrimitive(entity, out var emin, out var emax))
            {
                min = Vector3.Min(min, emin);
                max = Vector3.Max(max, emax);
                any = true;
            }
            else if (CadMannequinMesh.TryBounds(entity, out emin, out emax))
            {
                min = Vector3.Min(min, emin);
                max = Vector3.Max(max, emax);
                any = true;
            }
        }

        return any;
    }
}
