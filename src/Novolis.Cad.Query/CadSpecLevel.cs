namespace Novolis.Cad.Query;

/// <summary>Named floor elevation. Spaces on <see cref="Index"/> may sit on any declared elevation.</summary>
public sealed class CadSpecLevel
{
    public string Id { get; set; } = "";

    public int? Index { get; set; }

    public double ElevationM { get; set; }
}
