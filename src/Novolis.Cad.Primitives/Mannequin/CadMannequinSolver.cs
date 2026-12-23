using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Forward kinematics for the CAD painter mannequin, with feet planted on the placement plane.</summary>
public static class CadMannequinSolver
{
    private const float Deg = MathF.PI / 180f;

    public static CadMannequinWorld Solve(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return Solve(
            CadMannequin.HeightOf(entity),
            CadMannequinAngles.FromEntity(entity),
            CadVec.To(entity.Center),
            entity.RotationY);
    }

    public static CadMannequinWorld Solve(
        float heightMeters,
        CadMannequinAngles angles,
        Vector3 ground,
        float yawDegrees)
    {
        ArgumentNullException.ThrowIfNull(angles);
        var height = System.Math.Clamp(heightMeters, CadMannequin.MinHeightMeters, CadMannequin.MaxHeightMeters);
        var bind = CadMannequinBind.Create(height);
        var local = BuildLocalRotations(angles);
        var positions = new Vector3[(int)CadMannequinPart.Count];
        var rotations = new Quaternion[(int)CadMannequinPart.Count];

        for (var i = 0; i < (int)CadMannequinPart.Count; i++)
        {
            var part = (CadMannequinPart)i;
            var parent = CadMannequinHierarchy.Parent(part);
            if (parent < 0)
            {
                positions[i] = bind[i];
                rotations[i] = local[i];
                continue;
            }

            var offset = bind[i] - bind[parent];
            rotations[i] = Quaternion.Normalize(rotations[parent] * local[i]);
            positions[i] = positions[parent] + Vector3.Transform(offset, rotations[parent]);
        }

        var footRadius = CadMannequinBind.Radius(CadMannequinPart.LeftFoot, height);
        var sole = MathF.Min(positions[(int)CadMannequinPart.LeftFoot].Y, positions[(int)CadMannequinPart.RightFoot].Y)
                   - footRadius;
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDegrees * Deg);
        var world = new CadMannequinWorld();
        for (var i = 0; i < positions.Length; i++)
        {
            var planted = positions[i] - new Vector3(0f, sole, 0f);
            var placed = Vector3.Transform(planted, yaw) + new Vector3(ground.X, ground.Y, ground.Z);
            world.Set((CadMannequinPart)i, placed);
        }

        return world;
    }

    public static float HeadTop(CadMannequinWorld world, float heightMeters) =>
        world.Position(CadMannequinPart.Head).Y + CadMannequinBind.Radius(CadMannequinPart.Head, heightMeters);

    private static Quaternion[] BuildLocalRotations(CadMannequinAngles angles)
    {
        var local = new Quaternion[(int)CadMannequinPart.Count];
        Array.Fill(local, Quaternion.Identity);

        local[(int)CadMannequinPart.Spine] = Pitch(angles[CadMannequinJoint.SpinePitch]);
        local[(int)CadMannequinPart.Neck] = YawPitch(angles[CadMannequinJoint.NeckYaw], angles[CadMannequinJoint.NeckPitch]);
        local[(int)CadMannequinPart.LeftThigh] = Hip(
            CadMannequinSide.Left,
            angles[CadMannequinJoint.LeftHipPitch],
            angles[CadMannequinJoint.LeftHipYaw],
            angles[CadMannequinJoint.LeftHipRoll]);
        local[(int)CadMannequinPart.RightThigh] = Hip(
            CadMannequinSide.Right,
            angles[CadMannequinJoint.RightHipPitch],
            angles[CadMannequinJoint.RightHipYaw],
            angles[CadMannequinJoint.RightHipRoll]);
        local[(int)CadMannequinPart.LeftShin] = Pitch(angles[CadMannequinJoint.LeftKnee]);
        local[(int)CadMannequinPart.RightShin] = Pitch(angles[CadMannequinJoint.RightKnee]);
        local[(int)CadMannequinPart.LeftFoot] = Pitch(-angles[CadMannequinJoint.LeftAnkle]);
        local[(int)CadMannequinPart.RightFoot] = Pitch(-angles[CadMannequinJoint.RightAnkle]);
        local[(int)CadMannequinPart.LeftUpperArm] = Shoulder(
            CadMannequinSide.Left,
            angles[CadMannequinJoint.LeftShoulderPitch],
            angles[CadMannequinJoint.LeftShoulderYaw]);
        local[(int)CadMannequinPart.RightUpperArm] = Shoulder(
            CadMannequinSide.Right,
            angles[CadMannequinJoint.RightShoulderPitch],
            angles[CadMannequinJoint.RightShoulderYaw]);
        local[(int)CadMannequinPart.LeftForearm] = Pitch(-angles[CadMannequinJoint.LeftElbow]);
        local[(int)CadMannequinPart.RightForearm] = Pitch(-angles[CadMannequinJoint.RightElbow]);
        return local;
    }

    private static Quaternion Hip(CadMannequinSide side, float pitch, float yaw, float roll)
    {
        var rollSign = side == CadMannequinSide.Left ? -1f : 1f;
        return Quaternion.Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Deg)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch * Deg)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll * rollSign * Deg));
    }

    private static Quaternion Shoulder(CadMannequinSide side, float pitch, float yaw)
    {
        var yawSign = side == CadMannequinSide.Left ? -1f : 1f;
        return Quaternion.Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * yawSign * Deg)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch * Deg));
    }

    private static Quaternion Pitch(float degrees) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * Deg);

    private static Quaternion YawPitch(float yaw, float pitch) =>
        Quaternion.Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * Deg)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -pitch * Deg));
}
