namespace Novolis.Cad.Evaluation;

/// <summary>One BOM row: a named solid with material quantities.</summary>
public sealed class CadBomLine
{
    public string Name { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Material { get; set; } = "unspecified";

    public int Quantity { get; set; } = 1;

    public float DensityKgPerM3 { get; set; }

    public float VolumeM3 { get; set; }

    public float AreaM2 { get; set; }

    public float MassKg { get; set; }
}
