namespace Novolis.Cad.Primitives;

/// <summary>Schema keys and body-part mapping for mannequin joints.</summary>
public static class CadMannequinJointNames
{
    public static string ToSchema(CadMannequinJoint joint) => joint switch
    {
        CadMannequinJoint.SpinePitch => "spinePitch",
        CadMannequinJoint.NeckPitch => "neckPitch",
        CadMannequinJoint.NeckYaw => "neckYaw",
        CadMannequinJoint.LeftHipPitch => "leftHipPitch",
        CadMannequinJoint.LeftHipYaw => "leftHipYaw",
        CadMannequinJoint.LeftHipRoll => "leftHipRoll",
        CadMannequinJoint.LeftKnee => "leftKnee",
        CadMannequinJoint.LeftAnkle => "leftAnkle",
        CadMannequinJoint.RightHipPitch => "rightHipPitch",
        CadMannequinJoint.RightHipYaw => "rightHipYaw",
        CadMannequinJoint.RightHipRoll => "rightHipRoll",
        CadMannequinJoint.RightKnee => "rightKnee",
        CadMannequinJoint.RightAnkle => "rightAnkle",
        CadMannequinJoint.LeftShoulderPitch => "leftShoulderPitch",
        CadMannequinJoint.LeftShoulderYaw => "leftShoulderYaw",
        CadMannequinJoint.LeftElbow => "leftElbow",
        CadMannequinJoint.RightShoulderPitch => "rightShoulderPitch",
        CadMannequinJoint.RightShoulderYaw => "rightShoulderYaw",
        CadMannequinJoint.RightElbow => "rightElbow",
        _ => throw new ArgumentOutOfRangeException(nameof(joint), joint, null),
    };

    public static bool TryParse(string? value, out CadMannequinJoint joint)
    {
        joint = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        foreach (CadMannequinJoint candidate in Enum.GetValues<CadMannequinJoint>())
        {
            if (string.Equals(ToSchema(candidate), value.Trim(), StringComparison.OrdinalIgnoreCase)
                || string.Equals(candidate.ToString(), value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                joint = candidate;
                return true;
            }
        }

        return false;
    }

    public static CadMannequinJoint HipPitch(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftHipPitch : CadMannequinJoint.RightHipPitch;

    public static CadMannequinJoint HipYaw(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftHipYaw : CadMannequinJoint.RightHipYaw;

    public static CadMannequinJoint HipRoll(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftHipRoll : CadMannequinJoint.RightHipRoll;

    public static CadMannequinJoint Knee(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftKnee : CadMannequinJoint.RightKnee;

    public static CadMannequinJoint Ankle(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftAnkle : CadMannequinJoint.RightAnkle;

    public static CadMannequinJoint ShoulderPitch(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftShoulderPitch : CadMannequinJoint.RightShoulderPitch;

    public static CadMannequinJoint ShoulderYaw(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftShoulderYaw : CadMannequinJoint.RightShoulderYaw;

    public static CadMannequinJoint Elbow(CadMannequinSide side) =>
        side == CadMannequinSide.Left ? CadMannequinJoint.LeftElbow : CadMannequinJoint.RightElbow;
}
