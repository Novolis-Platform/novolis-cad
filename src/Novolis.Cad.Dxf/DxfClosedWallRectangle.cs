using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfClosedWallRectangle
{
    internal static bool TryAdd(
        CadDocument doc,
        Guid layerId,
        List<(double X, double Y)> pts,
        bool closed,
        double scale,
        DxfImportOptions options)
    {
        if (!TryNormalizeRing(pts, closed, out var ring))
            return false;
        if (!TryMeasureEdges(ring, scale, out var edges))
            return false;
        if (!TryClassifyEdges(edges, options, out var longA, out var longB, out var thick))
            return false;
        if (!TryCenterlineExtent(edges, longA, longB, options, out var mx, out var mz, out var tx, out var tz, out var tMin, out var tMax))
            return false;

        DxfWallEntityAdd.Add(
            doc, layerId,
            mx + tx * tMin, mz + tz * tMin,
            mx + tx * tMax, mz + tz * tMax,
            thick, options);
        return true;
    }

    private static bool TryNormalizeRing(List<(double X, double Y)> pts, bool closed, out List<(double X, double Y)> ring)
    {
        ring = pts;
        if (!closed || pts.Count is < 4 or > 5)
            return false;

        if (ring.Count == 5
            && System.Math.Abs(ring[0].X - ring[^1].X) < 1e-6
            && System.Math.Abs(ring[0].Y - ring[^1].Y) < 1e-6)
            ring = ring.Take(4).ToList();
        return ring.Count == 4;
    }

    private static bool TryMeasureEdges(
        List<(double X, double Y)> ring,
        double scale,
        out (float Len, float Ax, float Az, float Bx, float Bz)[] edges)
    {
        edges = new (float Len, float Ax, float Az, float Bx, float Bz)[4];
        for (var i = 0; i < 4; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % 4];
            var ax = (float)(a.X * scale);
            var az = (float)(a.Y * scale);
            var bx = (float)(b.X * scale);
            var bz = (float)(b.Y * scale);
            var dx = bx - ax;
            var dz = bz - az;
            edges[i] = ((float)System.Math.Sqrt(dx * dx + dz * dz), ax, az, bx, bz);
        }

        return true;
    }

    private static bool TryClassifyEdges(
        (float Len, float Ax, float Az, float Bx, float Bz)[] edges,
        DxfImportOptions options,
        out (float Len, float Ax, float Az, float Bx, float Bz) longA,
        out (float Len, float Ax, float Az, float Bx, float Bz) longB,
        out float thick)
    {
        var ordered = edges.Select((e, i) => (e, i)).OrderByDescending(t => t.e.Len).ToArray();
        longA = ordered[0].e;
        longB = ordered[1].e;
        thick = ordered[2].e.Len;
        if (longA.Len < options.MinWallLengthMeters)
            return false;
        if (thick < options.MinWallThicknessMeters || thick > options.MaxWallThicknessMeters)
            return false;
        if (longB.Len < longA.Len * 0.55f)
            return false;
        if (System.Math.Abs(ordered[2].e.Len - ordered[3].e.Len) > options.MaxWallThicknessMeters * 0.35f)
            return false;
        return true;
    }

    private static bool TryCenterlineExtent(
        (float Len, float Ax, float Az, float Bx, float Bz)[] edges,
        (float Len, float Ax, float Az, float Bx, float Bz) longA,
        (float Len, float Ax, float Az, float Bx, float Bz) longB,
        DxfImportOptions options,
        out float mx,
        out float mz,
        out float tx,
        out float tz,
        out float tMin,
        out float tMax)
    {
        mx = (longA.Ax + longA.Bx + longB.Ax + longB.Bx) * 0.25f;
        mz = (longA.Az + longA.Bz + longB.Az + longB.Bz) * 0.25f;
        var ldx = longA.Bx - longA.Ax;
        var ldz = longA.Bz - longA.Az;
        var llen = longA.Len;
        tx = ldx / llen;
        tz = ldz / llen;

        tMin = float.PositiveInfinity;
        tMax = float.NegativeInfinity;
        foreach (var e in edges)
        {
            foreach (var (x, z) in new[] { (e.Ax, e.Az), (e.Bx, e.Bz) })
            {
                var t = (x - mx) * tx + (z - mz) * tz;
                tMin = System.Math.Min(tMin, t);
                tMax = System.Math.Max(tMax, t);
            }
        }

        return tMax - tMin >= options.MinWallLengthMeters;
    }
}