namespace Novolis.Cad.Blueprint;

internal static class CadBlueprintOpeningAxis
{
    public static bool TryResolve(
        CadBlueprintOpening opening,
        CadBlueprint blueprint,
        out float cx,
        out float cz,
        out float tx,
        out float tz,
        out float halfW,
        out float hostThick)
    {
        cx = cz = tx = tz = halfW = 0;
        hostThick = 0.15f;

        if (TryFromHostWall(opening, blueprint, ref hostThick, out cx, out cz, out tx, out tz, out halfW))
            return halfW > 1e-4f;

        return TryFromFootprint(opening, ref hostThick, out cx, out cz, out tx, out tz, out halfW);
    }

    private static bool TryFromHostWall(
        CadBlueprintOpening opening,
        CadBlueprint blueprint,
        ref float hostThick,
        out float cx,
        out float cz,
        out float tx,
        out float tz,
        out float halfW)
    {
        cx = cz = tx = tz = halfW = 0;
        if (opening.HostWallId is not { } hid)
            return false;

        var wall = blueprint.Walls.FirstOrDefault(w => w.Id == hid);
        if (wall is null)
            return false;
        return CadBlueprintOpeningHostWall.TryAxis(opening, wall, ref hostThick, out cx, out cz, out tx, out tz, out halfW);
    }

    internal static void OpeningMidpoint(
        CadBlueprintOpening opening,
        float ax,
        float az,
        float bx,
        float bz,
        out float midX,
        out float midZ)
    {
        if (opening.Footprint is { Count: >= 2 })
        {
            midX = opening.Footprint.Average(p => p[0]);
            midZ = opening.Footprint.Average(p => p.Length > 2 ? p[2] : p[1]);
            return;
        }

        midX = (ax + bx) * 0.5f;
        midZ = (az + bz) * 0.5f;
    }

    private static bool TryFromFootprint(
        CadBlueprintOpening opening,
        ref float hostThick,
        out float cx,
        out float cz,
        out float tx,
        out float tz,
        out float halfW)
    {
        cx = cz = tx = tz = halfW = 0;
        if (opening.Footprint is not { Count: >= 2 })
            return false;

        var minX = opening.Footprint.Min(p => p[0]);
        var maxX = opening.Footprint.Max(p => p[0]);
        var minZ = opening.Footprint.Min(p => p.Length > 2 ? p[2] : p[1]);
        var maxZ = opening.Footprint.Max(p => p.Length > 2 ? p[2] : p[1]);
        cx = (minX + maxX) * 0.5f;
        cz = (minZ + maxZ) * 0.5f;
        var sx = maxX - minX;
        var sz = maxZ - minZ;
        if (sx >= sz)
            ApplyAxisAlignedFootprint(opening, sx, sz, horizontal: true, ref hostThick, out tx, out tz, out halfW);
        else
            ApplyAxisAlignedFootprint(opening, sx, sz, horizontal: false, ref hostThick, out tx, out tz, out halfW);

        return halfW > 1e-4f;
    }

    private static void ApplyAxisAlignedFootprint(
        CadBlueprintOpening opening,
        float sx,
        float sz,
        bool horizontal,
        ref float hostThick,
        out float tx,
        out float tz,
        out float halfW)
    {
        if (horizontal)
        {
            tx = 1;
            tz = 0;
            halfW = opening.ClearWidth > 1e-3f ? opening.ClearWidth * 0.5f : sx * 0.5f;
            if (hostThick < sz && sz > 1e-3f) hostThick = sz;
        }
        else
        {
            tx = 0;
            tz = 1;
            halfW = opening.ClearWidth > 1e-3f ? opening.ClearWidth * 0.5f : sz * 0.5f;
            if (hostThick < sx && sx > 1e-3f) hostThick = sx;
        }
    }

    internal static float EstimateHalfWidthFromFootprint(CadBlueprintOpening opening, float tx, float tz)
    {
        if (opening.Footprint is not { Count: >= 2 })
            return 0.4f;
        var min = float.PositiveInfinity;
        var max = float.NegativeInfinity;
        foreach (var p in opening.Footprint)
        {
            var x = p[0];
            var z = p.Length > 2 ? p[2] : p[1];
            var along = x * tx + z * tz;
            if (along < min) min = along;
            if (along > max) max = along;
        }

        return System.Math.Max(0.2f, (max - min) * 0.5f);
    }
}