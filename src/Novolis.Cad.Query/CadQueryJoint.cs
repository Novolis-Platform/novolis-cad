using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Closest-point measurement between two live named solids.</summary>
public readonly record struct CadQueryJoint(
    string A,
    string B,
    float DistanceM,
    int Hits,
    Vector3 PointA,
    Vector3 PointB)
{
    public float DistanceMm => DistanceM * 1000f;
}
