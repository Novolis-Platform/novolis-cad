using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Apply a placement to every entity in a document.
/// Yaw is about +Y. Boxes stay axis-aligned: quarter turns swap X/Z extents;
/// other yaw is baked to a mesh because tessellation ignores box <c>RotationY</c>.
/// </summary>
public static class CadDocumentXform
{
    private const float Quarter = MathF.PI / 2f;
    private const float Epsilon = 1e-4f;

    public static void Apply(CadDocument document, CadTransform transform)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(transform);
        RequireUnitScale(transform);
        var yaw = YawOf(transform);
        var origin = CadVec.To(transform.Center);
        foreach (var entity in document.Entities)
            Apply(entity, origin, yaw);
    }

    public static void Apply(CadEntity entity, Vector3 origin, float yawRadians)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var kind = entity.Kind.ToLowerInvariant();
        if (kind is "box" or "wedge")
        {
            TransformBox(entity, origin, yawRadians, kind == "wedge");
            TransformShared(entity, origin, yawRadians);
            return;
        }

        if(entity.SolidKernel!=null)
        {
            if(yawRadians!=0)throw new InvalidOperationException("Rotate a feature solid through an assembly instance");
            entity.SolidOffset=CadVec.From(origin+(entity.SolidOffset==null?Vector3.Zero:CadVec.To(entity.SolidOffset)));
            if(entity.SolidKernel is not ("weldStock" or "grating") && entity.Points is {Count:>0})
                TransformVec(entity.Points[0],origin,0,point:true);
            TransformVec(entity.A,origin,0,point:true);
            TransformVec(entity.B,origin,0,point:true);
            CadFeatureSolid.Rebuild(entity);
        }
        else TransformWorldPoints(entity, origin, yawRadians);
        TransformShared(entity, origin, yawRadians);
        if (kind == "mannequin")
            entity.RotationY += yawRadians * (180f / MathF.PI);
        else if (MathF.Abs(entity.RotationY) > Epsilon || MathF.Abs(yawRadians) > Epsilon)
        {
            if (kind is not "cylinder" and not "sphere" and not "cone")
                entity.RotationY += yawRadians;
        }

        ComposePlacement(entity.Transform, origin, yawRadians);
        ComposePlacement(entity.BaseTransform, origin, yawRadians);
        if (entity.Axis is { Length: >= 3 })
            entity.Axis = CadVec.From(RotateDir(CadVec.To(entity.Axis), yawRadians));
        if (entity.Spacing is { Length: >= 3 })
            entity.Spacing = CadVec.From(RotateDir(CadVec.To(entity.Spacing), yawRadians));
    }

    public static Vector3 TransformPoint(Vector3 point, Vector3 origin, float yawRadians) =>
        Rotate(point, yawRadians) + origin;

    public static Vector3 Rotate(Vector3 point, float yawRadians)
    {
        var c = MathF.Cos(yawRadians);
        var s = MathF.Sin(yawRadians);
        return new Vector3(point.X * c + point.Z * s, point.Y, -point.X * s + point.Z * c);
    }

    private static Vector3 RotateDir(Vector3 direction, float yawRadians) => Rotate(direction, yawRadians);

    private static void RequireUnitScale(CadTransform transform)
    {
        if (transform.Scale is not { Length: >= 3 } scale)
            return;
        if (MathF.Abs(scale[0] - 1f) > Epsilon || MathF.Abs(scale[1] - 1f) > Epsilon || MathF.Abs(scale[2] - 1f) > Epsilon)
            throw new InvalidOperationException("Insert scale must stay 1. Author a separate unit file for a size variant.");
    }

    private static float YawOf(CadTransform transform)
    {
        if (transform.RotationQuat is { Length: >= 4 } quat)
        {
            var q = new Quaternion(quat[0], quat[1], quat[2], quat[3]);
            if (MathF.Abs(q.X) > Epsilon || MathF.Abs(q.Z) > Epsilon)
                throw new InvalidOperationException("Insert rotation must be yaw about +Y.");
            var yaw = 2f * MathF.Atan2(q.Y, q.W);
            return yaw + (transform.RotationY ?? 0f);
        }

        return transform.RotationY ?? 0f;
    }

    private static void TransformBox(CadEntity entity, Vector3 origin, float yawRadians, bool wedge)
    {
        if (!CadShipGeometry.TryGetBox(entity, out var center, out var halfExtents))
            throw new InvalidOperationException($"Box '{entity.Name ?? entity.Id.ToString("N")}' has no center and half extents.");

        var totalYaw = yawRadians + entity.RotationY;
        var placed = TransformPoint(center, origin, yawRadians);
        if (TryQuarterTurns(totalYaw, out var quarters))
        {
            if ((quarters & 1) == 1)
                halfExtents = new Vector3(halfExtents.Z, halfExtents.Y, halfExtents.X);
            WriteBox(entity, placed, halfExtents);
            entity.RotationY = 0f;
            TransformAabb(entity, origin, yawRadians);
            return;
        }

        BakeBox(entity, placed, halfExtents, totalYaw, wedge);
    }

    private static bool TryQuarterTurns(float yawRadians, out int quarters)
    {
        var turns = yawRadians / Quarter;
        var nearest = (int)MathF.Round(turns);
        quarters = ((nearest % 4) + 4) % 4;
        return MathF.Abs(turns - nearest) <= 1e-3f;
    }

    private static void WriteBox(CadEntity entity, Vector3 center, Vector3 halfExtents)
    {
        var usedAnalytic = entity.Center is not null && entity.HalfExtents is { Length: >= 3 };
        var usedShip = entity.Points is { Count: >= 2 };
        if (usedAnalytic || !usedShip)
        {
            entity.Center = CadVec.From(center);
            entity.HalfExtents = CadVec.From(halfExtents);
        }

        if (usedShip)
        {
            entity.Points![0] = CadVec.From(center);
            entity.Points[1] = CadVec.From(halfExtents);
        }
    }

    private static void BakeBox(CadEntity entity, Vector3 center, Vector3 halfExtents, float yawRadians, bool wedge)
    {
        Vector3[] local = wedge
            ?
            [
                new(-halfExtents.X, -halfExtents.Y, -halfExtents.Z),
                new(halfExtents.X, -halfExtents.Y, -halfExtents.Z),
                new(halfExtents.X, -halfExtents.Y, halfExtents.Z),
                new(-halfExtents.X, -halfExtents.Y, halfExtents.Z),
                new(-halfExtents.X, halfExtents.Y, -halfExtents.Z),
                new(halfExtents.X, halfExtents.Y, -halfExtents.Z),
            ]
            :
            [
                new(-halfExtents.X, -halfExtents.Y, -halfExtents.Z),
                new(halfExtents.X, -halfExtents.Y, -halfExtents.Z),
                new(halfExtents.X, halfExtents.Y, -halfExtents.Z),
                new(-halfExtents.X, halfExtents.Y, -halfExtents.Z),
                new(-halfExtents.X, -halfExtents.Y, halfExtents.Z),
                new(halfExtents.X, -halfExtents.Y, halfExtents.Z),
                new(halfExtents.X, halfExtents.Y, halfExtents.Z),
                new(-halfExtents.X, halfExtents.Y, halfExtents.Z),
            ];
        int[] indices = wedge
            ?
            [
                0, 1, 2, 0, 2, 3,
                0, 5, 1, 0, 4, 5,
                0, 3, 4,
                1, 5, 2,
                3, 5, 4, 3, 2, 5,
            ]
            :
            [
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 5, 4, 0, 1, 5,
                2, 7, 6, 2, 3, 7,
                0, 7, 3, 0, 4, 7,
                1, 6, 5, 1, 2, 6,
            ];

        entity.Kind = "mesh";
        entity.MeshVertices = local.Select(v => CadVec.From(Rotate(v, yawRadians) + center)).ToList();
        entity.MeshIndices = [.. indices];
        entity.Center = null;
        entity.HalfExtents = null;
        entity.Points = null;
        entity.Min = null;
        entity.Max = null;
        entity.RotationY = 0f;
    }

    private static void TransformWorldPoints(CadEntity entity, Vector3 origin, float yawRadians)
    {
        TransformVec(entity.A, origin, yawRadians, point: true);
        TransformVec(entity.B, origin, yawRadians, point: true);
        TransformVec(entity.Center, origin, yawRadians, point: true);
        TransformVec(entity.PlanePoint, origin, yawRadians, point: true);
        TransformAll(entity.Points, origin, yawRadians, point: true);
        TransformAll(entity.ControlPoints, origin, yawRadians, point: true);
        TransformAll(entity.FitPoints, origin, yawRadians, point: true);
        TransformAll(entity.Footprint, origin, yawRadians, point: true);
        TransformAll(entity.MeshVertices, origin, yawRadians, point: true);
        TransformVec(entity.Normal, origin, yawRadians, point: false);
        TransformAabb(entity, origin, yawRadians);
    }

    private static void TransformShared(CadEntity entity, Vector3 origin, float yawRadians)
    {
        if (entity.Hooks is not null)
        {
            foreach (var hook in entity.Hooks)
            {
                TransformVec(hook.Position, origin, yawRadians, point: true);
                TransformVec(hook.Normal, origin, yawRadians, point: false);
            }
        }

        if (entity.Leaves is not null)
        {
            foreach (var leaf in entity.Leaves)
            {
                TransformVec(leaf.Hinge, origin, yawRadians, point: true);
                TransformVec(leaf.Latch, origin, yawRadians, point: true);
                if (leaf.Swing is not null)
                {
                    TransformVec(leaf.Swing.Axis, origin, yawRadians, point: false);
                    TransformVec(leaf.Swing.Direction, origin, yawRadians, point: false);
                }
            }
        }

        if (entity.Swing is not null)
            TransformVec(entity.Swing.Direction, origin, yawRadians, point: false);

        if (entity.Travel is not null)
            TransformVec(entity.Travel.Axis, origin, yawRadians, point: false);
    }

    private static void TransformAabb(CadEntity entity, Vector3 origin, float yawRadians)
    {
        if (entity.Min is not { Length: >= 3 } || entity.Max is not { Length: >= 3 })
            return;
        var min = CadVec.To(entity.Min);
        var max = CadVec.To(entity.Max);
        var corners = new Vector3[]
        {
            new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z),
            new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(min.X, max.Y, max.Z), new(max.X, max.Y, max.Z),
        };
        var placed = corners.Select(c => TransformPoint(c, origin, yawRadians)).ToArray();
        var nextMin = placed[0];
        var nextMax = placed[0];
        for (var i = 1; i < placed.Length; i++)
        {
            nextMin = Vector3.Min(nextMin, placed[i]);
            nextMax = Vector3.Max(nextMax, placed[i]);
        }

        entity.Min = CadVec.From(nextMin);
        entity.Max = CadVec.From(nextMax);
    }

    private static void ComposePlacement(CadTransform? transform, Vector3 origin, float yawRadians)
    {
        if (transform is null)
            return;
        RequireUnitScale(transform);
        var local = CadVec.To(transform.Center);
        transform.Center = CadVec.From(TransformPoint(local, origin, yawRadians));
        transform.RotationY = (transform.RotationY ?? 0f) + yawRadians;
        transform.RotationQuat = null;
    }

    private static void TransformAll(IList<float[]>? points, Vector3 origin, float yawRadians, bool point)
    {
        if (points is null)
            return;
        foreach (var item in points)
            TransformVec(item, origin, yawRadians, point);
    }

    private static void TransformVec(float[]? value, Vector3 origin, float yawRadians, bool point)
    {
        if (value is not { Length: >= 3 })
            return;
        var next = point
            ? TransformPoint(CadVec.To(value), origin, yawRadians)
            : RotateDir(CadVec.To(value), yawRadians);
        value[0] = next.X;
        value[1] = next.Y;
        value[2] = next.Z;
    }
}
