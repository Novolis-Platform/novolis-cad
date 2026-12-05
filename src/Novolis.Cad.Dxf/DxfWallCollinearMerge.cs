using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallCollinearMerge
{
    internal readonly record struct WallSegmentAxis(
        float Ax,
        float Az,
        float Bx,
        float Bz,
        float Tx,
        float Tz,
        float Nx,
        float Nz,
        float Len,
        float Thick);

    internal static int MergeCollinearWalls(CadDocument doc, List<string> notes)
    {
        var walls = doc.Entities.Where(e => e.Kind == "wall" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
            .ToList();
        if (walls.Count < 2)
            return walls.Count;

        var remove = new HashSet<CadEntity>();
        var merged = MergeWallPairs(walls, remove);
        foreach (var dead in remove)
            doc.Entities.Remove(dead);

        RenumberWalls(doc);
        if (merged > 0)
            notes.Add($"Merged {merged} overlapping collinear wall run(s).");
        return doc.Entities.Count(e => e.Kind == "wall");
    }

    private static int MergeWallPairs(List<CadEntity> walls, HashSet<CadEntity> remove)
    {
        var merged = 0;
        for (var i = 0; i < walls.Count; i++)
        {
            if (remove.Contains(walls[i]))
                continue;
            var primary = walls[i];
            var primaryAxis = ReadWallAxis(primary);
            if (primaryAxis.Len < 1e-4f)
                continue;

            for (var j = i + 1; j < walls.Count; j++)
            {
                if (remove.Contains(walls[j]))
                    continue;
                if (TryUnionCollinearWallOntoPrimary(primary, primaryAxis, walls[j], remove, out primaryAxis))
                    merged++;
            }
        }

        return merged;
    }

    private static void RenumberWalls(CadDocument doc)
    {
        var n = 0;
        foreach (var w in doc.Entities.Where(e => e.Kind == "wall"))
            w.Name = $"W-{++n}";
    }

    internal static WallSegmentAxis ReadWallAxis(CadEntity wall)
    {
        var ax = wall.A![0];
        var az = wall.A[2];
        var bx = wall.B![0];
        var bz = wall.B[2];
        var dx = bx - ax;
        var dz = bz - az;
        var len = (float)System.Math.Sqrt(dx * dx + dz * dz);
        var tx = dx / len;
        var tz = dz / len;
        return new WallSegmentAxis(
            ax, az, bx, bz, tx, tz, -tz, tx, len,
            wall.Thickness > 1e-4f ? wall.Thickness : 0.15f);
    }

    internal static bool TryUnionCollinearWallOntoPrimary(
        CadEntity primary,
        WallSegmentAxis primaryAxis,
        CadEntity secondary,
        HashSet<CadEntity> remove,
        out WallSegmentAxis updatedAxis)
    {
        updatedAxis = primaryAxis;
        var bAxis = ReadWallAxis(secondary);
        if (!AreCollinearOverlapping(primaryAxis, bAxis, out var b0, out var b1))
            return false;

        if (!TryGetCollinearUnionExtent(primaryAxis.Len, b0, b1, out var union0, out var union1))
            return false;

        ApplyUnionExtent(primary, primaryAxis, bAxis, union0, union1);
        updatedAxis = ReadWallAxis(primary);
        remove.Add(secondary);
        return true;
    }

    private static bool AreCollinearOverlapping(
        WallSegmentAxis primaryAxis,
        WallSegmentAxis bAxis,
        out float b0,
        out float b1)
    {
        b0 = 0;
        b1 = 0;
        if (System.Math.Abs(primaryAxis.Tx * bAxis.Tx + primaryAxis.Tz * bAxis.Tz) < 0.98f)
            return false;

        var bmx = (bAxis.Ax + bAxis.Bx) * 0.5f;
        var bmz = (bAxis.Az + bAxis.Bz) * 0.5f;
        var sep = System.Math.Abs((bmx - primaryAxis.Ax) * primaryAxis.Nx + (bmz - primaryAxis.Az) * primaryAxis.Nz);
        if (sep > System.Math.Max(primaryAxis.Thick, bAxis.Thick) * 0.55f + 0.04f)
            return false;

        b0 = ProjectAlongAxis(primaryAxis, bAxis.Ax, bAxis.Az);
        b1 = ProjectAlongAxis(primaryAxis, bAxis.Bx, bAxis.Bz);
        if (b0 > b1)
            (b0, b1) = (b1, b0);
        return true;
    }

    internal static float ProjectAlongAxis(WallSegmentAxis axis, float x, float z) =>
        (x - axis.Ax) * axis.Tx + (z - axis.Az) * axis.Tz;

    private static bool TryGetCollinearUnionExtent(float primaryLen, float b0, float b1, out float union0, out float union1)
    {
        union0 = union1 = 0;
        const float a0 = 0f;
        var a1 = primaryLen;
        var left = System.Math.Max(a0, b0);
        var right = System.Math.Min(a1, b1);
        if (right - left < 0.25f)
            return false;

        union0 = System.Math.Min(a0, b0);
        union1 = System.Math.Max(a1, b1);
        return true;
    }

    private static void ApplyUnionExtent(
        CadEntity primary,
        WallSegmentAxis primaryAxis,
        WallSegmentAxis bAxis,
        float union0,
        float union1)
    {
        primary.A = [primaryAxis.Ax + primaryAxis.Tx * union0, 0f, primaryAxis.Az + primaryAxis.Tz * union0];
        primary.B = [primaryAxis.Ax + primaryAxis.Tx * union1, 0f, primaryAxis.Az + primaryAxis.Tz * union1];
        primary.Thickness = System.Math.Max(primaryAxis.Thick, bAxis.Thick);
    }
}