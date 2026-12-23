namespace Novolis.Cad.Primitives;

/// <summary>Clamped joint angles for one mannequin pose.</summary>
public sealed class CadMannequinAngles
{
    private readonly float[] _degrees = new float[Enum.GetValues<CadMannequinJoint>().Length];

    public float this[CadMannequinJoint joint]
    {
        get => _degrees[(int)joint];
        set => _degrees[(int)joint] = CadMannequinLimits.Clamp(joint, value);
    }

    public void Clear() => Array.Clear(_degrees);

    public void CopyFrom(IReadOnlyDictionary<string, float>? joints)
    {
        if (joints is null)
            return;
        foreach (var (key, value) in joints)
        {
            if (CadMannequinJointNames.TryParse(key, out var joint))
                this[joint] = value;
        }
    }

    public Dictionary<string, float> ToDictionary()
    {
        var map = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (CadMannequinJoint joint in Enum.GetValues<CadMannequinJoint>())
        {
            var value = this[joint];
            if (MathF.Abs(value) > 1e-4f)
                map[CadMannequinJointNames.ToSchema(joint)] = value;
        }

        return map;
    }

    public static CadMannequinAngles FromPreset(CadMannequinPose pose)
    {
        var angles = new CadMannequinAngles();
        switch (pose)
        {
            case CadMannequinPose.Sit:
                angles[CadMannequinJoint.LeftHipPitch] = 85f;
                angles[CadMannequinJoint.RightHipPitch] = 85f;
                angles[CadMannequinJoint.LeftKnee] = 90f;
                angles[CadMannequinJoint.RightKnee] = 90f;
                angles[CadMannequinJoint.SpinePitch] = 8f;
                angles[CadMannequinJoint.LeftShoulderPitch] = 18f;
                angles[CadMannequinJoint.RightShoulderPitch] = 18f;
                angles[CadMannequinJoint.LeftElbow] = 25f;
                angles[CadMannequinJoint.RightElbow] = 25f;
                break;
            case CadMannequinPose.Crouch:
                angles[CadMannequinJoint.LeftHipPitch] = 70f;
                angles[CadMannequinJoint.RightHipPitch] = 70f;
                angles[CadMannequinJoint.LeftKnee] = 110f;
                angles[CadMannequinJoint.RightKnee] = 110f;
                angles[CadMannequinJoint.LeftAnkle] = 12f;
                angles[CadMannequinJoint.RightAnkle] = 12f;
                angles[CadMannequinJoint.SpinePitch] = 22f;
                angles[CadMannequinJoint.LeftShoulderPitch] = 25f;
                angles[CadMannequinJoint.RightShoulderPitch] = 25f;
                angles[CadMannequinJoint.LeftElbow] = 35f;
                angles[CadMannequinJoint.RightElbow] = 35f;
                break;
            case CadMannequinPose.Reach:
                angles[CadMannequinJoint.LeftShoulderPitch] = 80f;
                angles[CadMannequinJoint.RightShoulderPitch] = 80f;
                angles[CadMannequinJoint.LeftElbow] = 12f;
                angles[CadMannequinJoint.RightElbow] = 12f;
                angles[CadMannequinJoint.SpinePitch] = 6f;
                break;
        }

        return angles;
    }

    public static CadMannequinAngles FromEntity(CadEntity entity)
    {
        var pose = CadMannequin.PoseOf(entity);
        var angles = FromPreset(pose);
        if (entity.Joints is { Count: > 0 })
            angles.CopyFrom(entity.Joints);
        return angles;
    }
}
