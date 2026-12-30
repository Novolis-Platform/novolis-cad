namespace Novolis.Cad.Evaluation;

/// <summary>Sampled contact path between two meshes. Area is the integral of open gap along the path.</summary>
public sealed record CadContactPath(
    float MaxGapM,
    float OpenGapM,
    float LengthM,
    float AreaM2,
    IReadOnlyList<CadContactSample> Samples);
