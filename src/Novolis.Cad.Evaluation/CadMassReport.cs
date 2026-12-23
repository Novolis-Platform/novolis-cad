namespace Novolis.Cad.Evaluation;

/// <summary>Volume, mass, weight, and buoyancy for one solid or a document.</summary>
public sealed class CadMassReport
{
    public string Name { get; set; } = "";

    public string? Material { get; set; }

    public float DensityKgPerM3 { get; set; }

    public float VolumeM3 { get; set; }

    public float AreaM2 { get; set; }

    public float MassKg { get; set; }

    public float WeightN { get; set; }

    public float BuoyancyN { get; set; }

    public float NetBuoyancyN { get; set; }

    public float[] Centroid { get; set; } = [0f, 0f, 0f];

    public float FluidDensityKgPerM3 { get; set; }
}
