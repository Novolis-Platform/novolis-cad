using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>Writes evaluated CAD meshes as Wavefront OBJ groups.</summary>
public static class CadObjWriter
{
    public static void Write(
        CadDocument document,
        string path,
        Guid? solidId = null,
        CadClassificationFilter? classification = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var parts = CadStlWriter.CollectNamedParts(
            document,
            solidId,
            classification,
            includeReferences: CadStlWriter.IncludesNamedMannequin(document, solidId));
        if (parts.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        WavefrontObjWriter.Write(path, parts.Select(part => (part.Name, part.Mesh)));
    }
}
