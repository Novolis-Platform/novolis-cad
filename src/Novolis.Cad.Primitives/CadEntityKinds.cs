namespace Novolis.Cad.Primitives;

/// <summary>Maps <see cref="CadEntity.Kind"/> strings onto <see cref="CadEntityKind"/>.</summary>
public static class CadEntityKinds
{
    public static string ToSchema(CadEntityKind kind) => kind switch
    {
        CadEntityKind.Box => "box",
        CadEntityKind.Cylinder => "cylinder",
        CadEntityKind.Tube => "tube",
        CadEntityKind.Sphere => "sphere",
        CadEntityKind.Cone => "cone",
        CadEntityKind.Wedge => "wedge",
        CadEntityKind.Rect => "rect",
        CadEntityKind.Circle => "circle",
        CadEntityKind.Boolean => "boolean",
        CadEntityKind.Mesh => "mesh",
        CadEntityKind.Extrude => "extrude",
        CadEntityKind.Revolve => "revolve",
        CadEntityKind.Hole => "hole",
        CadEntityKind.Fillet => "fillet",
        CadEntityKind.Chamfer => "chamfer",
        CadEntityKind.Sweep => "sweep",
        CadEntityKind.Loft => "loft",
        CadEntityKind.Shell => "shell",
        CadEntityKind.Sketch => "sketch",
        CadEntityKind.Mannequin => "mannequin",
        CadEntityKind.Insert => "insert",
        CadEntityKind.Light => "light",
        CadEntityKind.Space => "space",
        CadEntityKind.Opening => "opening",
        CadEntityKind.Elevator => "elevator",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static bool TryParse(string? kind, out CadEntityKind parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(kind))
            return false;
        foreach (CadEntityKind candidate in Enum.GetValues<CadEntityKind>())
        {
            if (ToSchema(candidate).Equals(kind.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                parsed = candidate;
                return true;
            }
        }

        return false;
    }

    public static bool Is(CadEntity entity, CadEntityKind kind) =>
        TryParse(entity.Kind, out var parsed) && parsed == kind;

    public static bool IsSolid(CadEntity entity) =>
        TryParse(entity.Kind, out var kind)
        && kind is CadEntityKind.Box or CadEntityKind.Cylinder or CadEntityKind.Tube or CadEntityKind.Sphere
            or CadEntityKind.Cone or CadEntityKind.Wedge or CadEntityKind.Boolean or CadEntityKind.Mesh
            or CadEntityKind.Extrude or CadEntityKind.Revolve or CadEntityKind.Hole
            or CadEntityKind.Fillet or CadEntityKind.Chamfer
            or CadEntityKind.Sweep or CadEntityKind.Loft or CadEntityKind.Shell;
}
