using System.Numerics;

namespace Novolis.Cad.Evaluation;

/// <summary>One station on a contact path: seat point, leaf point, gap, and open gap after squeeze.</summary>
public sealed record CadContactSample(
    Vector3 Station,
    Vector3 OnSeat,
    Vector3 OnLeaf,
    float GapM,
    float OpenGapM);
