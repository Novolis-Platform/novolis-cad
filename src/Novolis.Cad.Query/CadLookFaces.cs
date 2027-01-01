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
            var vertices = faces.Count == 0
                ? null
                : CadTourSolids.Remaining(document, entity.Id).FirstOrDefault()?.Vertices;
            foreach (var stored in entity.Faces)
            {
                if (string.IsNullOrWhiteSpace(stored.Name))
                    continue;
                if (faces.Any(face => string.Equals(face.Name, stored.Name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (TryStored(stored, vertices, out var frame))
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
        MergeStored(entity, faces, vertices);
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

    public static CadFaceInfo? Match(IReadOnlyList<CadFaceInfo> faces, Vector3 point, Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(faces);
        CadFaceInfo? best = null;
        var bestScore = float.PositiveInfinity;
        var query = normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normal);
        foreach (var face in faces)
        {
            var faceNormal = face.Normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(face.Normal);
            var dot = Vector3.Dot(faceNormal, query);
            if (dot < 0.85f)
                continue;
            var score = Vector3.Distance(face.Origin, point) + (1f - dot) * 10f;
            if (score >= bestScore)
                continue;
            bestScore = score;
            best = face;
        }

        return best ?? Match(faces, normal);
    }

    public static CadFaceInfo? Match(IReadOnlyList<CadFaceInfo> faces, Vector3 normal)
    {
        CadFaceInfo? best = null;
        var bestDot = float.NegativeInfinity;
        var query = Vector3.Normalize(normal);
        foreach (var face in faces)
        {
            var faceNormal = Vector3.Normalize(face.Normal);
            var dot = Vector3.Dot(faceNormal, query);
            if (dot > bestDot + 1e-5f)
            {
                bestDot = dot;
                best = face;
                continue;
            }

            if (best is null || MathF.Abs(dot - bestDot) > 1e-5f)
                continue;
            if (Prefers(faceNormal, best.Value.Normal, query))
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

    private static void MergeStored(CadEntity entity, List<CadFaceInfo> faces, IReadOnlyList<Vector3>? vertices)
    {
        if (entity.Faces is null)
            return;
        foreach (var stored in entity.Faces)
        {
            if (string.IsNullOrWhiteSpace(stored.Name))
                continue;
            if (faces.Any(face => string.Equals(face.Name, stored.Name, StringComparison.OrdinalIgnoreCase)))
                continue;
            if (TryStored(stored, vertices, out var frame))
                faces.Add(frame);
        }
    }

    private static bool TryStored(CadFaceLook stored, IReadOnlyList<Vector3>? vertices, out CadFaceInfo frame)
    {
        frame = default;
        if (stored.Sample is not { Length: >= 3 } sample || stored.Normal is not { Length: >= 3 } normal)
            return false;
        var n = Vector3.Normalize(new Vector3(normal[0], normal[1], normal[2]));
        Frame(n, out var right, out var up);
        var origin = new Vector3(sample[0], sample[1], sample[2]);
        var width = 1f;
        var height = 1f;
        if (vertices is { Count: > 0 })
        {
            var minR = float.PositiveInfinity;
            var maxR = float.NegativeInfinity;
            var minU = float.PositiveInfinity;
            var maxU = float.NegativeInfinity;
            foreach (var point in vertices)
            {
                var delta = point - origin;
                var alongRight = Vector3.Dot(delta, right);
                var alongUp = Vector3.Dot(delta, up);
                minR = MathF.Min(minR, alongRight);
                maxR = MathF.Max(maxR, alongRight);
                minU = MathF.Min(minU, alongUp);
                maxU = MathF.Max(maxU, alongUp);
            }

            width = MathF.Max(0.001f, maxR - minR);
            height = MathF.Max(0.001f, maxU - minU);
            origin += right * ((minR + maxR) * 0.5f) + up * ((minU + maxU) * 0.5f);
        }

        frame = new CadFaceInfo(stored.Name, origin, n, right, up, width, height);
        return true;
    }

    static bool Prefers(Vector3 candidate, Vector3 incumbent, Vector3 query)
    {
        var candidateAxis = DominantAxis(candidate);
        var incumbentAxis = DominantAxis(incumbent);
        var queryAxis = DominantAxis(query);
        if (candidateAxis == queryAxis && incumbentAxis != queryAxis)
            return true;
        if (candidateAxis != queryAxis && incumbentAxis == queryAxis)
            return false;
        return AxisRank(candidateAxis) < AxisRank(incumbentAxis);
    }

    static int DominantAxis(Vector3 normal)
    {
        var ax = MathF.Abs(normal.X);
        var ay = MathF.Abs(normal.Y);
        var az = MathF.Abs(normal.Z);
        if (ax >= ay && ax >= az)
            return 0;
        if (az >= ay)
            return 2;
        return 1;
    }

    static int AxisRank(int axis) => axis == 1 ? 2 : axis;

    private static void Frame(Vector3 normal, out Vector3 right, out Vector3 up)
    {
        up = MathF.Abs(normal.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        right = Vector3.Normalize(Vector3.Cross(up, normal));
        up = Vector3.Normalize(Vector3.Cross(normal, right));
    }
}
