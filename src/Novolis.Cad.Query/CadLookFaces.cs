using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Named face frames for paint and decals.</summary>
public static class CadLookFaces
{
    public static IReadOnlyList<CadFaceInfo> List(CadDocument document, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        var faces = new List<CadFaceInfo>();
        if (!string.IsNullOrWhiteSpace(entity.Name))
        {
            try
            {
                faces.AddRange(CadSession.FromDocument(document).Faces(entity.Name));
            }
            catch (InvalidOperationException)
            {
                // Fall through to mesh inference when the named body is not a Query solid.
            }
        }

        if (faces.Count == 0)
            faces.AddRange(Infer(document, entity));

        if (entity.Faces is not null)
        {
            foreach (var stored in entity.Faces)
            {
                if (string.IsNullOrWhiteSpace(stored.Name))
                    continue;
                if (faces.Any(face => string.Equals(face.Name, stored.Name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (TryStored(stored, out var frame))
                    faces.Add(frame);
            }
        }

        return faces;
    }

    public static CadFaceInfo Require(CadDocument document, CadEntity entity, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        foreach (var face in List(document, entity))
        {
            if (string.Equals(face.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
                return face;
        }

        throw new InvalidOperationException($"Face '{name}' was not found on '{entity.Name ?? entity.Kind}'.");
    }

    public static CadFaceInfo? Match(IReadOnlyList<CadFaceInfo> faces, Vector3 normal)
    {
        CadFaceInfo? best = null;
        var bestDot = 0.85f;
        foreach (var face in faces)
        {
            var dot = Vector3.Dot(Vector3.Normalize(face.Normal), Vector3.Normalize(normal));
            if (dot > bestDot)
            {
                bestDot = dot;
                best = face;
            }
        }

        return best;
    }

    private static IEnumerable<CadFaceInfo> Infer(CadDocument document, CadEntity entity)
    {
        var solid = CadTourSolids.Remaining(document, entity.Id).FirstOrDefault();
        if (solid is null)
            yield break;

        var groups = new Dictionary<string, List<(Vector3 A, Vector3 B, Vector3 C, Vector3 N)>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i + 2 < solid.Indices.Length; i += 3)
        {
            var a = solid.Vertices[solid.Indices[i]];
            var b = solid.Vertices[solid.Indices[i + 1]];
            var c = solid.Vertices[solid.Indices[i + 2]];
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-16f)
                continue;
            n = Vector3.Normalize(n);
            var name = AxisName(n);
            if (!groups.TryGetValue(name, out var list))
                groups[name] = list = [];
            list.Add((a, b, c, n));
        }

        foreach (var (name, tris) in groups)
        {
            var normal = Vector3.Normalize(tris.Aggregate(Vector3.Zero, (sum, tri) => sum + tri.N));
            var origin = tris.Aggregate(Vector3.Zero, (sum, tri) => sum + (tri.A + tri.B + tri.C) / 3f) / tris.Count;
            Frame(normal, out var right, out var up);
            var minU = float.PositiveInfinity;
            var maxU = float.NegativeInfinity;
            var minV = float.PositiveInfinity;
            var maxV = float.NegativeInfinity;
            foreach (var tri in tris)
            {
                foreach (var p in new[] { tri.A, tri.B, tri.C })
                {
                    var d = p - origin;
                    var u = Vector3.Dot(d, right);
                    var v = Vector3.Dot(d, up);
                    minU = MathF.Min(minU, u);
                    maxU = MathF.Max(maxU, u);
                    minV = MathF.Min(minV, v);
                    maxV = MathF.Max(maxV, v);
                }
            }

            yield return new CadFaceInfo(name, origin, normal, right, up, MathF.Max(0.001f, maxU - minU), MathF.Max(0.001f, maxV - minV));
        }
    }

    private static bool TryStored(CadFaceLook stored, out CadFaceInfo frame)
    {
        frame = default;
        if (stored.Sample is not { Length: >= 3 } sample || stored.Normal is not { Length: >= 3 } normal)
            return false;
        var n = Vector3.Normalize(new Vector3(normal[0], normal[1], normal[2]));
        Frame(n, out var right, out var up);
        frame = new CadFaceInfo(stored.Name, new Vector3(sample[0], sample[1], sample[2]), n, right, up, 1f, 1f);
        return true;
    }

    private static string AxisName(Vector3 normal)
    {
        var ax = MathF.Abs(normal.X);
        var ay = MathF.Abs(normal.Y);
        var az = MathF.Abs(normal.Z);
        if (ay >= ax && ay >= az)
            return normal.Y >= 0f ? "top" : "bottom";
        if (az >= ax)
            return normal.Z >= 0f ? "front" : "back";
        return normal.X >= 0f ? "right" : "left";
    }

    private static void Frame(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        up = MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        right = Vector3.Normalize(Vector3.Cross(up, normal));
        up = Vector3.Normalize(Vector3.Cross(normal, right));
    }
}
