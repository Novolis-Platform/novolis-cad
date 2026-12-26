namespace Novolis.Cad.Primitives;

/// <summary>History-based CAD feature kinds stored in <c>.cadjson</c>.</summary>
public static class CadFeatureKinds
{
    public const string Sketch = "sketch";
    public const string SketchRelation = "sketchrelation";
    public const string Dimension = "dimension";
    public const string Extrude = "extrude";
    public const string Revolve = "revolve";
    public const string Hole = "hole";
    public const string Fillet = "fillet";
    public const string Chamfer = "chamfer";
    public const string Sweep = "sweep";
    public const string Loft = "loft";
    public const string Shell = "shell";

    public static bool IsSketch(string? kind) =>
        EqualsKind(kind, Sketch);

    public static bool IsGenerator(string? kind)
    {
        var k = Normalize(kind);
        return k is "boolean" or "symmetry" or "split" or "connect"
            or Extrude or Revolve or Hole or Fillet or Chamfer
            or Sweep or Loft or Shell;
    }

    public static bool IsFeatureSolid(string? kind)
    {
        var k = Normalize(kind);
        return k is Extrude or Revolve or Hole or Fillet or Chamfer or Sweep or Loft or Shell
            or "boolean" or "mesh"
            or "box" or "cylinder" or "sphere" or "cone" or "wedge" or "symmetry" or "split" or "connect";
    }

    public static bool ConsumesTarget(CadEntity entity)
    {
        var k = Normalize(entity.Kind);
        if (k is Hole or Fillet or Chamfer or Shell)
            return true;
        if (k is Extrude or Revolve or Sweep or Loft)
            return IsCut(entity);
        return false;
    }

    public static bool IsCut(CadEntity entity)
    {
        var mode = Normalize(entity.Mode);
        var op = Normalize(entity.Operation);
        return mode is "cut" || op is "cut" or "subtract";
    }

    public static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();

    private static bool EqualsKind(string? kind, string expected) =>
        Normalize(kind) == expected;
}
