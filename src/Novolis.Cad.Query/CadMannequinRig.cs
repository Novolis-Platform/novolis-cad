using System.Globalization;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Fluent rigging expression over one named CAD mannequin.</summary>
public sealed class CadMannequinRig
{
    private readonly CadSession _session;
    private readonly string _name;

    internal CadMannequinRig(CadSession session, string name)
    {
        _session = session;
        _name = name;
    }

    public string Name => _name;

    public CadEntity Entity => CadMannequinAuthoring.Require(_session.Document, _name);

    public CadMannequinRig Pose(CadMannequinPose pose)
    {
        CadMannequinAuthoring.ApplyPose(Entity, pose);
        Touch();
        return this;
    }

    public CadMannequinRig Stand() => Pose(CadMannequinPose.Stand);

    public CadMannequinRig Sit() => Pose(CadMannequinPose.Sit);

    public CadMannequinRig Crouch() => Pose(CadMannequinPose.Crouch);

    public CadMannequinRig Reach() => Pose(CadMannequinPose.Reach);

    public CadMannequinRig Knee(CadMannequinSide side, float degrees) =>
        Joint(CadMannequinJointNames.Knee(side), degrees);

    public CadMannequinRig Elbow(CadMannequinSide side, float degrees) =>
        Joint(CadMannequinJointNames.Elbow(side), degrees);

    public CadMannequinRig Ankle(CadMannequinSide side, float degrees) =>
        Joint(CadMannequinJointNames.Ankle(side), degrees);

    public CadMannequinRig Hip(
        CadMannequinSide side,
        float pitchDegrees,
        float yawDegrees = 0f,
        float rollDegrees = 0f)
    {
        Joint(CadMannequinJointNames.HipPitch(side), pitchDegrees);
        Joint(CadMannequinJointNames.HipYaw(side), yawDegrees);
        return Joint(CadMannequinJointNames.HipRoll(side), rollDegrees);
    }

    public CadMannequinRig Shoulder(
        CadMannequinSide side,
        float pitchDegrees,
        float yawDegrees = 0f)
    {
        Joint(CadMannequinJointNames.ShoulderPitch(side), pitchDegrees);
        return Joint(CadMannequinJointNames.ShoulderYaw(side), yawDegrees);
    }

    public CadMannequinRig Spine(float pitchDegrees) =>
        Joint(CadMannequinJoint.SpinePitch, pitchDegrees);

    public CadMannequinRig Neck(float pitchDegrees, float yawDegrees = 0f)
    {
        Joint(CadMannequinJoint.NeckPitch, pitchDegrees);
        return Joint(CadMannequinJoint.NeckYaw, yawDegrees);
    }

    public CadMannequinRig Part(CadMannequinPart part, float degrees) => part switch
    {
        CadMannequinPart.LeftShin => Knee(CadMannequinSide.Left, degrees),
        CadMannequinPart.RightShin => Knee(CadMannequinSide.Right, degrees),
        CadMannequinPart.LeftForearm => Elbow(CadMannequinSide.Left, degrees),
        CadMannequinPart.RightForearm => Elbow(CadMannequinSide.Right, degrees),
        CadMannequinPart.LeftFoot => Ankle(CadMannequinSide.Left, degrees),
        CadMannequinPart.RightFoot => Ankle(CadMannequinSide.Right, degrees),
        CadMannequinPart.LeftThigh => Hip(CadMannequinSide.Left, degrees),
        CadMannequinPart.RightThigh => Hip(CadMannequinSide.Right, degrees),
        CadMannequinPart.LeftUpperArm => Shoulder(CadMannequinSide.Left, degrees),
        CadMannequinPart.RightUpperArm => Shoulder(CadMannequinSide.Right, degrees),
        CadMannequinPart.Spine => Spine(degrees),
        CadMannequinPart.Neck or CadMannequinPart.Head => Neck(degrees),
        _ => this,
    };

    public CadMannequinRig Joint(CadMannequinJoint joint, float degrees)
    {
        CadMannequinAuthoring.SetJoint(Entity, joint, degrees);
        Touch();
        return this;
    }

    public CadMannequinRig Place(float x, float y, float z, float yawDegrees = 0f)
    {
        CadMannequinAuthoring.Place(Entity, new System.Numerics.Vector3(x, y, z), yawDegrees);
        Touch();
        return this;
    }

    public CadMannequinRig Height(float meters)
    {
        CadMannequinAuthoring.SetHeight(Entity, meters);
        Touch();
        return this;
    }

    /// <summary>
    /// Apply a compact rigging expression such as <c>sit; leftKnee=95; rightElbow=40</c>.
    /// Pose names reset to the preset, then joint assignments clamp to human limits.
    /// </summary>
    public CadMannequinRig Express(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        foreach (var raw in expression.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim();
            if (CadMannequinPoseNames.TryParse(token, out var pose))
            {
                Pose(pose);
                continue;
            }

            var eq = token.IndexOf('=');
            if (eq <= 0)
                throw new ArgumentException($"Unknown mannequin expression '{token}'.");
            var key = token[..eq].Trim();
            var valueText = token[(eq + 1)..].Trim();
            if (!float.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees))
                throw new ArgumentException($"Joint '{key}' needs a numeric angle.");
            if (!CadMannequinJointNames.TryParse(key, out var joint))
                throw new ArgumentException($"Unknown mannequin joint '{key}'.");
            Joint(joint, degrees);
        }

        return this;
    }

    private void Touch() => _session.TouchMannequin();
}
