using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfCollinearGapAlongAxis
{
    internal static bool TryBetween(
        CollinearWallAxis primary,
        CadEntity secondary,
        DxfImportOptions options,
        out float g0,
        out float g1,
        out float union0,
        out float union1)
    {
        g0 = g1 = union0 = union1 = 0;
        var cx = secondary.A![0];
        var cz = secondary.A[2];
        var dx = secondary.B![0];
        var dz = secondary.B[2];
        var b0 = DxfWallAxisProject.OnSegment(primary.Ax, primary.Az, primary.Tx, primary.Tz, cx, cz);
        var b1 = DxfWallAxisProject.OnSegment(primary.Ax, primary.Az, primary.Tx, primary.Tz, dx, dz);
        if (b0 > b1)
            (b0, b1) = (b1, b0);

        const float a0 = 0f;
        var a1 = primary.Len;
        if (!TryReadGapInterval(a0, a1, b0, b1, out g0, out g1))
            return false;

        var glen = g1 - g0;
        if (glen < options.MinOpeningLengthMeters || glen > options.MaxOpeningLengthMeters)
            return false;

        union0 = System.Math.Min(a0, b0);
        union1 = System.Math.Max(a1, b1);
        return true;
    }

    private static bool TryReadGapInterval(float a0, float a1, float b0, float b1, out float g0, out float g1)
    {
        g0 = g1 = 0;
        if (a1 < b0)
        {
            g0 = a1;
            g1 = b0;
            return true;
        }

        if (b1 < a0)
        {
            g0 = b1;
            g1 = a0;
            return true;
        }

        return false;
    }
}

internal static class DxfWallAxisProject
{
    internal static float OnSegment(float ax, float az, float tx, float tz, float x, float z) =>
        (x - ax) * tx + (z - az) * tz;
}