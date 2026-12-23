namespace Novolis.Cad.Primitives;

/// <summary>Schema names for <see cref="CadMannequinPose"/>.</summary>
public static class CadMannequinPoseNames
{
    public static string ToSchema(CadMannequinPose pose) => pose switch
    {
        CadMannequinPose.Stand => "stand",
        CadMannequinPose.Sit => "sit",
        CadMannequinPose.Crouch => "crouch",
        CadMannequinPose.Reach => "reach",
        _ => "stand",
    };

    public static CadMannequinPose Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return CadMannequinPose.Stand;
        return value.Trim().ToLowerInvariant() switch
        {
            "sit" or "sitting" or "seated" => CadMannequinPose.Sit,
            "crouch" or "crouching" => CadMannequinPose.Crouch,
            "reach" or "reaching" => CadMannequinPose.Reach,
            _ => CadMannequinPose.Stand,
        };
    }

    public static bool TryParse(string? value, out CadMannequinPose pose)
    {
        pose = CadMannequinPose.Stand;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        switch (value.Trim().ToLowerInvariant())
        {
            case "stand":
            case "standing":
                pose = CadMannequinPose.Stand;
                return true;
            case "sit":
            case "sitting":
            case "seated":
                pose = CadMannequinPose.Sit;
                return true;
            case "crouch":
            case "crouching":
                pose = CadMannequinPose.Crouch;
                return true;
            case "reach":
            case "reaching":
                pose = CadMannequinPose.Reach;
                return true;
            default:
                return false;
        }
    }
}
