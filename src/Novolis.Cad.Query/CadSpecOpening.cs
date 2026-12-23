namespace Novolis.Cad.Query;

/// <summary>Required opening, keyed by name.</summary>
public sealed class CadSpecOpening
{
    public string Id { get; set; } = "";

    public int? Level { get; set; }

    public List<string>? Connects { get; set; }

    public double? ClearWidthM { get; set; }

    public double? ClearHeightM { get; set; }
}
