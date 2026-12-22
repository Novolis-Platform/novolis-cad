namespace Novolis.Cad.Primitives;

/// <summary>Kind helpers for the CAD-local painter mannequin.</summary>
public static class CadMannequin
{
    public const string Kind = "mannequin";

    public const float DefaultHeightMeters = 1.8f;

    public const float MinHeightMeters = 0.5f;

    public const float MaxHeightMeters = 2.2f;

    public static bool Is(CadEntity entity) =>
        entity.Kind.Equals(Kind, StringComparison.OrdinalIgnoreCase);

    public static bool Is(string? kind) =>
        !string.IsNullOrWhiteSpace(kind)
        && kind.Equals(Kind, StringComparison.OrdinalIgnoreCase);

    public static float HeightOf(CadEntity entity)
    {
        var height = entity.Height > 0f ? entity.Height : DefaultHeightMeters;
        return System.Math.Clamp(height, MinHeightMeters, MaxHeightMeters);
    }

    public static CadMannequinPose PoseOf(CadEntity entity) =>
        CadMannequinPoseNames.Parse(entity.Mode);
}
