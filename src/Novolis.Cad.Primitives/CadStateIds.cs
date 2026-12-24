namespace Novolis.Cad.Primitives;

/// <summary>Stable channel ids built from entity names and <see cref="CadStateKind"/>.</summary>
public static class CadStateIds
{
    public static string Token(CadStateKind kind) => kind switch
    {
        CadStateKind.LayerVisible => "visible",
        CadStateKind.Open => "open",
        CadStateKind.Slide => "slide",
        CadStateKind.Travel => "travel",
        CadStateKind.Intensity => "intensity",
        CadStateKind.Dim => "dim",
        CadStateKind.Color => "color",
        CadStateKind.Visible => "visible",
        CadStateKind.Fill => "fill",
        CadStateKind.Pose => "pose",
        CadStateKind.Height => "height",
        CadStateKind.Yaw => "yaw",
        CadStateKind.Joint => "joint",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string Layer(CadLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return $"layer/{layer.Name}/{Token(CadStateKind.LayerVisible)}";
    }

    public static string Entity(string key, CadStateKind kind) =>
        $"{key}/{Token(kind)}";

    public static string Leaf(string key, int leafIndex, int leafCount, CadStateKind kind) =>
        leafCount == 1
            ? Entity(key, kind)
            : $"{key}/leaf/{leafIndex}/{Token(kind)}";

    public static string Joint(string key, CadMannequinJoint joint) =>
        $"{key}/{Token(CadStateKind.Joint)}/{CadMannequinJointNames.ToSchema(joint)}";

    public static string Color(string key, CadColorChannel channel) =>
        $"{key}/{Token(CadStateKind.Color)}/{CadColorChannels.ToSchema(channel)}";
}
