namespace Novolis.Cad.Query;

public sealed record CadFinish(double Metallic = .28, double Roughness = .38, double Emission = 0, double Bevel = 0,
    string? Texture = null, float[][]? UV = null)
{
    // Optional maps share the colour texture coordinates. Linear data maps override scalar values.
    public string? RoughnessMap { get; init; }
    public string? MetallicMap { get; init; }
    public string? NormalMap { get; init; }
    public string? EmissionMap { get; init; }
    public bool Decal { get; init; }
    public string? Surface { get; init; }
    public double GrainMm { get; init; }
    public double ReliefMm { get; init; }
    public double Coat { get; init; }
    public double Sheen { get; init; }
    public double Transmission { get; init; }
    public double Ior { get; init; } = 1.5;
    public double Alpha { get; init; } = 1;
    public double Anisotropy { get; init; }
}
