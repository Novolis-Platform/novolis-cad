using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallEndpointSnap
{
    internal static int SnapDanglingToWalls(List<CadEntity> walls, float maxDist, DxfImportOptions options)
    {
        var ends = CollectEndpoints(walls);
        var snaps = 0;
        const float joinTol2 = 0.05f * 0.05f;

        for (var i = 0; i < ends.Count; i++)
        {
            if (CountMates(ends, i, joinTol2) > 0)
                continue;

            var e = ends[i];
            if (DxfWallCollinearOpeningGap.HasOpeningSizedCollinearNeighbor(e.Wall, walls, options))
                continue;

            if (!TryBestProjection(e, walls, maxDist, out var bestX, out var bestZ))
                continue;
            if (!DxfWallEndpointGeometry.TryMoveEndpoint(e.Wall, e.IsA, bestX, bestZ))
                continue;
            snaps++;
        }

        return snaps;
    }

    private static List<(CadEntity Wall, bool IsA, float X, float Z)> CollectEndpoints(List<CadEntity> walls)
    {
        var ends = new List<(CadEntity Wall, bool IsA, float X, float Z)>(walls.Count * 2);
        foreach (var w in walls)
        {
            ends.Add((w, true, w.A![0], w.A[2]));
            ends.Add((w, false, w.B![0], w.B[2]));
        }

        return ends;
    }

    private static int CountMates(
        List<(CadEntity Wall, bool IsA, float X, float Z)> ends,
        int index,
        float tol2)
    {
        var mates = 0;
        for (var j = 0; j < ends.Count; j++)
        {
            if (index == j) continue;
            var dx = ends[index].X - ends[j].X;
            var dz = ends[index].Z - ends[j].Z;
            if (dx * dx + dz * dz <= tol2)
                mates++;
        }

        return mates;
    }

    private static bool TryBestProjection(
        (CadEntity Wall, bool IsA, float X, float Z) e,
        List<CadEntity> walls,
        float maxDist,
        out float bestX,
        out float bestZ)
    {
        bestX = bestZ = 0;
        var bestD = maxDist;
        foreach (var w in walls)
        {
            if (ReferenceEquals(w, e.Wall)) continue;
            if (!TryProjectOntoWall(e.X, e.Z, w, out var px, out var pz, out var d))
                continue;
            if (d >= bestD)
                continue;
            bestD = d;
            bestX = px;
            bestZ = pz;
        }

        return bestD < maxDist;
    }

    private static bool TryProjectOntoWall(float ex, float ez, CadEntity w, out float px, out float pz, out float d)
    {
        px = pz = 0;
        var ax = w.A![0];
        var az = w.A[2];
        var bx = w.B![0];
        var bz = w.B[2];
        var wdx = bx - ax;
        var wdz = bz - az;
        var wlen = (float)System.Math.Sqrt(wdx * wdx + wdz * wdz);
        if (wlen < 1e-4f)
        {
            d = float.MaxValue;
            return false;
        }

        var tx = wdx / wlen;
        var tz = wdz / wlen;
        var along = (ex - ax) * tx + (ez - az) * tz;
        if (along < -0.05f || along > wlen + 0.05f)
        {
            d = float.MaxValue;
            return false;
        }

        along = System.Math.Clamp(along, 0f, wlen);
        px = ax + tx * along;
        pz = az + tz * along;
        d = DxfWallEndpointGeometry.EndpointDist([ex, 0, ez], px, pz);
        return true;
    }
}