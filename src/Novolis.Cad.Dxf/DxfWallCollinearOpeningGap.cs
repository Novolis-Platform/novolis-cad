using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallCollinearOpeningGap
{
    internal static bool TryGap(
        CadEntity a,
        CadEntity b,
        DxfImportOptions options,
        out float g0,
        out float g1,
        out float union0,
        out float union1)
    {
        g0 = g1 = union0 = union1 = 0;
        if (!TryReadCollinearAxes(a, b, options, out var ax, out var az, out var atx, out var atz, out var anx, out var anz, out var alen))
            return false;

        return TryGapAlongAxis(b, options, ax, az, atx, atz, alen, out g0, out g1, out union0, out union1);
    }

    internal static bool HasOpeningSizedCollinearNeighbor(
        CadEntity wall,
        List<CadEntity> walls,
        DxfImportOptions options)
    {
        foreach (var other in walls)
        {
            if (ReferenceEquals(other, wall)) continue;
            if (TryGap(wall, other, options, out _, out _, out _, out _))
                return true;
        }

        return false;
    }

    private static bool TryReadCollinearAxes(
        CadEntity a,
        CadEntity b,
        DxfImportOptions options,
        out float ax,
        out float az,
        out float atx,
        out float atz,
        out float anx,
        out float anz,
        out float alen)
    {
        ax = a.A![0];
        az = a.A[2];
        var bx = a.B![0];
        var bz = a.B[2];
        var adx = bx - ax;
        var adz = bz - az;
        alen = (float)System.Math.Sqrt(adx * adx + adz * adz);
        if (alen < 1e-4f)
        {
            atx = atz = anx = anz = 0;
            return false;
        }

        atx = adx / alen;
        atz = adz / alen;
        anx = -atz;
        anz = atx;

        var cx = b.A![0];
        var cz = b.A[2];
        var dx = b.B![0];
        var dz = b.B[2];
        var bdx = dx - cx;
        var bdz = dz - cz;
        var blen = (float)System.Math.Sqrt(bdx * bdx + bdz * bdz);
        if (blen < 1e-4f)
            return false;
        if (System.Math.Abs(atx * (bdx / blen) + atz * (bdz / blen)) < 0.98f)
            return false;

        var aThick = a.Thickness > 1e-4f ? a.Thickness : options.WallThicknessMeters;
        var bThick = b.Thickness > 1e-4f ? b.Thickness : options.WallThicknessMeters;
        var thick = System.Math.Max(aThick, bThick);
        var bmx = (cx + dx) * 0.5f;
        var bmz = (cz + dz) * 0.5f;
        var sep = System.Math.Abs((bmx - ax) * anx + (bmz - az) * anz);
        return sep <= thick * 0.55f + 0.08f;
    }

    private static bool TryGapAlongAxis(
        CadEntity b,
        DxfImportOptions options,
        float ax,
        float az,
        float atx,
        float atz,
        float alen,
        out float g0,
        out float g1,
        out float union0,
        out float union1)
    {
        g0 = g1 = union0 = union1 = 0;
        var cx = b.A![0];
        var cz = b.A[2];
        var dx = b.B![0];
        var dz = b.B[2];
        float Proj(float x, float z) => (x - ax) * atx + (z - az) * atz;
        var a0 = 0f;
        var a1 = alen;
        var b0 = Proj(cx, cz);
        var b1 = Proj(dx, dz);
        if (b0 > b1) (b0, b1) = (b1, b0);

        if (a1 < b0)
        {
            g0 = a1;
            g1 = b0;
        }
        else if (b1 < a0)
        {
            g0 = b1;
            g1 = a0;
        }
        else
        {
            return false;
        }

        var glen = g1 - g0;
        if (glen < options.MinOpeningLengthMeters || glen > options.MaxOpeningLengthMeters)
            return false;

        union0 = System.Math.Min(a0, b0);
        union1 = System.Math.Max(a1, b1);
        return true;
    }
}