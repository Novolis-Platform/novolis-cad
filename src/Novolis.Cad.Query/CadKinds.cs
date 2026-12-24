using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

internal static class CadKinds
{
    public static string ToSchema(CadEntityKind kind) => CadEntityKinds.ToSchema(kind);

    public static string ToSchema(CadBooleanOp op) => op switch
    {
        CadBooleanOp.Union => "union",
        CadBooleanOp.Subtract => "subtract",
        CadBooleanOp.Intersect => "intersect",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
    };

    public static bool TryParse(string? kind, out CadEntityKind parsed) =>
        CadEntityKinds.TryParse(kind, out parsed);

    public static bool Is(CadEntity entity, CadEntityKind kind) =>
        CadEntityKinds.Is(entity, kind);

    public static bool IsSolid(CadEntity entity) =>
        CadEntityKinds.IsSolid(entity);
}
