namespace Novolis.Cad.Primitives;

/// <summary>
/// CAD still optics. Focal length is millimetres on a 36 mm horizontal sensor.
/// <c>fovDeg</c> is the horizontal field of view.
/// </summary>
public static class CadCameraOptics
{
    public const double SensorWidthMm = 36;

    public const double DefaultLensMm = 35;

    public const double DefaultAspect = 16.0 / 9.0;

    public static double HorizontalFovDeg(double lensMm)
    {
        if (lensMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(lensMm), "Lens must be positive.");
        return 2.0 * System.Math.Atan((SensorWidthMm * 0.5) / lensMm) * (180.0 / System.Math.PI);
    }

    public static double LensMmFromHorizontalFov(double fovDeg)
    {
        if (fovDeg <= 1 || fovDeg >= 179)
            throw new ArgumentOutOfRangeException(nameof(fovDeg), "Horizontal FOV must be between 1 and 179 degrees.");
        return (SensorWidthMm * 0.5) / System.Math.Tan(fovDeg * System.Math.PI / 360.0);
    }

    public static double VerticalFovDeg(double horizontalFovDeg, double aspect)
    {
        if (aspect <= 0)
            throw new ArgumentOutOfRangeException(nameof(aspect), "Aspect must be positive.");
        var half = System.Math.Tan(horizontalFovDeg * System.Math.PI / 360.0) / aspect;
        return 2.0 * System.Math.Atan(half) * (180.0 / System.Math.PI);
    }
}
