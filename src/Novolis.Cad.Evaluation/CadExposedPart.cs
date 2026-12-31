namespace Novolis.Cad.Evaluation;

/// <summary>Plan area of one mesh and the area that faces the chosen side of a stacked set.</summary>
public sealed record CadExposedPart(
    int Index,
    float FullAreaM2,
    float ExposedAreaM2);
