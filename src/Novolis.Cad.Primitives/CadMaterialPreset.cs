namespace Novolis.Cad.Primitives;

/// <summary>Built-in physical and visual material preset.</summary>
public sealed record CadMaterialPreset(
    string Name,
    float[] Albedo,
    float Roughness,
    float Metalness,
    float Density,
    float Emission = 0f,
    float Coat = 0f,
    float Sheen = 0f,
    float GrainMm = 0f,
    float ReliefMm = 0f,
    string? Surface = null,
    float Transmission = 0f,
    float Ior = 1.5f,
    float Alpha = 1f,
    float Anisotropy = 0f);
