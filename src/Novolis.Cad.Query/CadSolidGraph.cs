using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>One snapshot of the reachable workplane solids, in dependency order.</summary>
internal static class CadSolidGraph
{
    internal readonly record struct Node(CadEntity Entity, Guid? Left = null, Guid? Right = null);

    public static List<Node> RequireOrder(CadDocument document, Guid root)
    {
        if (!TryOrder(document, root, out var order, out var error))
            throw new InvalidOperationException(error);
        return order;
    }

    // Validate before mutating anything. A completed dependency is shared, an active one is a cycle.
    public static bool TryOrder(CadDocument document, Guid root, out List<Node> order, out string error)
    {
        order = [];
        error = string.Empty;
        var index = new Dictionary<Guid, CadEntity>(document.Entities.Count);
        foreach (var entity in document.Entities)
        {
            if (index.TryAdd(entity.Id, entity))
                continue;
            error = $"Duplicate entity ID {entity.Id}.";
            return false;
        }

        var active = new HashSet<Guid>();
        var done = new HashSet<Guid>();
        var stack = new Stack<(Guid Id, bool Exit)>();
        stack.Push((root, false));
        while (stack.TryPop(out var visit))
        {
            var id = visit.Id;
            if (done.Contains(id))
                continue;
            if (!index.TryGetValue(id, out var entity) || !CadKinds.IsSolid(entity))
            {
                error = $"Missing or unsupported solid {id}.";
                return false;
            }

            if (!CadKinds.Is(entity, CadEntityKind.Boolean)
                && !CadFeatureKinds.ConsumesTarget(entity)
                && !IsBossFeature(entity))
            {
                order.Add(new Node(entity));
                done.Add(id);
                continue;
            }

            if (IsBossFeature(entity) && !CadFeatureKinds.IsCut(entity))
            {
                order.Add(new Node(entity));
                done.Add(id);
                continue;
            }

            if (CadFeatureKinds.ConsumesTarget(entity)
                || (IsBossFeature(entity) && CadFeatureKinds.IsCut(entity)))
            {
                if (HostId(entity) is not { } host)
                {
                    error = $"Incomplete target on {entity.Kind} {id}.";
                    return false;
                }

                if (visit.Exit)
                {
                    active.Remove(id);
                    done.Add(id);
                    order.Add(new Node(entity, host, null));
                    continue;
                }

                if (!active.Add(id))
                {
                    error = $"Cyclic feature dependency at {id}.";
                    return false;
                }

                stack.Push((id, true));
                stack.Push((host, false));
                continue;
            }

            // Match CadModelEvaluatorCadRebuild's target/cutter precedence.
            if ((entity.TargetId ?? entity.LeftId) is not { } left ||
                (entity.CutterId ?? entity.RightId) is not { } right)
            {
                error = $"Incomplete operands on Boolean {id}.";
                return false;
            }
            if (visit.Exit)
            {
                active.Remove(id);
                done.Add(id);
                order.Add(new Node(entity, left, right));
                continue;
            }
            if (!active.Add(id))
            {
                error = $"Cyclic Boolean dependency at {id}.";
                return false;
            }
            stack.Push((id, true));
            stack.Push((right, false));
            stack.Push((left, false));
        }

        return true;
    }

    private static bool IsBossFeature(CadEntity entity) =>
        CadFeatureKinds.Normalize(entity.Kind) is CadFeatureKinds.Extrude or CadFeatureKinds.Revolve
            or CadFeatureKinds.Sweep or CadFeatureKinds.Loft;

    private static Guid? HostId(CadEntity entity)
    {
        var kind = CadFeatureKinds.Normalize(entity.Kind);
        if (kind is CadFeatureKinds.Sweep or CadFeatureKinds.Loft && CadFeatureKinds.IsCut(entity))
            return entity.LeftId;
        return entity.TargetId ?? entity.LeftId ?? entity.SourceId;
    }
}
