using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Query-side mannequin helpers.</summary>
public static class CadMannequinQueryExtensions
{
    public static CadMannequinRig Mannequin(
        this CadModel model,
        string name,
        CadMannequinPose pose = CadMannequinPose.Stand,
        float height = CadMannequin.DefaultHeightMeters,
        float x = 0f,
        float y = 0f,
        float z = 0f,
        float yawDegrees = 0f)
    {
        ArgumentNullException.ThrowIfNull(model);
        var session = CadSession.FromDocument(model.Document);
        return session.Mannequin(name, pose, height, x, y, z, yawDegrees);
    }

    public static CadMannequinRig Rig(this CadModel model, string name)
    {
        ArgumentNullException.ThrowIfNull(model);
        return CadSession.FromDocument(model.Document).Rig(name);
    }

    public static IReadOnlyList<CadQueryHit> FindMannequins(this CadDocument document) =>
        CadQuery.Find(document, CadEntityKind.Mannequin);
}
