namespace Novolis.Cad.Evaluation;

/// <summary>Peak deflection and bending stress from a simply supported plate screening.</summary>
public sealed record CadPlateResult(
    float SpanAM,
    float SpanBM,
    float ThicknessM,
    float PressurePa,
    float MaxDeflectionM,
    float MaxStressMPa,
    float EdgeLiftM);
