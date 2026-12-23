namespace Novolis.Cad.Query;

/// <summary>Named entity whose AABB midpoint on an axis must equal <see cref="PositionM"/>.</summary>
public sealed class CadSpecStation
{
    public string Id { get; set; } = "";

    public string Entity { get; set; } = "";

    public string Axis { get; set; } = "z";

    public double PositionM { get; set; }

    public double? ToleranceM { get; set; }
}
