namespace Novolis.Cad.Blueprint;

internal static class CadBlueprintOpeningHostWall
{
    public static bool TryAxis(
        CadBlueprintOpening opening,
        CadBlueprintWall wall,
        ref float hostThick,
        out float cx,
        out float cz,
        out float tx,
        out float tz,
        out float halfW)
    {
        cx = cz = tx = tz = halfW = 0;
        if (wall is not { A: { Length: >= 3 }, B: { Length: >= 3 } })
            return false;

        CadBlueprintSheetLayout.PlanXZ(wall.A, out var ax, out var az);
        CadBlueprintSheetLayout.PlanXZ(wall.B, out var bx, out var bz);
        if (!TryUnitTangent(ax, az, bx, bz, out tx, out tz, out var wlen))
            return false;

        hostThick = wall.Thickness > 1e-4f ? wall.Thickness : 0.15f;
        CadBlueprintOpeningAxis.OpeningMidpoint(opening, ax, az, bx, bz, out var midX, out var midZ);
        ProjectOntoSegment(ax, az, tx, tz, wlen, midX, midZ, out cx, out cz);

        halfW = opening.ClearWidth > 1e-3f
            ? opening.ClearWidth * 0.5f
            : CadBlueprintOpeningAxis.EstimateHalfWidthFromFootprint(opening, tx, tz);
        return true;
    }

    private static bool TryUnitTangent(
        float ax,
        float az,
        float bx,
        float bz,
        out float tx,
        out float tz,
        out float wlen)
    {
        var wdx = bx - ax;
        var wdz = bz - az;
        wlen = (float)System.Math.Sqrt(wdx * wdx + wdz * wdz);
        if (wlen <= 1e-4f)
        {
            tx = tz = 0;
            return false;
        }

        tx = wdx / wlen;
        tz = wdz / wlen;
        return true;
    }

    private static void ProjectOntoSegment(
        float ax,
        float az,
        float tx,
        float tz,
        float wlen,
        float midX,
        float midZ,
        out float cx,
        out float cz)
    {
        var along = (midX - ax) * tx + (midZ - az) * tz;
        along = System.Math.Clamp(along, 0f, wlen);
        cx = ax + tx * along;
        cz = az + tz * along;
    }
}