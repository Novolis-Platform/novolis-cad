namespace Novolis.Cad.Evaluation;

/// <summary>
/// Projected union of stacked meshes and the facing-side exposed area of each mesh.
/// Full area counts overlap. Exposed area assigns each covered plan point to one mesh.
/// </summary>
public sealed record CadExposedPlan(
    float UnionAreaM2,
    float FullAreaSumM2,
    float ExposedAreaSumM2,
    IReadOnlyList<CadExposedPart> Parts);
