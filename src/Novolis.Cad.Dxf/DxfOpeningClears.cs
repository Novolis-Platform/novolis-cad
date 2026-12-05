using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfOpeningClears
{
    internal static int Detect(
        CadDocument doc,
        Guid layerId,
        List<(WallFace Face, string Layer)> clears,
        DxfImportOptions options,
        List<string> notes)
    {
        if (clears.Count == 0)
            return 0;

        var walls = doc.Entities
            .Where(e => e.Kind == "wall" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
            .ToList();
        var existing = doc.Entities
            .Where(e => e.Kind == "opening" && e.Footprint is { Count: >= 2 })
            .Select(e => (
                X: e.Footprint!.Average(p => p[0]),
                Z: e.Footprint!.Average(p => p.Length > 2 ? p[2] : p[1])))
            .ToList();

        var count = 0;
        var used = new bool[clears.Count];
        for (var i = 0; i < clears.Count; i++)
        {
            if (used[i]) continue;
            if (TryConsumeClear(doc, layerId, clears, used, i, walls, existing, options, ref count))
                continue;
        }

        notes.Add($"Detected {count} opening(s) from door/glazing clear lines.");
        return count;
    }

    private static bool TryConsumeClear(
        CadDocument doc,
        Guid layerId,
        List<(WallFace Face, string Layer)> clears,
        bool[] used,
        int index,
        List<CadEntity> walls,
        List<(float X, float Z)> existing,
        DxfImportOptions options,
        ref int count)
    {
        var clear = clears[index].Face;
        var layer = clears[index].Layer;
        if (clear.Len < options.MinOpeningLengthMeters || clear.Len > options.MaxOpeningLengthMeters)
            return false;

        if (existing.Any(o =>
                System.Math.Abs(o.X - clear.Mx) + System.Math.Abs(o.Z - clear.Mz)
                <= options.OpeningDedupeMeters))
        {
            used[index] = true;
            return true;
        }

        if (!TryFindWallHostForClear(clear, walls, options, out var hostMatch))
            return false;

        MarkClusterUsed(clears, used, index, clear, options);
        var kind = DxfOpeningKinds.Classify(hostMatch.T1 - hostMatch.T0, layer);
        var added = DxfOpeningFaceGaps.TryEmit(
            doc, layerId, hostMatch.Wall, hostMatch.Ax, hostMatch.Az, hostMatch.Tx, hostMatch.Tz,
            hostMatch.Nx, hostMatch.Nz, hostMatch.Thick,
            hostMatch.Wlen, hostMatch.T0, hostMatch.T1, options, kind);
        if (added <= 0)
            return true;

        count += added;
        existing.Add((clear.Mx, clear.Mz));
        return true;
    }

    private static void MarkClusterUsed(
        List<(WallFace Face, string Layer)> clears,
        bool[] used,
        int index,
        WallFace clear,
        DxfImportOptions options)
    {
        used[index] = true;
        for (var j = index + 1; j < clears.Count; j++)
        {
            if (used[j]) continue;
            var d = System.Math.Abs(clears[j].Face.Mx - clear.Mx)
                    + System.Math.Abs(clears[j].Face.Mz - clear.Mz);
            if (d <= options.OpeningDedupeMeters)
                used[j] = true;
        }
    }

    private static bool TryFindWallHostForClear(
        WallFace clear,
        IReadOnlyList<CadEntity> walls,
        DxfImportOptions options,
        out WallHostMatch match)
    {
        match = default;
        var bestLat = float.MaxValue;
        WallHostMatch? best = null;

        foreach (var wall in walls)
        {
            if (!TryScoreWallHostForClear(clear, wall, options, out var candidate))
                continue;
            if (candidate.Lateral >= bestLat)
                continue;

            bestLat = candidate.Lateral;
            best = candidate;
        }

        if (best is null)
            return false;

        match = best.Value;
        return true;
    }

    private static bool TryScoreWallHostForClear(
        WallFace clear,
        CadEntity wall,
        DxfImportOptions options,
        out WallHostMatch match)
    {
        match = default;
        var ax = wall.A![0];
        var az = wall.A[2];
        var bx = wall.B![0];
        var bz = wall.B[2];
        var wdx = bx - ax;
        var wdz = bz - az;
        var wlen = (float)System.Math.Sqrt(wdx * wdx + wdz * wdz);
        if (wlen < 1e-4f)
            return false;

        var tx = wdx / wlen;
        var tz = wdz / wlen;
        var nx = -tz;
        var nz = tx;
        if (System.Math.Abs(clear.Tx * tx + clear.Tz * tz) < 0.85f)
            return false;

        var lat = System.Math.Abs((clear.Mx - ax) * nx + (clear.Mz - az) * nz);
        var thick = wall.Thickness > 1e-4f ? wall.Thickness : options.WallThicknessMeters;
        if (lat > thick * 0.5f + 0.35f)
            return false;

        var t0 = Project(ax, az, tx, tz, clear.Ax, clear.Az);
        var t1 = Project(ax, az, tx, tz, clear.Bx, clear.Bz);
        if (t0 > t1)
            (t0, t1) = (t1, t0);
        if (t1 < -0.1f || t0 > wlen + 0.1f)
            return false;

        t0 = System.Math.Clamp(t0, 0f, wlen);
        t1 = System.Math.Clamp(t1, 0f, wlen);
        if (t1 - t0 < options.MinOpeningLengthMeters)
            return false;

        match = new WallHostMatch(wall, ax, az, tx, tz, nx, nz, t0, t1, thick, wlen, lat);
        return true;
    }

    private static float Project(float ax, float az, float tx, float tz, float x, float z) =>
        (x - ax) * tx + (z - az) * tz;
}