using System.Globalization;
using System.Numerics;
using System.Text;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>ASCII STL export from evaluated CAD meshes.</summary>
public static class CadStlWriter
{
    public static void Write(
        CadDocument document,
        string path,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var mesh = Collect(
            document,
            solidId,
            classification,
            includeReferences: IncludesNamedMannequin(document, solidId, solidIds),
            solidIds);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, Format(document.Name, mesh));
    }

    internal static List<(EditableMesh Mesh, float[]? Color)> CollectParts(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        bool includeReferences = true,
        IReadOnlyCollection<Guid>? solidIds = null) =>
        CollectNamedParts(document, solidId, classification, includeReferences, solidIds)
            .Select(part => (part.Mesh, part.Color))
            .ToList();

    internal static List<(string Name, EditableMesh Mesh, float[]? Color)> CollectNamedParts(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        bool includeReferences = true,
        IReadOnlyCollection<Guid>? solidIds = null) =>
        CollectTourParts(document, solidId, classification, includeReferences, solidIds)
            .Select(part => (part.Name, part.Mesh, part.Color))
            .ToList();

    internal static List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)> CollectTourParts(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        bool includeReferences = true,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        var evaluator = new CadModelEvaluator();
        var cache = evaluator.Evaluate(document);
        var parts = new List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)>();
        var filter = CadRenderSelection.FilterIds(document, solidId, solidIds);
        if (filter is not null)
        {
            foreach (var id in filter)
                TryAddPart(document, cache, parts, id);
            return parts;
        }

        var consumed = OperandIds(document);
        foreach (var entity in document.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (!includeReferences && CadMannequin.Is(entity))
                continue;
            if (CadMeshPreview.IsPreviewVolume(entity.Kind))
                continue;
            if (classification is { IsEmpty: false }
                && !CadClassificationQuery.Matches(document, entity, classification))
                continue;
            TryAddPart(document, cache, parts, entity.Id);
        }

        return parts;
    }

    private static void TryAddPart(
        CadDocument document,
        CadEvaluationCache cache,
        List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)> parts,
        Guid id)
    {
        var entity = document.Entities.FirstOrDefault(item => item.Id == id);
        if (entity is { Visible: false })
            return;
        if (cache.CadMeshes.TryGetValue(id, out var mesh) && mesh.TriangleCount > 0)
        {
            parts.Add((id, NameOf(entity, parts.Count), mesh, ColorOf(document, entity)));
            return;
        }

        var tess = entity is null ? null : CadEntityTessellator.TryTessellate(entity);
        if (tess is { TriangleCount: > 0 })
            parts.Add((id, NameOf(entity, parts.Count), tess, ColorOf(document, entity)));
    }

    private static string NameOf(CadEntity? entity, int index) =>
        string.IsNullOrWhiteSpace(entity?.Name) ? $"part-{index + 1}" : entity!.Name!;

    private static float[]? ColorOf(CadDocument document, CadEntity? entity)
    {
        if (entity is null)
            return null;
        var resolved = CadMaterialLibrary.For(document).Resolve(entity);
        if (resolved.Albedo is { Length: >= 3 })
            return resolved.Albedo;
        return entity.Color ?? entity.Style?.Color;
    }

    public static EditableMesh Collect(
        CadDocument document,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        bool includeReferences = true,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        EditableMesh? merged = null;
        foreach (var (mesh, _) in CollectParts(document, solidId, classification, includeReferences, solidIds))
            merged = merged is null ? mesh.Clone() : Concat(merged, mesh);
        return merged ?? new EditableMesh();
    }

    internal static bool IncludesNamedMannequin(
        CadDocument document,
        Guid? solidId,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        var ids = CadRenderSelection.FilterIds(document, solidId, solidIds);
        if (ids is null)
            return false;
        foreach (var id in ids)
        {
            var entity = document.Entities.FirstOrDefault(item => item.Id == id);
            if (entity is not null && CadMannequin.Is(entity))
                return true;
        }

        return false;
    }

    private static HashSet<Guid> OperandIds(CadDocument document)
    {
        return CadConsumedOperands.Collect(document);
    }

    private static EditableMesh Concat(EditableMesh a, EditableMesh b)
    {
        var result = a.Clone();
        var offset = result.VertexCount;
        foreach (var v in b.Vertices)
            result.AddVertex(v);
        for (var i = 0; i < b.Indices.Count; i += 3)
            result.AddTriangle(b.Indices[i] + offset, b.Indices[i + 1] + offset, b.Indices[i + 2] + offset);
        return result;
    }

    private static string Format(string name, EditableMesh mesh)
    {
        var sb = new StringBuilder();
        var solid = string.IsNullOrWhiteSpace(name) ? "novolis" : name.Replace(' ', '_');
        sb.Append("solid ").Append(solid).AppendLine();
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() > 1e-12f)
                n = Vector3.Normalize(n);
            sb.Append("  facet normal ");
            Append(sb, n);
            sb.AppendLine();
            sb.AppendLine("    outer loop");
            sb.Append("      vertex ");
            Append(sb, a);
            sb.AppendLine();
            sb.Append("      vertex ");
            Append(sb, b);
            sb.AppendLine();
            sb.Append("      vertex ");
            Append(sb, c);
            sb.AppendLine();
            sb.AppendLine("    endloop");
            sb.AppendLine("  endfacet");
        }

        sb.Append("endsolid ").Append(solid).AppendLine();
        return sb.ToString();
    }

    private static void Append(StringBuilder sb, Vector3 v)
    {
        sb.Append(v.X.ToString("0.######", CultureInfo.InvariantCulture)).Append(' ');
        sb.Append(v.Y.ToString("0.######", CultureInfo.InvariantCulture)).Append(' ');
        sb.Append(v.Z.ToString("0.######", CultureInfo.InvariantCulture));
    }
}
