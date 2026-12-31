namespace Novolis.Cad.Evaluation;

/// <summary>Tip deflection and root bending stress from a cantilever beam screening.</summary>
public sealed record CadCantileverResult(
    float LengthM,
    float WidthM,
    float ThicknessM,
    float PressurePa,
    float MaxDeflectionM,
    float MaxStressMPa);
