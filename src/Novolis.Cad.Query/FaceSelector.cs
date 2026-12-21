using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Selected analytic face on the current solid.</summary>
public sealed class FaceSelector
{
    private readonly Workplane _workplane;

    internal FaceSelector(Workplane workplane, CadFace face, Vector3 origin, Vector3 normal)
    {
        _workplane = workplane;
        Face = face;
        Origin = origin;
        Normal = normal;
    }

    public CadFace Face { get; }

    public Vector3 Origin { get; }

    public Vector3 Normal { get; }

    /// <summary>Start a new workplane on this face.</summary>
    public Workplane Workplane() => _workplane.WithFace(Origin, Normal);
}
