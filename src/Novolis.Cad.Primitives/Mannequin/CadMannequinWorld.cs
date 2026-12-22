using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Solved world positions for one mannequin frame.</summary>
public sealed class CadMannequinWorld
{
    private readonly Vector3[] _positions = new Vector3[(int)CadMannequinPart.Count];

    public Vector3 Position(CadMannequinPart part) => _positions[(int)part];

    public void Set(CadMannequinPart part, Vector3 position) => _positions[(int)part] = position;

    public ReadOnlySpan<Vector3> Positions => _positions;
}
