using System.Numerics;

namespace Novolis.Cad.Drawing;

internal static class ViewProjectorDrawablePass
{
    public static ViewProjectorOrthographic.BoundsTracker Project(
        DrawableGeometry g,
        StandardViewOrientation orientation,
        ViewProjector.EdgeMode edges,
        Vector3 viewDir,
        bool includeFilledTriangles,
        List<ViewProjector.ProjectedSegment> segments,
        List<ViewProjector.ProjectedTriangle> tris,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        var skipMeshEdges = g.Kind == DrawablePrimitiveKind.Box && g.Polylines is { Count: > 0 };
        tracker = ProjectMeshOrBounds(
            g, orientation, edges, viewDir, includeFilledTriangles, skipMeshEdges, segments, tris, tracker);

        if (edges is ViewProjector.EdgeMode.PolylinesOnly or ViewProjector.EdgeMode.SilhouetteAndPolylines
            && g.Polylines is { } polys)
        {
            tracker = ViewProjectorPolylineEdges.Append(g, polys, orientation, segments, tracker);
        }

        return tracker;
    }

    private static ViewProjectorOrthographic.BoundsTracker ProjectMeshOrBounds(
        DrawableGeometry g,
        StandardViewOrientation orientation,
        ViewProjector.EdgeMode edges,
        Vector3 viewDir,
        bool includeFilledTriangles,
        bool skipMeshEdges,
        List<ViewProjector.ProjectedSegment> segments,
        List<ViewProjector.ProjectedTriangle> tris,
        ViewProjectorOrthographic.BoundsTracker tracker)
    {
        if (!skipMeshEdges
            && edges is ViewProjector.EdgeMode.Silhouette or ViewProjector.EdgeMode.SilhouetteAndPolylines
            && g.Vertices is { Length: > 0 } verts
            && g.Indices is { Length: >= 3 } idx)
        {
            return ViewProjectorMeshSilhouette.Process(
                g, verts, idx, orientation, viewDir, includeFilledTriangles, segments, tris, tracker);
        }

        if (g.Vertices is { Length: > 0 } vTrack)
            return ViewProjectorMeshSilhouette.TrackVertexBounds(vTrack, orientation, tracker);

        return tracker;
    }
}