using Novolis.Cad.Primitives;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>One model, material binding and explicitly selected pose. Geometry is copied before posing.</summary>
public static class CadScene
{
    public static CadDocument Load(string path)
    {
        var document = CadDocumentFile.Open(path);
        var library = CadMaterialLibrary.For(document);
        foreach (var entity in document.Entities)
        {
            if (!float.IsFinite(entity.Intensity)) throw new InvalidDataException("Invalid lamp intensity "+entity.Id);
            _ = library.Resolve(entity);
        }
        return document;
    }

    public static List<CadTourSolid> Prepare(CadDocument document, Predicate<CadEntity> visible,
        Action<CadEntity,V[]>? pose = null)
    {
        return CadWalkthrough.Scene(document, (entity,vertices) =>
        {
            if (!visible(entity)) return false;
            pose?.Invoke(entity, vertices);
            return true;
        });
    }
}
