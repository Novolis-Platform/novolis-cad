using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Closed and swung leaf frames in document space.</summary>
public static class CadLeafPose
{
    public static Vector3[] Corners(CadLeaf leaf, float? degrees = null, float? percent = null)
    {
        ArgumentNullException.ThrowIfNull(leaf);
        var frame = Frame(leaf);
        var closed = ClosedCorners(leaf, frame);
        if (leaf.Swing.IsSlide)
            return Slide(closed, leaf, percent);
        var angle = leaf.Swing.Clamp(degrees ?? leaf.Swing.Degrees) * (MathF.PI / 180f);
        if (MathF.Abs(angle) < 1e-6f)
            return closed;
        return Swing(closed, frame, leaf, angle);
    }

    public static Vector3 Axis(CadLeaf leaf)
    {
        var axis = CadVec.To(leaf.Swing.Axis);
        return axis.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(axis);
    }

    private static LeafFrame Frame(CadLeaf leaf)
    {
        var hinge = CadVec.To(leaf.Hinge);
        var latch = CadVec.To(leaf.Latch);
        var axis = Axis(leaf);
        var widthDir = WidthDirection(leaf, hinge, latch, axis);
        var heightDir = HeightDirection(leaf, hinge, latch, axis);
        var thickDir = ThicknessDirection(leaf, widthDir, heightDir);
        return new LeafFrame(hinge, axis, widthDir, heightDir, thickDir);
    }

    private static Vector3[] ClosedCorners(CadLeaf leaf, LeafFrame frame)
    {
        var w = MathF.Max(0.02f, leaf.Width);
        var h = MathF.Max(0.02f, leaf.Height);
        var t = MathF.Max(0.01f, leaf.Thickness);
        var closed = new Vector3[8];
        var i = 0;
        foreach (var u in new[] { 0f, w })
        foreach (var v in new[] { 0f, h })
        foreach (var n in new[] { 0f, t })
            closed[i++] = frame.Hinge + frame.WidthDir * u + frame.HeightDir * v + frame.ThickDir * n;
        return closed;
    }

    private static Vector3[] Slide(Vector3[] closed, CadLeaf leaf, float? percent)
    {
        var amount = leaf.Swing.ClampPercent(percent ?? leaf.Swing.Percent) / 100f;
        var travel = CadVec.To(leaf.Swing.Direction);
        if (travel.LengthSquared() < 1e-8f || MathF.Abs(amount) < 1e-6f)
            return closed;
        var delta = Vector3.Normalize(travel) * (leaf.Swing.TravelMeters * amount);
        for (var i = 0; i < closed.Length; i++)
            closed[i] += delta;
        return closed;
    }

    private static Vector3[] Swing(Vector3[] closed, LeafFrame frame, CadLeaf leaf, float angle)
    {
        var freeEdge = leaf.Hand.Equals("bottom", StringComparison.OrdinalIgnoreCase)
            ? frame.HeightDir
            : frame.WidthDir;
        var signed = SignedAngle(frame.Axis, freeEdge, CadVec.To(leaf.Swing.Direction), angle);
        var rotation = Matrix4x4.CreateFromAxisAngle(frame.Axis, signed);
        for (var c = 0; c < closed.Length; c++)
            closed[c] = frame.Hinge + Vector3.Transform(closed[c] - frame.Hinge, rotation);
        return closed;
    }

    private static Vector3 ThicknessDirection(CadLeaf leaf, Vector3 widthDir, Vector3 heightDir)
    {
        var thickDir = Vector3.Normalize(Vector3.Cross(widthDir, heightDir));
        if (thickDir.LengthSquared() < 1e-8f)
            thickDir = CadVec.To(leaf.Swing.Direction);
        if (leaf.Face.Equals("in", StringComparison.OrdinalIgnoreCase))
            thickDir = -thickDir;
        return thickDir;
    }

    private static Vector3 WidthDirection(CadLeaf leaf, Vector3 hinge, Vector3 latch, Vector3 axis)
    {
        if (leaf.Hand.Equals("bottom", StringComparison.OrdinalIgnoreCase))
            return axis;
        var along = latch - hinge;
        along -= axis * Vector3.Dot(along, axis);
        return along.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(along);
    }

    private static Vector3 HeightDirection(CadLeaf leaf, Vector3 hinge, Vector3 latch, Vector3 axis)
    {
        if (!leaf.Hand.Equals("bottom", StringComparison.OrdinalIgnoreCase))
            return axis;
        var up = latch - hinge;
        return up.LengthSquared() < 1e-8f ? Vector3.UnitY : Vector3.Normalize(up);
    }

    private static float SignedAngle(Vector3 axis, Vector3 from, Vector3 toward, float angle)
    {
        var cross = Vector3.Cross(from, toward);
        return Vector3.Dot(cross, axis) < 0f ? -angle : angle;
    }

    private readonly record struct LeafFrame(
        Vector3 Hinge,
        Vector3 Axis,
        Vector3 WidthDir,
        Vector3 HeightDir,
        Vector3 ThickDir);
}
