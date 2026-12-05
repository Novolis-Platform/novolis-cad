using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfWallEndpointWeld
{
    internal static int WeldNearbyEndpoints(List<CadEntity> walls, float tol, DxfImportOptions options)
    {
        var ends = CollectEndpoints(walls);
        var welds = 0;
        var used = new bool[ends.Count];
        var tol2 = tol * tol;

        for (var i = 0; i < ends.Count; i++)
        {
            if (used[i]) continue;
            var cluster = BuildCluster(ends, used, i, tol2);
            if (cluster.Count < 2)
                continue;

            if (ShouldSkipCluster(ends, cluster, options))
            {
                MarkUsed(used, cluster);
                continue;
            }

            welds += WeldCluster(ends, cluster, used);
        }

        return welds;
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

    private static List<int> BuildCluster(
        List<(CadEntity Wall, bool IsA, float X, float Z)> ends,
        bool[] used,
        int i,
        float tol2)
    {
        var cluster = new List<int> { i };
        for (var j = i + 1; j < ends.Count; j++)
        {
            if (used[j]) continue;
            var dx = ends[i].X - ends[j].X;
            var dz = ends[i].Z - ends[j].Z;
            if (dx * dx + dz * dz <= tol2)
                cluster.Add(j);
        }

        return cluster;
    }

    private static bool ShouldSkipCluster(
        List<(CadEntity Wall, bool IsA, float X, float Z)> ends,
        List<int> cluster,
        DxfImportOptions options)
    {
        for (var a = 0; a < cluster.Count; a++)
        {
            for (var b = a + 1; b < cluster.Count; b++)
            {
                var wa = ends[cluster[a]].Wall;
                var wb = ends[cluster[b]].Wall;
                if (ReferenceEquals(wa, wb)) continue;
                if (DxfWallCollinearOpeningGap.TryGap(wa, wb, options, out _, out _, out _, out _))
                    return true;
            }
        }

        return false;
    }

    private static void MarkUsed(bool[] used, List<int> cluster)
    {
        foreach (var k in cluster)
            used[k] = true;
    }

    private static int WeldCluster(
        List<(CadEntity Wall, bool IsA, float X, float Z)> ends,
        List<int> cluster,
        bool[] used)
    {
        var welds = 0;
        var cx = cluster.Average(k => ends[k].X);
        var cz = cluster.Average(k => ends[k].Z);
        foreach (var k in cluster)
        {
            used[k] = true;
            var e = ends[k];
            if (!DxfWallEndpointGeometry.TryMoveEndpoint(e.Wall, e.IsA, cx, cz))
                continue;
            welds++;
        }

        return welds;
    }
}