namespace Novolis.Cad.Primitives;

/// <summary>
/// Maps a selection onto remaining drawable roots. Selecting a consumed operand
/// (for example a box that later received a hole) yields the feature that owns the result.
/// </summary>
public static class CadRenderSelection
{
    /// <summary>
    /// Remaining roots for <paramref name="selected"/>. An empty or null selection
    /// returns every remaining root.
    /// </summary>
    public static List<Guid> RemainingRoots(CadDocument document, IReadOnlyCollection<Guid>? selected)
    {
        ArgumentNullException.ThrowIfNull(document);
        var consumed = CadConsumedOperands.Collect(document);
        var remaining = document.Entities
            .Where(entity => !consumed.Contains(entity.Id))
            .Select(entity => entity.Id)
            .ToList();
        if (selected is null || selected.Count == 0)
            return remaining;

        var wanted = selected as HashSet<Guid> ?? [.. selected];
        var roots = new List<Guid>();
        foreach (var id in remaining)
        {
            if (wanted.Contains(id)
                || CadImportedModel.IsOwnedBy(document, id, wanted)
                || DependsOnAny(document, id, wanted))
                roots.Add(id);
        }

        return roots;
    }

    /// <summary>
    /// Filter ids for collectors. Null means the whole document.
    /// </summary>
    public static IReadOnlyList<Guid>? FilterIds(
        CadDocument document,
        Guid? solidId,
        IReadOnlyCollection<Guid>? solidIds)
    {
        if (solidId is null && (solidIds is null || solidIds.Count == 0))
            return null;

        var selected = new HashSet<Guid>();
        if (solidId is { } id)
            selected.Add(id);
        if (solidIds is not null)
        {
            foreach (var item in solidIds)
                selected.Add(item);
        }

        return RemainingRoots(document, selected);
    }

    private static bool DependsOnAny(CadDocument document, Guid root, HashSet<Guid> wanted)
    {
        var stack = new Stack<Guid>();
        var seen = new HashSet<Guid>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            if (!seen.Add(id))
                continue;
            if (id != root && wanted.Contains(id))
                return true;
            var entity = document.Entities.FirstOrDefault(item => item.Id == id);
            if (entity is null)
                continue;
            Push(stack, entity.TargetId);
            Push(stack, entity.LeftId);
            Push(stack, entity.RightId);
            Push(stack, entity.CutterId);
            Push(stack, entity.SourceId);
            Push(stack, entity.PrototypeId);
            if (entity.MemberIds is { Count: > 0 })
            {
                foreach (var member in entity.MemberIds)
                    stack.Push(member);
            }
        }

        return false;
    }

    private static void Push(Stack<Guid> stack, Guid? id)
    {
        if (id is { } value)
            stack.Push(value);
    }
}
