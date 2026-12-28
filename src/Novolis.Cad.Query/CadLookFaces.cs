using System.Numerics;
using System.Runtime.CompilerServices;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Named face frames for paint and decals.</summary>
public static class CadLookFaces
{
    private static readonly ConditionalWeakTable<CadDocument, FaceCache> Caches = new();

    public static IReadOnlyList<CadFaceInfo> List(CadDocument document, CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        var cache = Caches.GetValue(document, static doc => new FaceCache(doc));
        var stamp = Stamp(entity);
        if (cache.Faces.TryGetValue(entity.Id, out var hit) && hit.Stamp == stamp)
            return hit.Faces;

        var faces = new List<CadFaceInfo>();
        if (!string.IsNullOrWhiteSpace(entity.Name))
        {
            try
            {
                faces.AddRange(cache.Session.Faces(entity.Name));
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

        cache.Faces[entity.Id] = (stamp, faces);
        return faces;
    }

    private static string Stamp(CadEntity entity)
    {
        int faces = entity.Faces?.Count ?? 0;
        int decals = entity.Faces?.Sum(face => face.Decals?.Count ?? 0) ?? 0;
        return $"{entity.Name}|{entity.Coating}|{faces}|{decals}|{entity.Kind}";
    }

    private sealed class FaceCache
    {
        public CadSession Session { get; }
        public Dictionary<Guid, (string Stamp, IReadOnlyList<CadFaceInfo> Faces)> Faces { get; } = [];

        public FaceCache(CadDocument document) => Session = CadSession.FromDocument(document);
    }

    public static IReadOnlyList<CadFaceInfo> FromMesh(
        CadEntity entity,
        IReadOnlyList<Vector3> vertices,
        IReadOnlyList<int> indices)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        _ = indices;
        var faces = AxisFaces(vertices).ToList();
        MergeStored(entity, faces);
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
        var bestDot = float.NegativeInfinity;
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
        return solid is null ? [] : AxisFaces(solid.Vertices);
    }

    private static IEnumerable<CadFaceInfo> AxisFaces(IReadOnlyList<Vector3> vertices)
    {
        if (vertices.Count == 0)
            yield break;

        var min = vertices[0];
        var max = vertices[0];
        foreach (var point in vertices)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }

        yield return AxisFace("top", min, max, Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);
        yield return AxisFace("bottom", min, max, -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
        yield return AxisFace("right", min, max, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);
        yield return AxisFace("left", min, max, -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        yield return AxisFace("back", min, max, Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);
        yield return AxisFace("front", min, max, -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);
    }

    private static CadFaceInfo AxisFace(
        string name,
        Vector3 min,
        Vector3 max,
        Vector3 normal,
        Vector3 right,
        Vector3 up)
    {
        var size = max - min;
        var center = (min + max) * 0.5f;
        var origin = center + normal * (Vector3.Dot(size, Vector3.Abs(normal)) * 0.5f);
        return new CadFaceInfo(
            name,
            origin,
            normal,
            right,
            up,
            MathF.Max(0.001f, Vector3.Dot(size, Vector3.Abs(right))),
            MathF.Max(0.001f, Vector3.Dot(size, Vector3.Abs(up))));
    }

    private static void MergeStored(CadEntity entity, List<CadFaceInfo> faces)
    {
        if (entity.Faces is null)
            return;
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

    private static void Frame(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        up = MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        right = Vector3.Normalize(Vector3.Cross(up, normal));
        up = Vector3.Normalize(Vector3.Cross(normal, right));
    }
}
