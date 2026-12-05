using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallHostScoring
{
    internal static bool TryScoreHostForClear(
        WallFace clear,
        CadEntity wall,
        DxfImportOptions options,
        out WallHostMatch match)
    {
        match = default;
        if (!DxfCollinearWallAxis.TryFromWall(wall, out var axis))
            return false;

        if (System.Math.Abs(clear.Tx * axis.Tx + clear.Tz * axis.Tz) < 0.85f)
            return false;

        var lat = System.Math.Abs((clear.Mx - axis.Ax) * axis.Nx + (clear.Mz - axis.Az) * axis.Nz);
        var thick = DxfCollinearWallAxis.WallThickness(wall, options);
        if (lat > thick * 0.5f + 0.35f)
            return false;

        var t0 = DxfWallAxisProject.OnSegment(axis.Ax, axis.Az, axis.Tx, axis.Tz, clear.Ax, clear.Az);
        var t1 = DxfWallAxisProject.OnSegment(axis.Ax, axis.Az, axis.Tx, axis.Tz, clear.Bx, clear.Bz);
        if (t0 > t1)
            (t0, t1) = (t1, t0);
        if (t1 < -0.1f || t0 > axis.Len + 0.1f)
            return false;

        t0 = System.Math.Clamp(t0, 0f, axis.Len);
        t1 = System.Math.Clamp(t1, 0f, axis.Len);
        if (t1 - t0 < options.MinOpeningLengthMeters)
            return false;

        match = new WallHostMatch(
            wall, axis.Ax, axis.Az, axis.Tx, axis.Tz, axis.Nx, axis.Nz, t0, t1, thick, axis.Len, lat);
        return true;
    }
}