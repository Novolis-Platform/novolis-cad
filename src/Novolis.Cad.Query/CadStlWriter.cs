using System.Globalization;
using System.Numerics;
using System.Text;
using Novolis.Cad.Evaluation;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>ASCII STL export from evaluated CAD meshes.</summary>
public static class CadStlWriter
{
    public static void Write(CadDocument document, string path, Guid? solidId = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var mesh = Collect(document, solidId);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, Format(document.Name, mesh));
    }

    public static EditableMesh Collect(CadDocument document, Guid? solidId = null)
    {
        var evaluator = new CadModelEvaluator();
        var cache = evaluator.Evaluate(document);
        if (solidId is { } id && cache.CadMeshes.TryGetValue(id, out var solid))
            return solid;

        EditableMesh? merged = null;
        var consumed = OperandIds(document);
        foreach (var entity in document.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (!cache.CadMeshes.TryGetValue(entity.Id, out var mesh) || mesh.TriangleCount == 0)
                continue;
            merged = merged is null ? mesh.Clone() : Concat(merged, mesh);
        }

        return merged ?? new EditableMesh();
    }

    private static HashSet<Guid> OperandIds(CadDocument document)
    {
        var ids = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            if (!string.Equals(entity.Kind, "boolean", StringComparison.OrdinalIgnoreCase))
                continue;
            if ((entity.TargetId ?? entity.LeftId) is { } left)
                ids.Add(left);
            if ((entity.CutterId ?? entity.RightId) is { } right)
                ids.Add(right);
        }

        return ids;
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
