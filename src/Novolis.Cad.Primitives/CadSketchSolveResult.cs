namespace Novolis.Cad.Primitives;

/// <summary>Sketch definition status after a solve.</summary>
public readonly record struct CadSketchSolveResult(bool FullyDefined, int RemainingDof, int GeometryCount, int RelationCount, int DimensionCount);
