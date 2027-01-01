using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Named still camera. Pose, optics, and frame live here. CAD layers do not.</summary>
public sealed class CadNamedCamera
{
    public string Name { get; set; } = "";

    public float[] Eye { get; set; } = [0f, 0f, 0f];

    public float[] Target { get; set; } = [0f, 0f, 1f];

    public float[]? Up { get; set; }

    /// <summary>Horizontal field of view in degrees. Preferred over <see cref="LensMm"/> when both are present.</summary>
    public double? FovDeg { get; set; }

    /// <summary>Focal length in millimetres on a 36 mm horizontal sensor.</summary>
    public double? LensMm { get; set; }

    public double? SensorWidthMm { get; set; }

    /// <summary>Frame width divided by height. Omitted means the render preset owns the frame.</summary>
    public double? Aspect { get; set; }

    public double? Near { get; set; }

    public double? Far { get; set; }

    /// <summary>Legacy camera-eye fill, in watts. Readers keep the field; render paths ignore it.</summary>
    public double FillWatts { get; set; }

    /// <summary>Optional job tag used to select a subset of cameras.</summary>
    public string? Group { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    public double ResolveLensMm()
    {
        if (FovDeg is > 1 and < 179)
            return CadCameraOptics.LensMmFromHorizontalFov(FovDeg.Value);
        if (LensMm is > 0)
            return LensMm.Value;
        return CadCameraOptics.DefaultLensMm;
    }

    public double ResolveFovDeg() =>
        FovDeg is > 1 and < 179 ? FovDeg.Value : CadCameraOptics.HorizontalFovDeg(ResolveLensMm());
}
