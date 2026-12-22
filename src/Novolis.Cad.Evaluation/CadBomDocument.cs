namespace Novolis.Cad.Evaluation;

/// <summary>Bill of materials rolled up from evaluated CAD solids.</summary>
public sealed class CadBomDocument
{
    public string Name { get; set; } = "";

    public List<CadBomLine> Lines { get; set; } = [];

    public float VolumeM3 { get; set; }

    public float AreaM2 { get; set; }

    public float MassKg { get; set; }
}
