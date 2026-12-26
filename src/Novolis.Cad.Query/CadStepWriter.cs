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
        next = WriteIsoSetup(sb, next, documentName, out var contextId, out var productShapeId);
        foreach (var part in parts)
        {
            next = WriteSolid(sb, next, part.Name, part.Mesh, out var brepId);
            sb.Append('#').Append(next).Append("=SHAPE_REPRESENTATION('").Append(Escape(part.Name))
                .Append("',(#").Append(brepId).Append("),#").Append(contextId).AppendLine(");");
            var shapeId = next++;
            sb.Append('#').Append(next++).Append("=SHAPE_DEFINITION_REPRESENTATION(#")
                .Append(productShapeId).Append(",#").Append(shapeId).AppendLine(");");
        }

        sb.AppendLine("ENDSEC;");
        sb.AppendLine("END-ISO-10303-21;");
        return sb.ToString();
    }

    private static int WriteIsoSetup(
        StringBuilder sb,
        int next,
        string documentName,
        out int contextId,
        out int productShapeId)
    {
        var name = Escape(string.IsNullOrWhiteSpace(documentName) ? "Novolis" : documentName);
        sb.Append('#').Append(next).AppendLine("=APPLICATION_CONTEXT('configuration controlled 3d designs of mechanical parts and assemblies');");
        var app = next++;
        sb.Append('#').Append(next++).Append("=APPLICATION_PROTOCOL_DEFINITION('international standard','config_control_design',1994,#")
            .Append(app).AppendLine(");");
        sb.Append('#').Append(next).Append("=PRODUCT_CONTEXT('',#").Append(app).AppendLine(",'mechanical');");
        var productContext = next++;
        sb.Append('#').Append(next).Append("=PRODUCT('").Append(name).Append("','").Append(name)
            .Append("','',(#").Append(productContext).AppendLine("));");
        var product = next++;
        sb.Append('#').Append(next).Append("=PRODUCT_DEFINITION_FORMATION('','',#").Append(product).AppendLine(");");
        var formation = next++;
        sb.Append('#').Append(next).Append("=PRODUCT_DEFINITION_CONTEXT('part definition',#").Append(app).AppendLine(",'design');");
        var definitionContext = next++;
        sb.Append('#').Append(next).Append("=PRODUCT_DEFINITION('design','',#").Append(formation)
            .Append(",#").Append(definitionContext).AppendLine(");");
        var definition = next++;
        sb.Append('#').Append(next).Append("=PRODUCT_DEFINITION_SHAPE('','',#").Append(definition).AppendLine(");");
        productShapeId = next++;
        sb.Append('#').Append(next).AppendLine("=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT($,.METRE.));");
        var length = next++;
        sb.Append('#').Append(next).AppendLine("=(NAMED_UNIT(*)PLANE_ANGLE_UNIT()SI_UNIT($,.RADIAN.));");
        var angle = next++;
        sb.Append('#').Append(next).AppendLine("=(NAMED_UNIT(*)SI_UNIT($,.STERADIAN.)SOLID_ANGLE_UNIT());");
        var solidAngle = next++;
        sb.Append('#').Append(next).Append("=UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-06),#")
            .Append(length).AppendLine(",'distance_accuracy_value','confusion accuracy');");
        var uncertainty = next++;
        sb.Append('#').Append(next).Append("=(GEOMETRIC_REPRESENTATION_CONTEXT(3)GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#")
            .Append(uncertainty).Append("))GLOBAL_UNIT_ASSIGNED_CONTEXT((#").Append(length).Append(",#")
            .Append(angle).Append(",#").Append(solidAngle)
            .AppendLine("))REPRESENTATION_CONTEXT('Context #1','3D Context with metre units'));");
        contextId = next++;
        return next;
    }

    private static int WriteSolid(StringBuilder sb, int next, string name, EditableMesh mesh, out int brepId)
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
        brepId = next;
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
