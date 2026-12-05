using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal readonly record struct CollinearWallAxis(
    float Ax,
    float Az,
    float Tx,
    float Tz,
    float Nx,
    float Nz,
    float Len);

internal static class DxfCollinearWallAxis
{
    internal static bool TryFromWall(CadEntity wall, out CollinearWallAxis axis)
    {
        axis = default;
        var ax = wall.A![0];
        var az = wall.A[2];
        var bx = wall.B![0];
        var bz = wall.B[2];
        var dx = bx - ax;
        var dz = bz - az;
        var len = (float)System.Math.Sqrt(dx * dx + dz * dz);
        if (len < 1e-4f)
            return false;

        var tx = dx / len;
        var tz = dz / len;
        axis = new CollinearWallAxis(ax, az, tx, tz, -tz, tx, len);
        return true;
    }

    internal static bool TryAlignedPair(
        CadEntity primary,
        CadEntity secondary,
        DxfImportOptions options,
        out CollinearWallAxis axis)
    {
        axis = default;
        if (!TryFromWall(primary, out axis))
            return false;

        if (!TryFromWall(secondary, out var otherAxis))
            return false;

        if (System.Math.Abs(axis.Tx * otherAxis.Tx + axis.Tz * otherAxis.Tz) < 0.98f)
            return false;

        var aThick = primary.Thickness > 1e-4f ? primary.Thickness : options.WallThicknessMeters;
        var bThick = secondary.Thickness > 1e-4f ? secondary.Thickness : options.WallThicknessMeters;
        var thick = System.Math.Max(aThick, bThick);

        var cx = secondary.A![0];
        var cz = secondary.A[2];
        var dx = secondary.B![0];
        var dz = secondary.B[2];
        var bmx = (cx + dx) * 0.5f;
        var bmz = (cz + dz) * 0.5f;
        var sep = System.Math.Abs((bmx - axis.Ax) * axis.Nx + (bmz - axis.Az) * axis.Nz);
        return sep <= thick * 0.55f + 0.08f;
    }

    internal static float WallThickness(CadEntity wall, DxfImportOptions options) =>
        wall.Thickness > 1e-4f ? wall.Thickness : options.WallThicknessMeters;
}