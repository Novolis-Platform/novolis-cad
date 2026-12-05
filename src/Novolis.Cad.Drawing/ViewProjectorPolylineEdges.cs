using System.Numerics;

namespace Novolis.Cad.Drawing;

internal static class ViewProjectorPolylineEdges
{
    public static ViewProjectorOrthographic.BoundsTracker Append(
        DrawableGeometry g,
        IReadOnlyList<Vector3[]> polys,
        StandardViewOrientation orientation,
        List<ViewProjector.ProjectedSegment> segments,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        foreach (var poly in polys)
        {
            for (var i = 0; i + 1 < poly.Length; i++)
            {
                var a = ViewProjector.Map(poly[i], orientation);
                var b = ViewProjector.Map(poly[i + 1], orientation);
                tracker = tracker.Track(a).Track(b);
                segments.Add(new ViewProjector.ProjectedSegment(a, b, g.SourceEntityId, g.SourceName, false));
            }
        }

        return tracker;
    }

    public static void AddSegment(
        List<ViewProjector.ProjectedSegment> segments,
        ViewProjector.ViewPoint2 a,
        ViewProjector.ViewPoint2 b,
        DrawableGeometry g,
        bool section)
    {
        var du = a.U - b.U;
        var dv = a.V - b.V;
        if (du * du + dv * dv < 1e-12f)
            return;
        segments.Add(new ViewProjector.ProjectedSegment(a, b, g.SourceEntityId, g.SourceName, section));
    }
}