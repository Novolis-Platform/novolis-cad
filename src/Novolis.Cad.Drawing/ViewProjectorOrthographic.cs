using System.Numerics;

namespace Novolis.Cad.Drawing;

internal static class ViewProjectorOrthographic
{
    internal readonly struct BoundsTracker
    {
        private readonly float _minU;
        private readonly float _maxU;
        private readonly float _minV;
        private readonly float _maxV;
        private readonly bool _hasAny;

        public BoundsTracker() : this(float.PositiveInfinity, float.NegativeInfinity, float.PositiveInfinity, float.NegativeInfinity, false)
        {
        }

        private BoundsTracker(float minU, float maxU, float minV, float maxV, bool hasAny)
        {
            _minU = minU;
            _maxU = maxU;
            _minV = minV;
            _maxV = maxV;
            _hasAny = hasAny;
        }

        public BoundsTracker Track(ViewProjector.ViewPoint2 p) =>
            new(
                System.Math.Min(_minU, p.U),
                System.Math.Max(_maxU, p.U),
                System.Math.Min(_minV, p.V),
                System.Math.Max(_maxV, p.V),
                true);

        public (float MinU, float MaxU, float MinV, float MaxV) FinalizeExtents()
        {
            if (!_hasAny || float.IsInfinity(_minU))
                return (0, 0, 0, 0);
            return (_minU, _maxU, _minV, _maxV);
        }
    }

    public static ViewProjector.ProjectionResult Run(
        IReadOnlyList<DrawableGeometry> geometry,
        StandardViewOrientation orientation,
        ViewProjector.EdgeMode edges,
        bool includeFilledTriangles)
    {
        var segments = new List<ViewProjector.ProjectedSegment>();
        var tris = new List<ViewProjector.ProjectedTriangle>();
        var world = DrawingBounds3.Empty;
        var tracker = new BoundsTracker();
        var viewDir = ViewProjector.ViewDirection(orientation);

        foreach (var g in geometry)
        {
            world = world.Union(g.Bounds);
            tracker = ViewProjectorDrawablePass.Project(
                g, orientation, edges, viewDir, includeFilledTriangles, segments, tris, tracker);
        }

        var (minU, maxU, minV, maxV) = tracker.FinalizeExtents();
        return new ViewProjector.ProjectionResult(segments, tris, world, minU, maxU, minV, maxV);
    }
}