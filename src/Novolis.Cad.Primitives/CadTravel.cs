namespace Novolis.Cad.Primitives;

/// <summary>
/// Limited travel along an axis. <see cref="Percent"/> is 0 at <see cref="Min"/>
/// and 100 at <see cref="Max"/>.
/// </summary>
public sealed class CadTravel
{
    /// <summary>Travel axis. Elevators use +Y.</summary>
    public float[] Axis { get; set; } = [0f, 1f, 0f];

    /// <summary>Lowest allowed position in meters along the axis origin.</summary>
    public float Min { get; set; }

    /// <summary>Highest allowed position in meters along the axis origin.</summary>
    public float Max { get; set; }

    /// <summary>Current position as a percent of the limited range.</summary>
    public float Percent { get; set; }

    public float ClampPercent(float percent) =>
        percent < 0f ? 0f : percent > 100f ? 100f : percent;

    public float Position()
    {
        var t = ClampPercent(Percent) / 100f;
        return Min + (Max - Min) * t;
    }
}
