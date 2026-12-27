using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge;

/// <summary>Rebuilds analytic solids and history features into evaluated CAD meshes.</summary>
public static class CadFeatureRebuild
{
    private static readonly object CacheGate = new();
    private static CadDocument? CachedDocument;
    private static int CachedStamp;
    private static Dictionary<Guid, EditableMesh>? CachedMeshes;

    public static Dictionary<Guid, EditableMesh> Evaluate(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var stamp = CadDocumentStamp.Compute(document);
        lock (CacheGate)
        {
            if (ReferenceEquals(CachedDocument, document) && CachedStamp == stamp && CachedMeshes is not null)
                return CachedMeshes;
        }

        var meshes = EvaluateUncached(document);
        lock (CacheGate)
        {
            CachedDocument = document;
            CachedStamp = stamp;
            CachedMeshes = meshes;
        }

        return meshes;
    }

    private static Dictionary<Guid, EditableMesh> EvaluateUncached(CadDocument document)
    {
        var meshes = new Dictionary<Guid, EditableMesh>();
        var byId = document.Entities.ToDictionary(e => e.Id);
        foreach (var entity in Order(document.Entities))
        {
            var kind = CadFeatureKinds.Normalize(entity.Kind);
            if (TryGenerator(entity, kind, document, byId, meshes))
                continue;
            var tess = CadMannequin.Is(entity)
                ? CadMannequinMesh.Tessellate(entity)
                : CadSolidTessellator.TryTessellate(entity);
            if (tess is not null)
                meshes[entity.Id] = tess;
        }

        return meshes;
    }

    public static List<CadEntity> Order(IReadOnlyList<CadEntity> entities)
    {
        var byId = entities.ToDictionary(e => e.Id);
        var isGenerator = new HashSet<Guid>();
        var deps = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var entity in entities)
        {
            var kind = CadFeatureKinds.Normalize(entity.Kind);
            if (!CadFeatureKinds.IsGenerator(kind))
                continue;
            isGenerator.Add(entity.Id);
            var set = new HashSet<Guid>();
            void Add(Guid? id)
            {
                if (id is { } g && byId.ContainsKey(g))
                    set.Add(g);
            }

            if (kind is "boolean")
            {
                Add(entity.TargetId ?? entity.LeftId);
                Add(entity.CutterId ?? entity.RightId);
            }
            else if (kind is "symmetry" or "split")
            {
                Add(entity.SourceId ?? entity.PrototypeId ?? entity.LeftId);
            }
            else if (kind is "connect" && entity.MemberIds is not null)
            {
                foreach (var mid in entity.MemberIds)
                    Add(mid);
            }
            else if (kind is CadFeatureKinds.Extrude or CadFeatureKinds.Revolve)
            {
                Add(entity.SourceId);
                if (CadFeatureKinds.IsCut(entity))
                    Add(entity.TargetId ?? entity.LeftId);
            }
            else if (kind == CadFeatureKinds.Sweep)
            {
                Add(entity.SourceId);
                Add(entity.TargetId);
                if (CadFeatureKinds.IsCut(entity))
                    Add(entity.LeftId);
            }
            else if (kind == CadFeatureKinds.Loft)
            {
                if (entity.MemberIds is { } members)
                {
                    foreach (var member in members)
                        Add(member);
                }
                Add(entity.SourceId);
                Add(entity.TargetId);
                if (CadFeatureKinds.IsCut(entity))
                    Add(entity.LeftId);
            }
            else if (kind is CadFeatureKinds.Hole or CadFeatureKinds.Fillet or CadFeatureKinds.Chamfer or CadFeatureKinds.Shell)
            {
                Add(entity.TargetId ?? entity.LeftId ?? entity.SourceId);
            }

            deps[entity.Id] = set;
        }

        var ordered = new List<CadEntity>(entities.Count);
        foreach (var entity in entities)
        {
            if (!isGenerator.Contains(entity.Id))
                ordered.Add(entity);
        }

        var pending = entities.Where(e => isGenerator.Contains(e.Id)).ToList();
        var done = new HashSet<Guid>(ordered.Select(e => e.Id));
        while (pending.Count > 0)
        {
            var progressed = false;
            for (var i = 0; i < pending.Count; i++)
            {
                var e = pending[i];
                if (!deps[e.Id].All(d => done.Contains(d) || !isGenerator.Contains(d)))
                    continue;
                ordered.Add(e);
                done.Add(e.Id);
                pending.RemoveAt(i);
                progressed = true;
                break;
            }

            if (!progressed)
            {
                ordered.AddRange(pending);
                break;
            }
        }

        return ordered;
    }

    private static bool TryGenerator(
        CadEntity entity,
        string kind,
        CadDocument document,
        Dictionary<Guid, CadEntity> byId,
        Dictionary<Guid, EditableMesh> meshes)
    {
        return kind switch
        {
            "boolean" => Boolean(entity, meshes),
            "symmetry" => Symmetry(entity, meshes),
            "split" => Split(entity, meshes),
            "connect" => Connect(entity, meshes),
            CadFeatureKinds.Extrude => Extrude(entity, document, byId, meshes),
            CadFeatureKinds.Revolve => Revolve(entity, document, byId, meshes),
            CadFeatureKinds.Hole => Hole(entity, byId, meshes),
            CadFeatureKinds.Fillet => Dress(entity, byId, meshes, fillet: true),
            CadFeatureKinds.Chamfer => Dress(entity, byId, meshes, fillet: false),
            CadFeatureKinds.Sweep => Sweep(entity, document, byId, meshes),
            CadFeatureKinds.Loft => Loft(entity, document, byId, meshes),
            CadFeatureKinds.Shell => Shell(entity, byId, meshes),
            _ => false,
        };
    }

    private static bool Boolean(CadEntity entity, Dictionary<Guid, EditableMesh> meshes)
    {
        var leftId = entity.TargetId ?? entity.LeftId;
        var rightId = entity.CutterId ?? entity.RightId;
        if (leftId is null || rightId is null)
            return true;
        if (!meshes.TryGetValue(leftId.Value, out var left) || !meshes.TryGetValue(rightId.Value, out var right))
            return true;
        var op = CadFeatureKinds.Normalize(entity.Operation) switch
        {
            "subtract" or "difference" => MeshBooleanKind.Difference,
            "intersect" or "intersection" => MeshBooleanKind.Intersection,
            _ => MeshBooleanKind.Union,
        };
        meshes[entity.Id] = CadMeshCsg.Apply(left, right, op);
        return true;
    }

    private static bool Symmetry(CadEntity entity, Dictionary<Guid, EditableMesh> meshes)
    {
        var sourceId = entity.SourceId ?? entity.PrototypeId;
        if (sourceId is null || !meshes.TryGetValue(sourceId.Value, out var source))
            return true;
        var plane = ResolvePlane(entity);
        var mirrored = source.Mirror(plane);
        if (entity.MergeAtPlane)
        {
            var fused = MeshBoolean.Concat(source, mirrored);
            if (entity.MergeTolerance > 0)
                MeshWeld.Apply(fused, new WeldOptions(entity.MergeTolerance));
            meshes[entity.Id] = fused;
        }
        else
            meshes[entity.Id] = MeshBoolean.Concat(source, mirrored);
        return true;
    }

    private static bool Split(CadEntity entity, Dictionary<Guid, EditableMesh> meshes)
    {
        var sourceId = entity.SourceId ?? entity.LeftId;
        if (sourceId is null || !meshes.TryGetValue(sourceId.Value, out var source))
            return true;
        meshes[entity.Id] = MeshPlaneSplit.Split(source, ResolvePlane(entity)).Positive;
        return true;
    }

    private static bool Connect(CadEntity entity, Dictionary<Guid, EditableMesh> meshes)
    {
        var mode = CadFeatureKinds.Normalize(entity.Mode);
        if (mode is "group" or "")
            return true;
        EditableMesh? acc = null;
        if (entity.MemberIds is not null)
        {
            foreach (var id in entity.MemberIds)
            {
                if (!meshes.TryGetValue(id, out var member))
                    continue;
                acc = acc is null ? member.Clone() : MeshBoolean.Concat(acc, member);
            }
        }

        if (acc is not null && mode is "fusesolid")
            MeshWeld.Apply(acc, new WeldOptions(entity.TouchEpsilonMeters ?? 1e-4f));
        if (acc is not null)
            meshes[entity.Id] = acc;
        return true;
    }

    private static bool Extrude(
        CadEntity entity,
        CadDocument document,
        Dictionary<Guid, CadEntity> byId,
        Dictionary<Guid, EditableMesh> meshes)
    {
        if (entity.SourceId is not { } sketchId || !byId.TryGetValue(sketchId, out var sketch))
            return true;
        if (!CadSketchProfile.TryGetClosedRing(document, sketch, out var ring))
            return true;
        var frame = CadSketchFrame.FromSketch(sketch);
        var reverse = entity.Height < 0f;
        var height = MathF.Abs(entity.Height) > 1e-8f ? MathF.Abs(entity.Height) : 0.01f;
        var end = entity.Operation ?? "blind";
        var targetId = entity.TargetId ?? entity.LeftId;
        EditableMesh? target = null;
        if (targetId is { } tid)
            meshes.TryGetValue(tid, out target);
        var axis = reverse ? -frame.Normal : frame.Normal;
        if (CadFeatureKinds.Normalize(end) is "throughall" && target is not null)
            height = Span(target, axis) + 4e-4f;
        IReadOnlyList<Vector3> profile = ring;
        var direction = axis;
        if (CadFeatureKinds.IsCut(entity))
        {
            const float overshoot = 2e-4f;
            profile = ring.Select(p => p + axis * overshoot).ToList();
            direction = -axis;
            height += overshoot * 2f;
        }

        var prism = CadFeatureTessellator.Extrude(profile, direction, height, end);
        if (!CadFeatureKinds.IsCut(entity))
        {
            meshes[entity.Id] = prism;
            return true;
        }

        if (target is null)
        {
            meshes[entity.Id] = prism;
            return true;
        }

        meshes[entity.Id] = CadMeshCsg.Apply(target, prism, MeshBooleanKind.Difference);
        return true;
    }

    private static bool Revolve(
        CadEntity entity,
        CadDocument document,
        Dictionary<Guid, CadEntity> byId,
        Dictionary<Guid, EditableMesh> meshes)
    {
        if (entity.SourceId is not { } sketchId || !byId.TryGetValue(sketchId, out var sketch))
            return true;
        if (!CadSketchProfile.TryGetClosedRing(document, sketch, out var ring))
            return true;
        var origin = entity.Center is { Length: >= 3 } ? CadVec.To(entity.Center) : CadSketchFrame.FromSketch(sketch).Origin;
        var axis = entity.Axis is { Length: >= 3 } ? CadVec.To(entity.Axis) : Vector3.UnitY;
        var radians = entity.EndAngle != 0f ? entity.EndAngle : (entity.Height > 0f ? entity.Height * MathF.PI / 180f : MathF.PI * 2f);
        var solid = CadFeatureTessellator.Revolve(ring, origin, axis, radians);
        if (!CadFeatureKinds.IsCut(entity))
        {
            meshes[entity.Id] = solid;
            return true;
        }

        var targetId = entity.TargetId ?? entity.LeftId;
        if (targetId is null || !meshes.TryGetValue(targetId.Value, out var target))
        {
            meshes[entity.Id] = solid;
            return true;
        }

        meshes[entity.Id] = CadMeshCsg.Apply(target, solid, MeshBooleanKind.Difference);
        return true;
    }

    private static bool Sweep(
        CadEntity entity,
        CadDocument document,
        Dictionary<Guid, CadEntity> byId,
        Dictionary<Guid, EditableMesh> meshes)
    {
        if (entity.SourceId is not { } profileId || !byId.TryGetValue(profileId, out var profileEntity))
            return true;
        if (!TryProfile(document, profileEntity, out var profile))
            return true;
        if (!TryPath(entity, byId, out var path))
            return true;
        var tool = CadFeatureTessellator.Sweep(profile, path);
        if (tool.TriangleCount == 0)
            return true;
        meshes[entity.Id] = FinishBossOrCut(entity, tool, meshes, entity.LeftId);
        return true;
    }

    private static bool Loft(
        CadEntity entity,
        CadDocument document,
        Dictionary<Guid, CadEntity> byId,
        Dictionary<Guid, EditableMesh> meshes)
    {
        var profiles = new List<IReadOnlyList<Vector3>>();
        foreach (var id in LoftProfileIds(entity))
        {
            if (!byId.TryGetValue(id, out var profileEntity))
                continue;
            if (TryProfile(document, profileEntity, out var profile))
                profiles.Add(profile);
        }

        if (profiles.Count < 2)
            return true;
        var tool = CadFeatureTessellator.Loft(profiles);
        if (tool.TriangleCount == 0)
            return true;
        meshes[entity.Id] = FinishBossOrCut(entity, tool, meshes, entity.LeftId);
        return true;
    }

    private static bool Shell(CadEntity entity, Dictionary<Guid, CadEntity> byId, Dictionary<Guid, EditableMesh> meshes)
    {
        var targetId = entity.TargetId ?? entity.LeftId ?? entity.SourceId;
        if (targetId is null || !meshes.TryGetValue(targetId.Value, out var target))
            return true;
        var thickness = entity.Thickness > 1e-5f ? entity.Thickness : 0.01f;
        var inner = CadFeatureTessellator.OffsetInward(target, thickness);
        try
        {
            meshes[entity.Id] = CadMeshCsg.Apply(target, inner, MeshBooleanKind.Difference);
        }
        catch
        {
            meshes[entity.Id] = inner;
        }

        _ = byId;
        return true;
    }

    private static EditableMesh FinishBossOrCut(
        CadEntity entity,
        EditableMesh tool,
        Dictionary<Guid, EditableMesh> meshes,
        Guid? cutTarget)
    {
        if (!CadFeatureKinds.IsCut(entity) || cutTarget is not { } targetId)
            return tool;
        if (!meshes.TryGetValue(targetId, out var target))
            return tool;
        return CadMeshCsg.Apply(target, tool, MeshBooleanKind.Difference);
    }

    private static bool TryProfile(CadDocument document, CadEntity entity, out List<Vector3> profile)
    {
        if (CadSketchProfile.TryGetClosedRing(document, entity, out profile))
            return true;
        return CadSketchProfile.TryRingFromEntity(entity, out profile);
    }

    private static IEnumerable<Guid> LoftProfileIds(CadEntity entity)
    {
        if (entity.MemberIds is { Count: > 0 })
            return entity.MemberIds;
        var ids = new List<Guid>();
        if (entity.SourceId is { } source)
            ids.Add(source);
        if (entity.TargetId is { } target && target != entity.SourceId)
            ids.Add(target);
        return ids;
    }

    private static bool TryPath(
        CadEntity sweep,
        Dictionary<Guid, CadEntity> byId,
        out List<Vector3> path)
    {
        path = [];
        if (sweep.Points is { Count: >= 2 })
        {
            foreach (var point in sweep.Points)
                path.Add(CadVec.To(point));
            return true;
        }

        if (sweep.TargetId is not { } pathId || !byId.TryGetValue(pathId, out var pathEntity))
            return false;
        if (pathEntity.Points is { Count: >= 2 })
        {
            foreach (var point in pathEntity.Points)
                path.Add(CadVec.To(point));
            return true;
        }

        if (pathEntity.FitPoints is { Count: >= 2 })
        {
            foreach (var point in pathEntity.FitPoints)
                path.Add(CadVec.To(point));
            return true;
        }

        if (pathEntity.A is { Length: >= 3 } && pathEntity.B is { Length: >= 3 })
        {
            path.Add(CadVec.To(pathEntity.A));
            path.Add(CadVec.To(pathEntity.B));
            return true;
        }

        return false;
    }

    private static bool Hole(CadEntity entity, Dictionary<Guid, CadEntity> byId, Dictionary<Guid, EditableMesh> meshes)
    {
        var targetId = entity.TargetId ?? entity.LeftId;
        if (targetId is null || !meshes.TryGetValue(targetId.Value, out var target))
            return true;
        var center = entity.Center is { Length: >= 3 } ? CadVec.To(entity.Center) : Vector3.Zero;
        var normal = entity.Normal is { Length: >= 3 } ? CadVec.To(entity.Normal) : Vector3.UnitY;
        var depth = CadFeatureKinds.Normalize(entity.Mode) is "through" || entity.Height <= 0f ? 0f : entity.Height;
        var cutter = CadFeatureTessellator.HoleCutter(center, normal, entity.Radius, depth, target);
        meshes[entity.Id] = CadMeshCsg.Apply(target, cutter, MeshBooleanKind.Difference);
        _ = byId;
        return true;
    }

    private static bool Dress(CadEntity entity, Dictionary<Guid, CadEntity> byId, Dictionary<Guid, EditableMesh> meshes, bool fillet)
    {
        var targetId = entity.TargetId ?? entity.SourceId ?? entity.LeftId;
        if (targetId is null || !byId.TryGetValue(targetId.Value, out var target) || !meshes.TryGetValue(targetId.Value, out var source))
            return true;
        meshes[entity.Id] = fillet
            ? CadFeatureTessellator.Fillet(ResolveAnalytic(target, byId, meshes), source, entity.Radius)
            : CadFeatureTessellator.Chamfer(ResolveAnalytic(target, byId, meshes), source, entity.Thickness > 0f ? entity.Thickness : entity.Radius);
        return true;
    }

    private static CadEntity ResolveAnalytic(CadEntity target, Dictionary<Guid, CadEntity> byId, Dictionary<Guid, EditableMesh> meshes)
    {
        var current = target;
        for (var i = 0; i < 16; i++)
        {
            if (CadFeatureKinds.Normalize(current.Kind) is "box" or "cylinder")
                return current;
            var nextId = current.TargetId ?? current.SourceId ?? current.LeftId;
            if (nextId is null || !byId.TryGetValue(nextId.Value, out var next))
                break;
            current = next;
        }

        _ = meshes;
        return target;
    }

    private static Plane ResolvePlane(CadEntity entity)
    {
        var n = entity.Normal is { Length: >= 3 }
            ? Vector3.Normalize(CadVec.To(entity.Normal))
            : Vector3.UnitX;
        var p = entity.PlanePoint is { Length: >= 3 }
            ? CadVec.To(entity.PlanePoint)
            : entity.Center is { Length: >= 3 }
                ? CadVec.To(entity.Center)
                : Vector3.Zero;
        return new Plane(n, -Vector3.Dot(n, p));
    }

    private static float Span(EditableMesh mesh, Vector3 axis)
    {
        var n = axis.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(axis);
        if (mesh.VertexCount == 0)
            return 0.01f;
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var v in mesh.Vertices)
        {
            var t = Vector3.Dot(v, n);
            min = MathF.Min(min, t);
            max = MathF.Max(max, t);
        }

        return MathF.Max(max - min, 1e-4f);
    }
}
