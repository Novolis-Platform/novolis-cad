using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

internal static class CadSolidBounds
{
    public static bool TryGet(CadDocument document, CadEntity entity, out Vector3 min, out Vector3 max)
    {
        min = default;
        max = default;
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "boolean")
        {
            var leftId = entity.TargetId ?? entity.LeftId;
            if (leftId is { } id)
            {
                var left = document.Entities.FirstOrDefault(e => e.Id == id);
                if (left is not null)
                    return TryGet(document, left, out min, out max);
            }
        }

        if (kind is "box" or "wedge" && CadShipGeometry.TryGetBox(entity, out var boxCenter, out var he))
        {
            min = boxCenter - he;
            max = boxCenter + he;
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

        if (kind is "cylinder" or "cone")
        {
            var hy = entity.Height * 0.5f;
            min = c - new Vector3(entity.Radius, hy, entity.Radius);
            max = c + new Vector3(entity.Radius, hy, entity.Radius);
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

        return false;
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

            if (TryGet(document, entity, out var emin, out var emax))
            {
                min = Vector3.Min(min, emin);
                max = Vector3.Max(max, emax);
                any = true;
            }
        }

        return any;
    }
}
