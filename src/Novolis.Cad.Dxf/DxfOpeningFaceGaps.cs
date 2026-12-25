using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfOpeningFaceGaps
{
    internal static int Detect(
        CadDocument doc,
        Guid layerId,
        List<WallFace> faces,
        DxfImportOptions options,
        List<string> notes)
    {
        var count = 0;
        var walls = doc.Entities
            .Where(e => e.Kind == "wall" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
            .ToList();

        foreach (var wall in walls)
            count += DetectForWall(doc, layerId, wall, faces, options);

        notes.Add($"Detected {count} opening(s) from wall-face gaps.");
        return count;
    }

    private static int DetectForWall(
        CadDocument doc,
        Guid layerId,
        CadEntity wall,
        List<WallFace> faces,
        DxfImportOptions options)
    {
        if (!TryReadWallAxis(wall, options, out var ax, out var az, out var tx, out var tz, out var nx, out var nz, out var thick, out var wlen))
            return 0;

        var merged = BuildMergedCover(ax, az, tx, tz, nx, nz, thick, wlen, faces);
        if (merged.Count == 0)
            return 0;

        var count = 0;
        var cursor = 0f;
        foreach (var (t0, t1) in merged)
        {
            count += TryEmit(
                doc, layerId, wall, ax, az, tx, tz, nx, nz, thick, wlen, cursor, t0, options);
            cursor = System.Math.Max(cursor, t1);
        }

        count += TryEmit(
            doc, layerId, wall, ax, az, tx, tz, nx, nz, thick, wlen, cursor, wlen, options);
        return count;
    }

    private static bool TryReadWallAxis(
        CadEntity wall,
        DxfImportOptions options,
        out float ax,
        out float az,
        out float tx,
        out float tz,
        out float nx,
        out float nz,
        out float thick,
        out float wlen)
    {
        ax = wall.A![0];
        az = wall.A[2];
        var bx = wall.B![0];
        var bz = wall.B[2];
        var wdx = bx - ax;
        var wdz = bz - az;
        wlen = (float)System.Math.Sqrt(wdx * wdx + wdz * wdz);
        if (wlen < options.MinWallLengthMeters)
        {
            tx = tz = nx = nz = thick = 0;
            return false;
        }

        tx = wdx / wlen;
        tz = wdz / wlen;
        nx = -tz;
        nz = tx;
        thick = wall.Thickness > 1e-4f ? wall.Thickness : options.WallThicknessMeters;
        return true;
    }

    private static List<(float T0, float T1)> BuildMergedCover(
        float ax,
        float az,
        float tx,
        float tz,
        float nx,
        float nz,
        float thick,
        float wlen,
        List<WallFace> faces)
    {
        var cover = CollectCoverIntervals(ax, az, tx, tz, nx, nz, thick, wlen, faces);
        if (cover.Count == 0)
            return cover;

        cover.Sort((a, b) => a.T0.CompareTo(b.T0));
        return MergeCoverIntervals(cover);
    }

    private static List<(float T0, float T1)> CollectCoverIntervals(
        float ax,
        float az,
        float tx,
        float tz,
        float nx,
        float nz,
        float thick,
        float wlen,
        List<WallFace> faces)
    {
        var cover = new List<(float T0, float T1)>();
        foreach (var face in faces)
        {
            if (System.Math.Abs(face.Tx * tx + face.Tz * tz) < 0.95f)
                continue;
            var lat = System.Math.Abs((face.Mx - ax) * nx + (face.Mz - az) * nz);
            if (lat > thick * 0.5f + 0.25f)
                continue;

            var t0 = Project(ax, az, tx, tz, face.Ax, face.Az);
            var t1 = Project(ax, az, tx, tz, face.Bx, face.Bz);
            if (t0 > t1) (t0, t1) = (t1, t0);
            t0 = System.Math.Clamp(t0, 0f, wlen);
            t1 = System.Math.Clamp(t1, 0f, wlen);
            if (t1 - t0 < 0.05f)
                continue;
            cover.Add((t0, t1));
        }

        return cover;
    }

    private static List<(float T0, float T1)> MergeCoverIntervals(List<(float T0, float T1)> cover)
    {
        var merged = new List<(float T0, float T1)>();
        foreach (var c in cover)
        {
            if (merged.Count > 0 && c.T0 <= merged[^1].T1 + 0.03f)
                merged[^1] = (merged[^1].T0, System.Math.Max(merged[^1].T1, c.T1));
            else
                merged.Add(c);
        }

        return merged;
    }

    private static float Project(float ax, float az, float tx, float tz, float x, float z) =>
        (x - ax) * tx + (z - az) * tz;

    internal static int TryEmit(
        CadDocument doc,
        Guid layerId,
        CadEntity wall,
        float ax,
        float az,
        float tx,
        float tz,
        float nx,
        float nz,
        float thick,
        float wlen,
        float g0,
        float g1,
        DxfImportOptions options,
        string? kindOverride = null,
        bool allowNearEnd = false)
    {
        if (!TryNormalizeGap(g0, g1, wlen, options, allowNearEnd, out g0, out g1, out var glen))
            return 0;

        if (IsDuplicateOpening(doc, wall, ax, az, tx, tz, g0, g1, options))
            return 0;

        return AddOpeningEntity(doc, layerId, wall, ax, az, tx, tz, nx, nz, thick, g0, g1, glen, kindOverride);
    }

    private static bool TryNormalizeGap(
        float g0,
        float g1,
        float wlen,
        DxfImportOptions options,
        bool allowNearEnd,
        out float ng0,
        out float ng1,
        out float glen)
    {
        ng0 = g0;
        ng1 = g1;
        glen = g1 - g0;
        if (glen < options.MinOpeningLengthMeters || glen > options.MaxOpeningLengthMeters)
            return false;
        if (!allowNearEnd && (g0 < 0.15f || g1 > wlen - 0.15f) && glen < 0.85f)
            return false;
        if (g0 < -0.05f || g1 > wlen + 0.05f)
            return false;
        ng0 = System.Math.Clamp(g0, 0f, wlen);
        ng1 = System.Math.Clamp(g1, 0f, wlen);
        glen = ng1 - ng0;
        return glen >= options.MinOpeningLengthMeters;
    }

    private static bool IsDuplicateOpening(
        CadDocument doc,
        CadEntity wall,
        float ax,
        float az,
        float tx,
        float tz,
        float g0,
        float g1,
        DxfImportOptions options)
    {
        var midX = ax + tx * ((g0 + g1) * 0.5f);
        var midZ = az + tz * ((g0 + g1) * 0.5f);
        foreach (var op in doc.Entities.Where(e => e.Kind == "opening" && e.HostWallId == wall.Id))
        {
            if (op.Footprint is not { Count: >= 2 }) continue;
            var ox = op.Footprint.Average(p => p[0]);
            var oz = op.Footprint.Average(p => p.Length > 2 ? p[2] : p[1]);
            if (System.Math.Abs(ox - midX) + System.Math.Abs(oz - midZ) <= options.OpeningDedupeMeters)
                return true;
        }

        return false;
    }

    private static int AddOpeningEntity(
        CadDocument doc,
        Guid layerId,
        CadEntity wall,
        float ax,
        float az,
        float tx,
        float tz,
        float nx,
        float nz,
        float thick,
        float g0,
        float g1,
        float glen,
        string? kindOverride)
    {
        var ox0 = ax + tx * g0;
        var oz0 = az + tz * g0;
        var ox1 = ax + tx * g1;
        var oz1 = az + tz * g1;
        var halfD = System.Math.Max(thick * 0.55f, 0.06f);
        var kind = kindOverride ?? DxfOpeningKinds.Classify(glen, layerHint: null);
        var n = doc.Entities.Count(e => e.Kind == "opening") + 1;
        doc.Entities.Add(new CadEntity
        {
            Kind = "opening",
            Name = $"{kind}-{n}",
            OpeningType = kind,
            Level = 0,
            Height = kind is "window" ? 1.2f : 2.1f,
            Thickness = glen,
            Footprint =
            [
                [ox0 + nx * halfD, 0f, oz0 + nz * halfD],
                [ox1 + nx * halfD, 0f, oz1 + nz * halfD],
                [ox1 - nx * halfD, 0f, oz1 - nz * halfD],
                [ox0 - nx * halfD, 0f, oz0 - nz * halfD],
            ],
            HostWallId = wall.Id,
            LayerId = layerId,
        });
        return 1;
    }
}