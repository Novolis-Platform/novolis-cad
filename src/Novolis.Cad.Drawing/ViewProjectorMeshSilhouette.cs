using System.Numerics;

namespace Novolis.Cad.Drawing;

internal static class ViewProjectorMeshSilhouette
{
    public static ViewProjectorOrthographic.BoundsTracker Process(
        DrawableGeometry g,
        Vector3[] verts,
        int[] idx,
        StandardViewOrientation orientation,
        Vector3 viewDir,
        bool includeFilledTriangles,
        List<ViewProjector.ProjectedSegment> segments,
        List<ViewProjector.ProjectedTriangle> tris,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        var edgeFacing = new Dictionary<(int, int), List<int>>();
        for (var i = 0; i + 2 < idx.Length; i += 3)
        {
            if (!TryTriangleFacing(verts, idx, i, viewDir, out var facing, out var w0, out var w1, out var w2))
                continue;

            var a = ViewProjector.Map(w0, orientation);
            var b = ViewProjector.Map(w1, orientation);
            var c = ViewProjector.Map(w2, orientation);
            tracker = tracker.Track(a).Track(b).Track(c);
            if (includeFilledTriangles && facing > 0)
                tris.Add(new ViewProjector.ProjectedTriangle(a, b, c, g.SourceEntityId, g.SourceName));

            AccumulateEdge(edgeFacing, idx[i], idx[i + 1], facing);
            AccumulateEdge(edgeFacing, idx[i + 1], idx[i + 2], facing);
            AccumulateEdge(edgeFacing, idx[i + 2], idx[i], facing);
        }

        return EmitSilhouetteEdges(g, verts, orientation, edgeFacing, segments, tracker);
    }

    public static ViewProjectorOrthographic.BoundsTracker TrackVertexBounds(
        Vector3[] vTrack,
        StandardViewOrientation orientation,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        foreach (var p in vTrack)
            tracker = tracker.Track(ViewProjector.Map(p, orientation));
        return tracker;
    }

    private static bool TryTriangleFacing(
        Vector3[] verts,
        int[] idx,
        int triStart,
        Vector3 viewDir,
        out int facing,
        out Vector3 w0,
        out Vector3 w1,
        out Vector3 w2)
    {
        facing = 0;
        w0 = w1 = w2 = default;
        var i0 = idx[triStart];
        var i1 = idx[triStart + 1];
        var i2 = idx[triStart + 2];
        if (i0 < 0 || i1 < 0 || i2 < 0
            || i0 >= verts.Length || i1 >= verts.Length || i2 >= verts.Length)
            return false;

        w0 = verts[i0];
        w1 = verts[i1];
        w2 = verts[i2];
        var n = Vector3.Cross(w1 - w0, w2 - w0);
        if (n.LengthSquared() < 1e-14f)
            return false;
        n = Vector3.Normalize(n);
        facing = Vector3.Dot(n, viewDir) >= 0f ? 1 : -1;
        return true;
    }

    private static ViewProjectorOrthographic.BoundsTracker EmitSilhouetteEdges(
        DrawableGeometry g,
        Vector3[] verts,
        StandardViewOrientation orientation,
        Dictionary<(int, int), List<int>> edgeFacing,
        List<ViewProjector.ProjectedSegment> segments,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        foreach (var ((ia, ib), facings) in edgeFacing)
        {
            if (!IsSilhouetteEdge(facings))
                continue;
            var a = ViewProjector.Map(verts[ia], orientation);
            var b = ViewProjector.Map(verts[ib], orientation);
            ViewProjectorPolylineEdges.AddSegment(segments, a, b, g, false);
        }

        return tracker;
    }

    private static bool IsSilhouetteEdge(List<int> facings)
    {
        var front = facings.Count(f => f > 0);
        var back = facings.Count(f => f < 0);
        return facings.Count == 1 || (front > 0 && back > 0);
    }

    private static void AccumulateEdge(Dictionary<(int, int), List<int>> map, int a, int b, int facing)
    {
        var key = a < b ? (a, b) : (b, a);
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        list.Add(facing);
    }
}