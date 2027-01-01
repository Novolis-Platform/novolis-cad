namespace Novolis.Cad.Primitives;

/// <summary>
/// In-world sun and sky for a CAD document. Raylib and Cycles both read this block.
/// Direction is from the scene toward the sun, Y-up.
/// </summary>
public sealed class CadEnvironment
{
    public float[] SunDirection { get; set; } = [0.42f, 0.78f, -0.46f];

    /// <summary>Sun irradiance in the same watt scale as fixture <c>intensity</c>.</summary>
    public float SunIrradiance { get; set; } = 4.2f;

    public float[] SkyColor { get; set; } = [0.46f, 0.58f, 0.74f];

    public float SkyStrength { get; set; } = 0.42f;

    public static CadEnvironment CreateDefault() => new();

    public static CadEnvironment Resolve(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Environment ?? CreateDefault();
    }

    public System.Numerics.Vector3 ResolveSunDirection()
    {
        var x = SunDirection is { Length: >= 3 } ? SunDirection[0] : 0.42f;
        var y = SunDirection is { Length: >= 3 } ? SunDirection[1] : 0.78f;
        var z = SunDirection is { Length: >= 3 } ? SunDirection[2] : -0.46f;
        var direction = new System.Numerics.Vector3(x, y, z);
        return direction.LengthSquared() < 1e-8f
            ? System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(0.42f, 0.78f, -0.46f))
            : System.Numerics.Vector3.Normalize(direction);
    }

    public System.Numerics.Vector3 ResolveSkyColor()
    {
        if (SkyColor is not { Length: >= 3 })
            return new System.Numerics.Vector3(0.46f, 0.58f, 0.74f);
        return new System.Numerics.Vector3(SkyColor[0], SkyColor[1], SkyColor[2]);
    }
}
