using System.Globalization;
using System.Numerics;
using System.Text;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

/// <summary>
/// Writes evaluated CAD meshes as ISO-10303-21 faceted STEP (CONFIG_CONTROL_DESIGN).
/// Analytic B-rep is tessellated first.
/// </summary>
public static class CadStepWriter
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
        File.WriteAllText(path, Format(document.Name, Path.GetFileName(path), parts));
    }

    internal static string Format(
        string documentName,
        string fileName,
        IReadOnlyList<(string Name, EditableMesh Mesh, float[]? Color)> parts)
    {
        var sb = new StringBuilder();
        var stamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        sb.AppendLine("ISO-10303-21;");
        sb.AppendLine("HEADER;");
        sb.AppendLine("FILE_DESCRIPTION(('Novolis tessellated CAD'),'2;1');");
        sb.Append("FILE_NAME('").Append(Escape(fileName)).Append("','").Append(stamp)
            .AppendLine("',('Novolis'),('Novolis'),'Novolis.Cad.Query','Novolis.Cad.Query','');");
        sb.AppendLine("FILE_SCHEMA(('CONFIG_CONTROL_DESIGN'));");
        sb.AppendLine("ENDSEC;");
        sb.AppendLine("DATA;");

        var next = 1;
        foreach (var part in parts)
            next = WriteSolid(sb, next, part.Name, part.Mesh);

        sb.AppendLine("ENDSEC;");
        sb.AppendLine("END-ISO-10303-21;");
        _ = documentName;
        return sb.ToString();
    }

    private static int WriteSolid(StringBuilder sb, int next, string name, EditableMesh mesh)
    {
        var weld = new CadMeshWeld();
        for (var i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            weld.Add(
                mesh.Vertices[mesh.Indices[i]],
                mesh.Vertices[mesh.Indices[i + 1]],
                mesh.Vertices[mesh.Indices[i + 2]]);
        }

        var pointIds = new int[weld.Vertices.Count];
        for (var i = 0; i < weld.Vertices.Count; i++)
        {
            pointIds[i] = next;
            var p = weld.Vertices[i];
            sb.Append('#').Append(next++).Append("=CARTESIAN_POINT('',(")
                .Append(F(p.X)).Append(',').Append(F(p.Y)).Append(',').Append(F(p.Z)).AppendLine("));");
        }

        var faceIds = new List<int>();
        for (var i = 0; i + 2 < weld.Indices.Count; i += 3)
        {
            var a = pointIds[weld.Indices[i]];
            var b = pointIds[weld.Indices[i + 1]];
            var c = pointIds[weld.Indices[i + 2]];
            var loop = next;
            sb.Append('#').Append(next++).Append("=POLY_LOOP('',(#")
                .Append(a).Append(",#").Append(b).Append(",#").Append(c).AppendLine("));");
            var bound = next;
            sb.Append('#').Append(next++).Append("=FACE_OUTER_BOUND('',#").Append(loop).AppendLine(",.T.);");
            faceIds.Add(next);
            sb.Append('#').Append(next++).Append("=FACE('',(#").Append(bound).AppendLine("));");
        }

        var shell = next;
        sb.Append('#').Append(next++).Append("=CLOSED_SHELL('',(");
        sb.Append(string.Join(',', faceIds.Select(id => "#" + id)));
        sb.AppendLine("));");
        sb.Append('#').Append(next++).Append("=FACETED_BREP('").Append(Escape(name)).Append("',#")
            .Append(shell).AppendLine(");");
        return next;
    }

    private static string F(float value)
    {
        var text = value.ToString("G9", CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal)
            ? text
            : text + ".";
    }

    private static string Escape(string text) => text.Replace("'", "''", StringComparison.Ordinal);
}
