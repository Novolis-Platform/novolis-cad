namespace Novolis.Cad.Primitives;

/// <summary>
/// Leaf motion. Swing uses degrees about <see cref="Axis"/>. Slide uses
/// <see cref="Percent"/> of <see cref="TravelMeters"/> along <see cref="Direction"/>.
/// 0° or 0% is closed.
/// </summary>
public sealed class CadLeafSwing
{
    /// <summary><c>swing</c> or <c>slide</c>.</summary>
    public string Mode { get; set; } = "swing";

    /// <summary>Hinge axis in document space. Classic and French doors use +Y. A rear ramp uses a horizontal axis.</summary>
    public float[] Axis { get; set; } = [0f, 1f, 0f];

    /// <summary>Closed-leaf outward normal, swing travel, or slide direction.</summary>
    public float[] Direction { get; set; } = [0f, 0f, 1f];

    /// <summary>Smallest allowed leaf angle in degrees.</summary>
    public float MinDegrees { get; set; }

    /// <summary>Largest allowed leaf angle in degrees.</summary>
    public float MaxDegrees { get; set; } = 90f;

    /// <summary>Current leaf angle in degrees, clamped to the allowed range when posed.</summary>
    public float Degrees { get; set; }

    /// <summary>Slide distance in meters at 100%.</summary>
    public float TravelMeters { get; set; }

    /// <summary>Smallest allowed slide or travel percent.</summary>
    public float MinPercent { get; set; }

    /// <summary>Largest allowed slide or travel percent.</summary>
    public float MaxPercent { get; set; } = 100f;

    /// <summary>Current slide percent, 0 closed and 100 fully open.</summary>
    public float Percent { get; set; }

    public bool IsSlide => Mode.Equals("slide", StringComparison.OrdinalIgnoreCase);

    public float Clamp(float degrees) =>
        degrees < MinDegrees ? MinDegrees : degrees > MaxDegrees ? MaxDegrees : degrees;

    public float ClampPercent(float percent) =>
        percent < MinPercent ? MinPercent : percent > MaxPercent ? MaxPercent : percent;
}
