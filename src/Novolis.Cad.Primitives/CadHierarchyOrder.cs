namespace Novolis.Cad.Primitives;

/// <summary>Sibling order for the Objects hierarchy: explicit <see cref="CadEntity.Order"/>, then name.</summary>
public static class CadHierarchyOrder
{
    public static int Compare(CadEntity left, CadEntity right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Order is not null || right.Order is not null)
        {
            var order = (left.Order ?? int.MaxValue).CompareTo(right.Order ?? int.MaxValue);
            if (order != 0)
                return order;
        }

        return string.Compare(left.Name ?? left.Kind, right.Name ?? right.Kind, StringComparison.OrdinalIgnoreCase);
    }
}
