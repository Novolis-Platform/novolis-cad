namespace Novolis.Cad.Query;

public sealed record CadFinish(double Metallic = .28, double Roughness = .38, double Emission = 0, double Bevel = 0,
    string? Texture = null, float[][]? UV = null);
