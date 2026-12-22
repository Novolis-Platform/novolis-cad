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
        var consumed = OperandIds(document);
        var parts = new List<ColliderPart>();
        foreach (var entity in document.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase))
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
                var hit = CadMeshCsg.Apply(left.Mesh, right.Mesh, MeshBooleanKind.Intersection);
                var overlap = hit.TriangleCount == 0 ? 0f : CadMeshMeasure.Volume(hit);
                if (overlap <= OverlapVolumeToleranceM3)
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
            or "extrude" or "revolve" or "hole" or "fillet" or "chamfer";
    }

    private static EditableMesh? MeshOf(CadEntity entity, CadEvaluationCache cache)
    {
        if (cache.CadMeshes.TryGetValue(entity.Id, out var evaluated) && evaluated.TriangleCount > 0)
            return evaluated;
        return CadEntityTessellator.TryTessellate(entity);
    }

    private static HashSet<Guid> OperandIds(CadDocument document)
    {
        var ids = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            if (!entity.Kind.Equals("boolean", StringComparison.OrdinalIgnoreCase))
                continue;
            if ((entity.TargetId ?? entity.LeftId) is { } left)
                ids.Add(left);
            if ((entity.CutterId ?? entity.RightId) is { } right)
                ids.Add(right);
        }

        return ids;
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
