using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>World-space still camera. <see cref="LensMm"/> is focal length on a 36 mm horizontal sensor.</summary>
public sealed record CadRenderView(string Name, V Eye, V Target, double LensMm, double FillWatts = 0)
{
    public V? Up { get; init; }

    /// <summary>Horizontal field of view in degrees. Zero means derive it from <see cref="LensMm"/>.</summary>
    public double FovDeg { get; init; }

    /// <summary>Frame width divided by height. Null means the render preset owns the frame.</summary>
    public double? Aspect { get; init; }

    public double? Near { get; init; }

    public double? Far { get; init; }

    public double HorizontalFovDeg =>
        FovDeg > 1 ? FovDeg : Novolis.Cad.Primitives.CadCameraOptics.HorizontalFovDeg(LensMm);
}
