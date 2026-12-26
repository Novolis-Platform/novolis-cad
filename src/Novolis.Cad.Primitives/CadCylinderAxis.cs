using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Cylinder axis helpers. Missing or degenerate normals stay Y-up.</summary>
public static class CadCylinderAxis
{
    public static Vector3 Of(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var axis = CadVec.To(entity.Normal, Vector3.UnitY);
        return axis.LengthSquared() < 1e-10f ? Vector3.UnitY : Vector3.Normalize(axis);
    }

    public static Matrix4x4 Placement(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var center = CadVec.To(entity.Center);
        return RotationFromUnitY(Of(entity)) * Matrix4x4.CreateTranslation(center);
    }

    public static Matrix4x4 RotationFromUnitY(Vector3 axis)
    {
        axis = axis.LengthSquared() < 1e-10f ? Vector3.UnitY : Vector3.Normalize(axis);
        var y = Vector3.UnitY;
        var dot = System.Math.Clamp(Vector3.Dot(y, axis), -1f, 1f);
        if (dot > 0.9999f)
            return Matrix4x4.Identity;
        if (dot < -0.9999f)
            return Matrix4x4.CreateRotationX(MathF.PI);

        var cross = Vector3.Normalize(Vector3.Cross(y, axis));
        return Matrix4x4.CreateFromAxisAngle(cross, MathF.Acos(dot));
    }

    public static void Basis(Vector3 axis, out Vector3 u, out Vector3 v)
    {
        axis = axis.LengthSquared() < 1e-10f ? Vector3.UnitY : Vector3.Normalize(axis);
        var helper = MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        u = Vector3.Normalize(Vector3.Cross(helper, axis));
        v = Vector3.Normalize(Vector3.Cross(axis, u));
    }

    public static void GetBounds(CadEntity entity, out Vector3 min, out Vector3 max)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var center = CadVec.To(entity.Center);
        var axis = Of(entity);
        var radius = MathF.Max(entity.Radius, entity.RadiusTop);
        var half = entity.Height * 0.5f;
        var extent = new Vector3(
            AxisExtent(axis.X, half, radius),
            AxisExtent(axis.Y, half, radius),
            AxisExtent(axis.Z, half, radius));
        min = center - extent;
        max = center + extent;
    }

    private static float AxisExtent(float axisComponent, float halfHeight, float radius)
    {
        var radial = MathF.Sqrt(MathF.Max(0f, 1f - axisComponent * axisComponent));
        return MathF.Abs(axisComponent) * halfHeight + radius * radial;
    }
}
