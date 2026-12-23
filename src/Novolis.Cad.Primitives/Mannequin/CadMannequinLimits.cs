namespace Novolis.Cad.Primitives;

/// <summary>Human-like range of motion. Out-of-range angles snap to the nearest extreme.</summary>
public static class CadMannequinLimits
{
    public static (float Min, float Max) Range(CadMannequinJoint joint) => joint switch
    {
        CadMannequinJoint.SpinePitch => (-25f, 40f),
        CadMannequinJoint.NeckPitch => (-40f, 35f),
        CadMannequinJoint.NeckYaw => (-70f, 70f),
        CadMannequinJoint.LeftHipPitch or CadMannequinJoint.RightHipPitch => (-20f, 120f),
        CadMannequinJoint.LeftHipYaw or CadMannequinJoint.RightHipYaw => (-45f, 45f),
        CadMannequinJoint.LeftHipRoll or CadMannequinJoint.RightHipRoll => (-35f, 50f),
        CadMannequinJoint.LeftKnee or CadMannequinJoint.RightKnee => (0f, 140f),
        CadMannequinJoint.LeftAnkle or CadMannequinJoint.RightAnkle => (-25f, 40f),
        CadMannequinJoint.LeftShoulderPitch or CadMannequinJoint.RightShoulderPitch => (-50f, 180f),
        CadMannequinJoint.LeftShoulderYaw or CadMannequinJoint.RightShoulderYaw => (-40f, 90f),
        CadMannequinJoint.LeftElbow or CadMannequinJoint.RightElbow => (0f, 145f),
        _ => (0f, 0f),
    };

    public static float Clamp(CadMannequinJoint joint, float degrees)
    {
        var (min, max) = Range(joint);
        if (degrees < min)
            return min;
        if (degrees > max)
            return max;
        return degrees;
    }
}
