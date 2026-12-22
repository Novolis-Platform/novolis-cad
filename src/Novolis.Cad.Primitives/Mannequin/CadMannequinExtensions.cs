using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Document and entity helpers for CAD mannequins.</summary>
public static class CadMannequinExtensions
{
    public static bool IsMannequin(this CadEntity entity) => CadMannequin.Is(entity);

    public static CadMannequinPose MannequinPose(this CadEntity entity) => CadMannequin.PoseOf(entity);

    public static IEnumerable<CadEntity> Mannequins(this CadDocument document) =>
        document.Entities.Where(CadMannequin.Is);

    public static CadEntity AddMannequin(
        this CadDocument document,
        string? name = null,
        CadMannequinPose pose = CadMannequinPose.Stand,
        float heightMeters = CadMannequin.DefaultHeightMeters,
        Vector3? ground = null,
        float yawDegrees = 0f) =>
        CadMannequinAuthoring.Add(document, name, pose, heightMeters, ground, yawDegrees);

    public static CadEntity RequireMannequin(this CadDocument document, string name) =>
        CadMannequinAuthoring.Require(document, name);

    public static CadMannequinWorld SolveMannequin(this CadEntity entity) =>
        CadMannequinSolver.Solve(entity);
}
