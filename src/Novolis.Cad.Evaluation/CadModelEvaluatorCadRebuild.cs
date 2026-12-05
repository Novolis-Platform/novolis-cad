using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

internal static class CadModelEvaluatorCadRebuild
{
    public static bool TryEvaluateGenerator(
        CadModelEvaluator evaluator,
        CadEntity entity,
        string kind,
        Dictionary<Guid, CadEntity> byId,
        CadEvaluationCache cache)
    {
        return kind switch
        {
            "boolean" => TryBoolean(evaluator, entity, byId, cache),
            "symmetry" => TrySymmetry(evaluator, entity, byId, cache),
            "split" => TrySplit(evaluator, entity, byId, cache),
            "connect" => TryConnect(evaluator, entity, byId, cache),
            _ => false,
        };
    }

    private static bool TryBoolean(
        CadModelEvaluator evaluator,
        CadEntity entity,
        Dictionary<Guid, CadEntity> byId,
        CadEvaluationCache cache)
    {
        var leftId = entity.TargetId ?? entity.LeftId;
        var rightId = entity.CutterId ?? entity.RightId;
        if (leftId is null || rightId is null)
            return true;
        if (!evaluator.TryResolveMeshPublic(byId, leftId.Value, out var left)
            || !evaluator.TryResolveMeshPublic(byId, rightId.Value, out var right))
            return true;
        var op = (entity.Operation ?? "union").ToLowerInvariant() switch
        {
            "subtract" or "difference" => MeshBooleanKind.Difference,
            "intersect" or "intersection" => MeshBooleanKind.Intersection,
            _ => MeshBooleanKind.Union,
        };
        cache.CadMeshes[entity.Id] = MeshBoolean.ApplySolid(left!, right!, op);
        return true;
    }

    private static bool TrySymmetry(
        CadModelEvaluator evaluator,
        CadEntity entity,
        Dictionary<Guid, CadEntity> byId,
        CadEvaluationCache cache)
    {
        var sourceId = entity.SourceId ?? entity.PrototypeId;
        if (sourceId is null || !evaluator.TryResolveMeshPublic(byId, sourceId.Value, out var source))
            return true;
        var plane = CadModelEvaluator.ResolvePlanePublic(entity);
        var mirrored = source!.Mirror(plane);
        if (entity.MergeAtPlane)
        {
            var fused = MeshBoolean.Concat(source, mirrored);
            if (entity.MergeTolerance > 0)
                MeshWeld.Apply(fused, new WeldOptions(entity.MergeTolerance));
            cache.CadMeshes[entity.Id] = fused;
        }
        else
            cache.CadMeshes[entity.Id] = MeshBoolean.Concat(source, mirrored);
        return true;
    }

    private static bool TrySplit(
        CadModelEvaluator evaluator,
        CadEntity entity,
        Dictionary<Guid, CadEntity> byId,
        CadEvaluationCache cache)
    {
        var sourceId = entity.SourceId ?? entity.LeftId;
        if (sourceId is null || !evaluator.TryResolveMeshPublic(byId, sourceId.Value, out var source))
            return true;
        var plane = CadModelEvaluator.ResolvePlanePublic(entity);
        var split = MeshPlaneSplit.Split(source!, plane);
        cache.CadMeshes[entity.Id] = split.Positive;
        return true;
    }

    private static bool TryConnect(
        CadModelEvaluator evaluator,
        CadEntity entity,
        Dictionary<Guid, CadEntity> byId,
        CadEvaluationCache cache)
    {
        var mode = (entity.Mode ?? "group").ToLowerInvariant();
        if (mode is "group")
            return true;
        var members = evaluator.ResolveMembersPublic(entity, byId);
        if (members.Count == 0)
            return true;
        EditableMesh? acc = null;
        foreach (var m in members)
            acc = acc is null ? m.Clone() : MeshBoolean.Concat(acc, m);

        if (acc is not null && mode is "fusesolid")
            MeshWeld.Apply(acc, new WeldOptions(entity.TouchEpsilonMeters ?? 1e-4f));

        if (acc is not null)
            cache.CadMeshes[entity.Id] = acc;
        return true;
    }
}