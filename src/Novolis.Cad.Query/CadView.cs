using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Preview camera for PNG/SVG export. Defaults: 45° orbit, 45° elevation, aim at workspace origin.</summary>
public sealed class CadView
{
    public float OrbitDegrees { get; private set; } = 45f;

    public float ElevationDegrees { get; private set; } = 45f;

    public Vector3 Aim { get; private set; } = Vector3.Zero;

    public float? DistanceMeters { get; private set; }

    public int PixelWidth { get; private set; } = 800;

    public int PixelHeight { get; private set; } = 600;

    public float FieldOfViewDegrees { get; private set; } = 35f;

    /// <summary>Orbit around +Y. Positive turns from +Z toward +X.</summary>
    public CadView Orbit(float degrees)
    {
        OrbitDegrees = degrees;
        return this;
    }

    /// <summary>Elevation above the XZ plane. Positive looks down from above.</summary>
    public CadView Elevation(float degrees)
    {
        ElevationDegrees = degrees;
        return this;
    }

    public CadView AimAt(float x, float y, float z)
    {
        Aim = new Vector3(x, y, z);
        return this;
    }

    public CadView AimAt(Vector3 target)
    {
        Aim = target;
        return this;
    }

    public CadView Distance(float meters)
    {
        if (meters <= 0)
            throw new ArgumentOutOfRangeException(nameof(meters), "Camera distance must be positive.");
        DistanceMeters = meters;
        return this;
    }

    public CadView Size(int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Preview size must be positive.");
        PixelWidth = width;
        PixelHeight = height;
        return this;
    }

    public CadView FieldOfView(float degrees)
    {
        if (degrees <= 1f || degrees >= 120f)
            throw new ArgumentOutOfRangeException(nameof(degrees), "Field of view must be between 1 and 120 degrees.");
        FieldOfViewDegrees = degrees;
        return this;
    }

    internal CadView Clone() => new()
    {
        OrbitDegrees = OrbitDegrees,
        ElevationDegrees = ElevationDegrees,
        Aim = Aim,
        DistanceMeters = DistanceMeters,
        PixelWidth = PixelWidth,
        PixelHeight = PixelHeight,
        FieldOfViewDegrees = FieldOfViewDegrees,
    };
}
