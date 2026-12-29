using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Adds imported triangle meshes as one model, with parts nested under that model.</summary>
public static class CadMeshImport
{
    public static IReadOnlyList<string> Add(
        CadDocument document,
        IReadOnlyList<CadNamedMesh> meshes,
        string modelName)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelName);
        if (meshes.Count == 0)
            throw new InvalidOperationException("File has no mesh.");

        var layerId = CadVec.EnsureDefaultLayer(document);
        if (meshes.Count == 1)
        {
            var mesh = meshes[0];
            var name = UniqueName(document, modelName);
            document.Entities.Add(MeshEntity(name, mesh, layerId, parentId: null));
            return [name];
        }

        var rootName = UniqueName(document, modelName);
        var root = new CadEntity
        {
            Name = rootName,
            Kind = CadImportedModel.Kind,
            LayerId = layerId,
        };
        document.Entities.Add(root);
        foreach (var mesh in meshes)
        {
            var partName = UniqueName(document, string.IsNullOrWhiteSpace(mesh.Name) ? rootName : mesh.Name);
            document.Entities.Add(MeshEntity(partName, mesh, layerId, root.Id));
        }

        return [rootName];
    }

    public static string UniqueName(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        var stem = string.IsNullOrWhiteSpace(name) ? "model" : name.Trim();
        var candidate = stem;
        var n = 2;
        while (document.Entities.Any(entity => string.Equals(entity.Name, candidate, StringComparison.OrdinalIgnoreCase)))
            candidate = stem + "-" + n++;
        return candidate;
    }

    private static CadEntity MeshEntity(string name, CadNamedMesh mesh, Guid layerId, Guid? parentId) =>
        new()
        {
            Name = name,
            Kind = "mesh",
            ParentId = parentId,
            MeshVertices = mesh.Vertices.Select(CadVec.From).ToList(),
            MeshIndices = mesh.Indices.ToList(),
            LayerId = layerId,
        };
}
