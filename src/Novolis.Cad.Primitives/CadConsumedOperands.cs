namespace Novolis.Cad.Primitives;

/// <summary>Entity ids consumed as operands of booleans and history features.</summary>
public static class CadConsumedOperands
{
    public static HashSet<Guid> Collect(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var ids = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            var kind = CadFeatureKinds.Normalize(entity.Kind);
            if (kind is "boolean")
            {
                Add(ids, entity.TargetId ?? entity.LeftId);
                Add(ids, entity.CutterId ?? entity.RightId);
                continue;
            }

            if (kind is CadFeatureKinds.Sweep or CadFeatureKinds.Loft && CadFeatureKinds.IsCut(entity))
            {
                Add(ids, entity.LeftId);
                continue;
            }

            if (CadFeatureKinds.ConsumesTarget(entity))
                Add(ids, entity.TargetId ?? entity.LeftId ?? entity.SourceId);
        }

        return ids;
    }

    private static void Add(HashSet<Guid> ids, Guid? id)
    {
        if (id is { } value)
            ids.Add(value);
    }
}
