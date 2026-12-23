using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Closed sketch profile in world space, used by extrude and revolve.</summary>
public static class CadSketchProfile
{
    public static bool TryGetClosedRing(CadDocument document, CadEntity sketch, out List<Vector3> ring)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(sketch);
        ring = [];

        if (sketch.Points is { Count: >= 3 })
        {
            foreach (var p in sketch.Points)
                ring.Add(CadVec.To(p));
            Close(ring);
            return ring.Count >= 3;
        }

        var members = Members(document, sketch);
        foreach (var member in members)
        {
            if (TryRingFromEntity(member, out ring))
                return true;
        }

        if (TryRingFromLines(members, out ring))
            return true;

        return false;
    }

    public static List<CadEntity> Members(CadDocument document, CadEntity sketch)
    {
        var ids = new HashSet<Guid>();
        if (sketch.MemberIds is not null)
        {
            foreach (var id in sketch.MemberIds)
                ids.Add(id);
        }

        var members = new List<CadEntity>();
        foreach (var entity in document.Entities)
        {
            if (entity.Id == sketch.Id)
                continue;
            if (entity.ParentId == sketch.Id || ids.Contains(entity.Id))
                members.Add(entity);
        }

        return members;
    }

    public static bool TryRingFromEntity(CadEntity entity, out List<Vector3> ring)
    {
        ring = [];
        var kind = CadFeatureKinds.Normalize(entity.Kind);
        switch (kind)
        {
            case "rect" when entity.A is { Length: >= 3 } && entity.B is { Length: >= 3 }:
            {
                var a = CadVec.To(entity.A);
                var b = CadVec.To(entity.B);
                ring.Add(a);
                ring.Add(new Vector3(b.X, a.Y, a.Z));
                ring.Add(b);
                ring.Add(new Vector3(a.X, a.Y, b.Z));
                Close(ring);
                return true;
            }
            case "circle" when entity.Center is { Length: >= 3 } && entity.Radius > 0f:
            {
                var c = CadVec.To(entity.Center);
                const int slices = 32;
                for (var i = 0; i < slices; i++)
                {
                    var t = i / (float)slices * MathF.PI * 2f;
                    ring.Add(c + new Vector3(MathF.Cos(t) * entity.Radius, 0f, MathF.Sin(t) * entity.Radius));
                }

                Close(ring);
                return true;
            }
            case "polyline" when entity.Closed && entity.Points is { Count: >= 3 }:
            {
                foreach (var p in entity.Points)
                    ring.Add(CadVec.To(p));
                Close(ring);
                return ring.Count >= 3;
            }
            default:
                return false;
        }
    }

    private static bool TryRingFromLines(List<CadEntity> members, out List<Vector3> ring)
    {
        ring = [];
        var lines = members
            .Where(e => CadFeatureKinds.Normalize(e.Kind) is "line" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
            .ToList();
        if (lines.Count < 3)
            return false;

        var unused = new List<CadEntity>(lines);
        var start = CadVec.To(unused[0].A);
        var current = CadVec.To(unused[0].B);
        ring.Add(start);
        ring.Add(current);
        unused.RemoveAt(0);

        while (unused.Count > 0)
        {
            var found = -1;
            var next = current;
            for (var i = 0; i < unused.Count; i++)
            {
                var a = CadVec.To(unused[i].A);
                var b = CadVec.To(unused[i].B);
                if (Near(a, current))
                {
                    found = i;
                    next = b;
                    break;
                }

                if (Near(b, current))
                {
                    found = i;
                    next = a;
                    break;
                }
            }

            if (found < 0)
                return false;
            current = next;
            ring.Add(current);
            unused.RemoveAt(found);
        }

        Close(ring);
        return ring.Count >= 4 && Near(ring[0], ring[^1]);
    }

    private static void Close(List<Vector3> ring)
    {
        if (ring.Count >= 2 && !Near(ring[0], ring[^1]))
            ring.Add(ring[0]);
    }

    private static bool Near(Vector3 a, Vector3 b) => (a - b).LengthSquared() <= 1e-10f;
}
