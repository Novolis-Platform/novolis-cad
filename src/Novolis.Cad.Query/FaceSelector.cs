using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Selected bounding plane of the current solid.</summary>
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

    /// <summary>Move the workplane to the center of this bounding plane.</summary>
    public Workplane Workplane() => _workplane.WithFace(Origin, Normal);
}
