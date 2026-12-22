using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

internal static class CadKinds
{
    public static string ToSchema(CadEntityKind kind) => kind switch
    {
        CadEntityKind.Box => "box",
        CadEntityKind.Cylinder => "cylinder",
        CadEntityKind.Sphere => "sphere",
        CadEntityKind.Cone => "cone",
        CadEntityKind.Wedge => "wedge",
        CadEntityKind.Rect => "rect",
        CadEntityKind.Circle => "circle",
        CadEntityKind.Boolean => "boolean",
        CadEntityKind.Mesh => "mesh",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string ToSchema(CadBooleanOp op) => op switch
    {
        CadBooleanOp.Union => "union",
        CadBooleanOp.Subtract => "subtract",
        CadBooleanOp.Intersect => "intersect",
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
    };

    public static bool TryParse(string? kind, out CadEntityKind parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(kind))
            return false;
        switch (kind.Trim().ToLowerInvariant())
        {
            case "box":
                parsed = CadEntityKind.Box;
                return true;
            case "cylinder":
                parsed = CadEntityKind.Cylinder;
                return true;
            case "sphere":
                parsed = CadEntityKind.Sphere;
                return true;
            case "cone":
                parsed = CadEntityKind.Cone;
                return true;
            case "wedge":
                parsed = CadEntityKind.Wedge;
                return true;
            case "rect":
                parsed = CadEntityKind.Rect;
                return true;
            case "circle":
                parsed = CadEntityKind.Circle;
                return true;
            case "boolean":
                parsed = CadEntityKind.Boolean;
                return true;
            case "mesh":
                parsed = CadEntityKind.Mesh;
                return true;
            default:
                return false;
        }
    }

    public static bool Is(CadEntity entity, CadEntityKind kind) =>
        TryParse(entity.Kind, out var parsed) && parsed == kind;

    public static bool IsSolid(CadEntity entity) =>
        TryParse(entity.Kind, out var kind)
        && kind is CadEntityKind.Box or CadEntityKind.Cylinder or CadEntityKind.Sphere
            or CadEntityKind.Cone or CadEntityKind.Wedge or CadEntityKind.Boolean or CadEntityKind.Mesh;
}
