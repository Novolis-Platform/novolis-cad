namespace Novolis.Cad.Primitives;

/// <summary>Named paint or film. Density stays on the stock material.</summary>
public sealed record CadCoatingPreset(
    string Name,
    float[] Albedo,
    float Roughness,
    float Metalness,
    float Coat = 0f,
    float Sheen = 0f,
    float ThicknessMm = 0.08f,
    string? Surface = null,
    float Transmission = 0f,
    float Ior = 1.5f,
    float Alpha = 1f,
    float Anisotropy = 0f);
