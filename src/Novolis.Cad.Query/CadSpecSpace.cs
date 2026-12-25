namespace Novolis.Cad.Query;

/// <summary>Required space, keyed by name and optional level index.</summary>
public sealed class CadSpecSpace
{
    public string Id { get; set; } = "";

    public int? Level { get; set; }

    public double? HeightM { get; set; }

    public double[]? Min { get; set; }

    public double[]? Max { get; set; }
}
