using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>
/// Post-model checks that treat remaining solids as colliders: mesh health, volume, and pairwise overlap.
/// </summary>
public static class CadGeometryValidator
{
    public const float ContactToleranceMeters = 0.0005f;

    public const float OverlapVolumeToleranceM3 = 1e-8f;

    public static CadValidationReport Validate(
        CadDocument document,
        CadClassificationFilter? classification = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var report = new CadValidationReport { Name = document.Name };
        var parts = Collect(document, classification, report);
        report.ColliderCount = parts.Count;
        foreach (var part in parts)
            CheckPart(part, report);
        CheckPairs(parts, report);
        report.ErrorCount = report.Issues.Count(issue => issue.Severity == "error");
        report.WarningCount = report.Issues.Count(issue => issue.Severity == "warning");
        report.Ok = report.ErrorCount == 0;
        return report;
    }

    private static List<ColliderPart> Collect(
        CadDocument document,
        CadClassificationFilter? classification,
        CadValidationReport report)
    {
        var cache = new CadModelEvaluator().Evaluate(document);
        var consumed = CadConsumedOperands.Collect(document);
        var parts = new List<ColliderPart>();
        foreach (var entity in document.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (!entity.Visible)
                continue;
            if (entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase))
                continue;
            if (CadMannequin.Is(entity))
                continue;
            if (classification is { IsEmpty: false }
                && !CadClassificationQuery.Matches(document, entity, classification))
                continue;
            if (!ExpectsCollider(entity))
                continue;
            var mesh = MeshOf(entity, cache);
            if (mesh is not { TriangleCount: > 0 })
            {
                report.Issues.Add(Issue(
                    "error",
                    "missingCollider",
                    $"'{NameOf(entity)}' has no collider mesh.",
                    entity));
                continue;
            }

            parts.Add(new ColliderPart(entity, mesh, BoundsOf(mesh)));
        }

        return parts;
    }

    private static void CheckPart(ColliderPart part, CadValidationReport report)
    {
        var name = NameOf(part.Entity);
        var degenerate = 0;
        for (var i = 0; i + 2 < part.Mesh.Indices.Count; i += 3)
        {
            var a = part.Mesh.Vertices[part.Mesh.Indices[i]];
            var b = part.Mesh.Vertices[part.Mesh.Indices[i + 1]];
            var c = part.Mesh.Vertices[part.Mesh.Indices[i + 2]];
            if (Vector3.Cross(b - a, c - a).Length() * 0.5f < 1e-12f)
                degenerate++;
        }

        if (degenerate > 0)
        {
            report.Issues.Add(Issue(
                "warning",
                "degenerateTriangle",
                $"'{name}' has {degenerate} degenerate triangle(s).",
                part.Entity));
        }

        var signed = CadMeshMeasure.SignedVolume(part.Mesh);
        var volume = MathF.Abs(signed);
        if (volume < OverlapVolumeToleranceM3)
        {
            report.Issues.Add(Issue(
                "error",
                "emptyVolume",
                $"'{name}' has no measurable solid volume.",
                part.Entity));
        }
        else if (signed < 0f)
        {
            report.Issues.Add(Issue(
                "warning",
                "invertedWinding",
                $"'{name}' has inward triangle winding.",
                part.Entity));
        }

        var boundary = part.Mesh.FindBoundaryEdges().Count;
        if (boundary > 0)
        {
            report.Issues.Add(Issue(
                "warning",
                "openMesh",
                $"'{name}' is an open collider with {boundary} boundary edge(s).",
                part.Entity));
        }
    }

    private static void CheckPairs(List<ColliderPart> parts, CadValidationReport report)
    {
        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
            {
                var left = parts[i];
                var right = parts[j];
                if (AllowedContact(left.Entity, right.Entity))
                    continue;
                if (!Overlaps(left.Bounds, right.Bounds, ContactToleranceMeters))
                    continue;
                if (!TryOverlapVolume(left, right, out var overlap) || overlap <= OverlapVolumeToleranceM3)
                    continue;
                report.Issues.Add(new CadValidationIssue
                {
                    Severity = "error",
                    Code = "intersection",
                    Name = NameOf(left.Entity),
                    OtherName = NameOf(right.Entity),
                    OverlapVolumeM3 = overlap,
                    Message =
                        $"'{NameOf(left.Entity)}' intersects '{NameOf(right.Entity)}' by {overlap:G6} m³.",
                });
            }
        }
    }

    private static bool TryOverlapVolume(ColliderPart left, ColliderPart right, out float overlap)
    {
        overlap = 0f;
        if (left.Mesh.TriangleCount <= 96 && right.Mesh.TriangleCount <= 96)
        {
            var hit = CadMeshCsg.Apply(left.Mesh, right.Mesh, MeshBooleanKind.Intersection);
            overlap = hit.TriangleCount == 0 ? 0f : CadMeshMeasure.Volume(hit);
            return overlap > OverlapVolumeToleranceM3;
        }

        if (!MeshesCross(left.Mesh, right.Mesh)
            && !HasInteriorPoint(left.Mesh, right.Mesh)
            && !HasInteriorPoint(right.Mesh, left.Mesh))
            return false;

        // Thin articulated panels can share an edge while their bounds overlap substantially.
        if (SceneBridge.Tessellation.CadMeshCsg.TryIntersectionVolume(left.Mesh, right.Mesh, out overlap))
            return overlap > OverlapVolumeToleranceM3;

        overlap = MathF.Max(OverlapBoxVolume(left.Bounds, right.Bounds), OverlapVolumeToleranceM3 * 2f);
        return overlap > OverlapVolumeToleranceM3;
    }

    private static bool MeshesCross(EditableMesh left, EditableMesh right)
    {
        for (var i = 0; i + 2 < left.Indices.Count; i += 3)
        {
            var a0 = left.Vertices[left.Indices[i]];
            var a1 = left.Vertices[left.Indices[i + 1]];
            var a2 = left.Vertices[left.Indices[i + 2]];
            for (var j = 0; j + 2 < right.Indices.Count; j += 3)
            {
                var b0 = right.Vertices[right.Indices[j]];
                var b1 = right.Vertices[right.Indices[j + 1]];
                var b2 = right.Vertices[right.Indices[j + 2]];
                if (!TriangleBoundsOverlap(a0, a1, a2, b0, b1, b2))
                    continue;
                if (TrianglesCross(a0, a1, a2, b0, b1, b2))
                    return true;
            }
        }

        return false;
    }

    private static bool HasInteriorPoint(EditableMesh sample, EditableMesh solid)
    {
        foreach (var point in sample.Vertices)
        {
            if (IsInterior(solid, point))
                return true;
        }

        for (var i = 0; i + 2 < sample.Indices.Count; i += 3)
        {
            var centroid = (sample.Vertices[sample.Indices[i]]
                + sample.Vertices[sample.Indices[i + 1]]
                + sample.Vertices[sample.Indices[i + 2]]) / 3f;
            if (IsInterior(solid, centroid))
                return true;
        }

        return false;
    }

    private static bool IsInterior(EditableMesh mesh, Vector3 point) =>
        CadMeshCsg.ContainsPoint(mesh, point) && DistanceToMesh(mesh, point) > ContactToleranceMeters;

    private static float DistanceToMesh(EditableMesh mesh, Vector3 point)
    {
        var best = float.PositiveInfinity;
        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            var distance = DistanceToTriangle(
                point,
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]]);
            if (distance < best)
                best = distance;
        }

        return best;
    }

    private static float DistanceToTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c) =>
        (point - ClosestPointOnTriangle(point, a, b, c)).Length();

    private static Vector3 ClosestPointOnTriangle(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a;
        var ac = c - a;
        var d1 = Vector3.Dot(ab, point - a);
        var d2 = Vector3.Dot(ac, point - a);
        if (TryClosestVertex(point, a, b, c, ab, ac, d1, d2, out var vertex))
            return vertex;
        if (TryClosestEdge(a, b, c, ab, ac, d1, d2, point, out var edge))
            return edge;
        return ClosestFacePoint(a, ab, ac, d1, d2, point, b, c);
    }

    private static bool TryClosestVertex(
        Vector3 point,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 ab,
        Vector3 ac,
        float d1,
        float d2,
        out Vector3 closest)
    {
        closest = a;
        if (d1 <= 0f && d2 <= 0f)
            return true;
        var d3 = Vector3.Dot(ab, point - b);
        var d4 = Vector3.Dot(ac, point - b);
        if (d3 >= 0f && d4 <= d3)
        {
            closest = b;
            return true;
        }

        var d5 = Vector3.Dot(ab, point - c);
        var d6 = Vector3.Dot(ac, point - c);
        if (d6 >= 0f && d5 <= d6)
        {
            closest = c;
            return true;
        }

        return false;
    }

    private static bool TryClosestEdge(
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 ab,
        Vector3 ac,
        float d1,
        float d2,
        Vector3 point,
        out Vector3 closest)
    {
        closest = a;
        var d3 = Vector3.Dot(ab, point - b);
        var d4 = Vector3.Dot(ac, point - b);
        var vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f)
        {
            closest = a + ab * (d1 / (d1 - d3));
            return true;
        }

        var d5 = Vector3.Dot(ab, point - c);
        var d6 = Vector3.Dot(ac, point - c);
        var vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f)
        {
            closest = a + ac * (d2 / (d2 - d6));
            return true;
        }

        var va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
        {
            closest = b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            return true;
        }

        return false;
    }

    private static Vector3 ClosestFacePoint(
        Vector3 a,
        Vector3 ab,
        Vector3 ac,
        float d1,
        float d2,
        Vector3 point,
        Vector3 b,
        Vector3 c)
    {
        var d3 = Vector3.Dot(ab, point - b);
        var d4 = Vector3.Dot(ac, point - b);
        var d5 = Vector3.Dot(ab, point - c);
        var d6 = Vector3.Dot(ac, point - c);
        var va = d3 * d6 - d5 * d4;
        var vb = d5 * d2 - d1 * d6;
        var vc = d1 * d4 - d3 * d2;
        var denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    private static bool TriangleBoundsOverlap(
        Vector3 a0, Vector3 a1, Vector3 a2,
        Vector3 b0, Vector3 b1, Vector3 b2)
    {
        var aMin = Vector3.Min(a0, Vector3.Min(a1, a2));
        var aMax = Vector3.Max(a0, Vector3.Max(a1, a2));
        var bMin = Vector3.Min(b0, Vector3.Min(b1, b2));
        var bMax = Vector3.Max(b0, Vector3.Max(b1, b2));
        return Overlaps((aMin, aMax), (bMin, bMax), ContactToleranceMeters);
    }

    private static bool TrianglesCross(
        Vector3 a0, Vector3 a1, Vector3 a2,
        Vector3 b0, Vector3 b1, Vector3 b2)
    {
        var n1 = Vector3.Cross(a1 - a0, a2 - a0);
        var n2 = Vector3.Cross(b1 - b0, b2 - b0);
        if (n1.LengthSquared() < 1e-16f || n2.LengthSquared() < 1e-16f)
            return false;

        var d1 = PlaneDistances(n1, a0, b0, b1, b2);
        if (SameSide(d1))
            return false;
        var d2 = PlaneDistances(n2, b0, a0, a1, a2);
        if (SameSide(d2))
            return false;
        if (MathF.Abs(d1.X) <= ContactToleranceMeters
            && MathF.Abs(d1.Y) <= ContactToleranceMeters
            && MathF.Abs(d1.Z) <= ContactToleranceMeters)
            return false;

        var direction = Vector3.Cross(n1, n2);
        if (direction.LengthSquared() < 1e-16f)
            return false;

        if (!Interval(a0, a1, a2, d2, direction, out var aMin, out var aMax)
            || !Interval(b0, b1, b2, d1, direction, out var bMin, out var bMax))
            return false;

        var overlap = MathF.Min(aMax, bMax) - MathF.Max(aMin, bMin);
        return overlap > ContactToleranceMeters;
    }

    private static Vector3 PlaneDistances(Vector3 normal, Vector3 origin, Vector3 p0, Vector3 p1, Vector3 p2) =>
        new(
            Vector3.Dot(normal, p0 - origin),
            Vector3.Dot(normal, p1 - origin),
            Vector3.Dot(normal, p2 - origin));

    private static bool SameSide(Vector3 distances) =>
        (distances.X > ContactToleranceMeters && distances.Y > ContactToleranceMeters && distances.Z > ContactToleranceMeters)
        || (distances.X < -ContactToleranceMeters && distances.Y < -ContactToleranceMeters && distances.Z < -ContactToleranceMeters);

    private static bool Interval(
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 distances,
        Vector3 direction,
        out float min,
        out float max)
    {
        min = 0f;
        max = 0f;
        Span<float> hits = stackalloc float[3];
        var count = 0;
        AddEdgeHit(p0, p1, distances.X, distances.Y, direction, hits, ref count);
        AddEdgeHit(p1, p2, distances.Y, distances.Z, direction, hits, ref count);
        AddEdgeHit(p2, p0, distances.Z, distances.X, direction, hits, ref count);
        if (count < 2)
            return false;
        min = MathF.Min(hits[0], hits[1]);
        max = MathF.Max(hits[0], hits[1]);
        if (count == 3)
        {
            min = MathF.Min(min, hits[2]);
            max = MathF.Max(max, hits[2]);
        }

        return true;
    }

    private static void AddEdgeHit(
        Vector3 from,
        Vector3 to,
        float fromDistance,
        float toDistance,
        Vector3 direction,
        Span<float> hits,
        ref int count)
    {
        if (count >= 3)
            return;
        if (fromDistance * toDistance > 0f)
            return;
        if (MathF.Abs(fromDistance) <= 1e-8f && MathF.Abs(toDistance) <= 1e-8f)
            return;
        var t = fromDistance / (fromDistance - toDistance);
        var point = from + (to - from) * t;
        hits[count++] = Vector3.Dot(direction, point);
    }

    private static float OverlapBoxVolume((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b)
    {
        var dx = MathF.Min(a.Max.X, b.Max.X) - MathF.Max(a.Min.X, b.Min.X);
        var dy = MathF.Min(a.Max.Y, b.Max.Y) - MathF.Max(a.Min.Y, b.Min.Y);
        var dz = MathF.Min(a.Max.Z, b.Max.Z) - MathF.Max(a.Min.Z, b.Min.Z);
        if (dx <= 0f || dy <= 0f || dz <= 0f)
            return 0f;
        return dx * dy * dz;
    }

    private static bool AllowedContact(CadEntity a, CadEntity b)
    {
        if (a.HostWallId is { } hostA && hostA == b.Id)
            return true;
        if (b.HostWallId is { } hostB && hostB == a.Id)
            return true;
        return false;
    }

    private static bool ExpectsCollider(CadEntity entity)
    {
        var kind = entity.Kind.ToLowerInvariant();
        return kind is "box" or "cylinder" or "sphere" or "cone" or "wedge" or "mesh"
            or "boolean" or "meshfromsolid" or "wall" or "opening" or "elevator"
            or "weld" or "connect" or "symmetry" or "split"
            or "extrude" or "revolve" or "hole" or "fillet" or "chamfer"
            or "sweep" or "loft" or "shell";
    }

    private static EditableMesh? MeshOf(CadEntity entity, CadEvaluationCache cache)
    {
        if (cache.CadMeshes.TryGetValue(entity.Id, out var evaluated) && evaluated.TriangleCount > 0)
            return evaluated;
        return CadEntityTessellator.TryTessellate(entity);
    }

    private static (Vector3 Min, Vector3 Max) BoundsOf(EditableMesh mesh)
    {
        var min = mesh.Vertices[0];
        var max = mesh.Vertices[0];
        foreach (var vertex in mesh.Vertices)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }

        return (min, max);
    }

    private static bool Overlaps(
        (Vector3 Min, Vector3 Max) a,
        (Vector3 Min, Vector3 Max) b,
        float tolerance) =>
        a.Min.X <= b.Max.X + tolerance && a.Max.X + tolerance >= b.Min.X
        && a.Min.Y <= b.Max.Y + tolerance && a.Max.Y + tolerance >= b.Min.Y
        && a.Min.Z <= b.Max.Z + tolerance && a.Max.Z + tolerance >= b.Min.Z;

    private static CadValidationIssue Issue(string severity, string code, string message, CadEntity entity) =>
        new()
        {
            Severity = severity,
            Code = code,
            Message = message,
            Name = NameOf(entity),
        };

    private static string NameOf(CadEntity entity) => entity.Name ?? entity.Kind;

    private readonly record struct ColliderPart(
        CadEntity Entity,
        EditableMesh Mesh,
        (Vector3 Min, Vector3 Max) Bounds);
}
