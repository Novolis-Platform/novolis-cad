namespace Novolis.Cad.Primitives;

/// <summary>
/// Leaf motion: hinge axis, swing direction, and the degrees the leaf can travel.
/// 0° is closed. Positive degrees follow the right-hand rule about <see cref="Axis"/>.
/// </summary>
public sealed class CadLeafSwing
{
    /// <summary>Hinge axis in document space. Classic and French doors use +Y. A rear ramp uses a horizontal axis.</summary>
    public float[] Axis { get; set; } = [0f, 1f, 0f];

    /// <summary>Closed-leaf outward normal, or the direction the free edge travels when opening.</summary>
    public float[] Direction { get; set; } = [0f, 0f, 1f];

    /// <summary>Smallest allowed leaf angle in degrees.</summary>
    public float MinDegrees { get; set; }

    /// <summary>Largest allowed leaf angle in degrees.</summary>
    public float MaxDegrees { get; set; } = 90f;

    /// <summary>Current leaf angle in degrees, clamped to the allowed range when posed.</summary>
    public float Degrees { get; set; }

    public float Clamp(float degrees) =>
        degrees < MinDegrees ? MinDegrees : degrees > MaxDegrees ? MaxDegrees : degrees;
}
