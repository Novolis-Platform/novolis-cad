using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Axis-aligned bounds for a document or named solid.</summary>
public readonly record struct CadQueryBounds(Vector3 Min, Vector3 Max)
{
    public Vector3 Center => (Min + Max) * 0.5f;

    public Vector3 Size => Max - Min;
}
