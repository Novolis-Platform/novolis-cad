using System.Numerics;

namespace Novolis.Cad.Drawing;

/// <summary>Single generic orthographic projection into a 2D view plane.</summary>
public static class ViewProjector
{
    public readonly record struct ViewPoint2(float U, float V, float Depth);

    public readonly record struct ProjectedSegment(
        ViewPoint2 A,
        ViewPoint2 B,
        Guid SourceEntityId,
        string SourceName,
        bool IsSectionCut);

    public readonly record struct ProjectedTriangle(
        ViewPoint2 A,
        ViewPoint2 B,
        ViewPoint2 C,
        Guid SourceEntityId,
        string SourceName);

    public readonly record struct ProjectionResult(
        IReadOnlyList<ProjectedSegment> Segments,
        IReadOnlyList<ProjectedTriangle> FilledTriangles,
        DrawingBounds3 WorldBounds,
        float MinU,
        float MaxU,
        float MinV,
        float MaxV);

    public enum EdgeMode
    {
        /// <summary>Camera-facing silhouette edges only (no triangulation seams).</summary>
        Silhouette,
        /// <summary>Explicit polylines only (paths / box wires) — for location context overlays.</summary>
        PolylinesOnly,
        /// <summary>Silhouette + polylines.</summary>
        SilhouetteAndPolylines,
    }

    public static ProjectionResult ProjectOrthographic(
        IReadOnlyList<DrawableGeometry> geometry,
        StandardViewOrientation orientation,
        EdgeMode edges = EdgeMode.SilhouetteAndPolylines,
        bool includeFilledTriangles = true) =>
        ViewProjectorOrthographic.Run(geometry, orientation, edges, includeFilledTriangles);

    public static Vector3 ViewDirection(StandardViewOrientation orientation) =>
        orientation switch
        {
            StandardViewOrientation.PlanSternLeft => -Vector3.UnitY,
            StandardViewOrientation.ProfileSternLeft => -Vector3.UnitX, // looking toward port from starboard
            StandardViewOrientation.TransverseLookingAft => -Vector3.UnitZ,
            StandardViewOrientation.TransverseLookingForward => Vector3.UnitZ,
            _ => -Vector3.UnitX,
        };

    /// <summary>
    /// Orthographic view coords. For plan/profile, +U is toward the bow so FitAndDraw
    /// (page X ∝ U) matches ISO 128-15 stern-left / bow-right used by <c>ShipX(zFromStem)</c>.
    /// CAD +Z points bow-ward from midships — do not treat world.Z as zFromStem.
    /// </summary>
    public static ViewPoint2 Map(Vector3 world, StandardViewOrientation orientation) =>
        orientation switch
        {
            // U = world.Z (bow +) → right; V = −X (starboard down when bow is right).
            StandardViewOrientation.PlanSternLeft =>
                new ViewPoint2(world.Z, -world.X, world.Y),
            StandardViewOrientation.ProfileSternLeft =>
                new ViewPoint2(world.Z, world.Y, world.X),
            // Looking aft: observer toward bow looking −Z; +X stbd → left on page (existing sheets).
            StandardViewOrientation.TransverseLookingAft =>
                new ViewPoint2(-world.X, world.Y, -world.Z),
            StandardViewOrientation.TransverseLookingForward =>
                new ViewPoint2(world.X, world.Y, world.Z),
            _ => new ViewPoint2(world.Z, world.Y, world.X),
        };

}
