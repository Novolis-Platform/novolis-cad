using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>Mass, weight, buoyancy, and BOM from evaluated CAD meshes.</summary>
public static class CadMassProperties
{
    public static CadMassReport Measure(
        CadDocument document,
        string? name = null,
        CadClassificationFilter? classification = null,
        float fluidDensityKgPerM3 = CadMaterials.FreshWaterDensity)
    {
        ArgumentNullException.ThrowIfNull(document);
        var parts = Collect(document, name, classification);
        if (parts.Count == 0)
            throw new InvalidOperationException("Document has no measurable solid.");

        var report = Combine(document.Name, parts, fluidDensityKgPerM3);
        if (!string.IsNullOrWhiteSpace(name) && parts.Count == 1)
            report.Name = parts[0].Entity.Name ?? name;
        return report;
    }

    public static CadBomDocument Bom(
        CadDocument document,
        CadClassificationFilter? classification = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var bom = new CadBomDocument { Name = document.Name };
        foreach (var part in Collect(document, name: null, classification))
        {
            var line = LineOf(part);
            bom.Lines.Add(line);
            bom.VolumeM3 += line.VolumeM3;
            bom.AreaM2 += line.AreaM2;
            bom.MassKg += line.MassKg;
        }

        return bom;
    }

    public static void WriteBom(CadBomDocument bom, string path)
    {
        ArgumentNullException.ThrowIfNull(bom);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        File.WriteAllText(path, ext is ".csv" ? Csv(bom) : JsonSerializer.Serialize(bom, CadJson.Options));
    }

    public static float MassKg(CadEntity entity, float volumeM3) =>
        volumeM3 * CadMaterials.DensityOf(entity);

    private static List<MeasuredPart> Collect(
        CadDocument document,
        string? name,
        CadClassificationFilter? classification)
    {
        var evaluator = new CadModelEvaluator();
        var cache = evaluator.Evaluate(document);
        var consumed = OperandIds(document);
        var parts = new List<MeasuredPart>();
        foreach (var entity in document.Entities)
        {
            if (!string.IsNullOrWhiteSpace(name)
                && !string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (consumed.Contains(entity.Id))
                continue;
            if (string.IsNullOrWhiteSpace(name)
                && entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase))
                continue;
            if (classification is { IsEmpty: false }
                && !CadClassificationQuery.Matches(document, entity, classification))
                continue;
            var mesh = MeshOf(entity, cache);
            if (mesh is not { TriangleCount: > 0 })
                continue;
            parts.Add(new MeasuredPart(entity, mesh));
        }

        return parts;
    }

    private static EditableMesh? MeshOf(CadEntity entity, CadEvaluationCache cache)
    {
        if (cache.CadMeshes.TryGetValue(entity.Id, out var evaluated) && evaluated.TriangleCount > 0)
            return evaluated;
        return CadEntityTessellator.TryTessellate(entity);
    }

    private static CadMassReport Combine(string documentName, List<MeasuredPart> parts, float fluidDensity)
    {
        var volume = 0f;
        var area = 0f;
        var mass = 0f;
        var moment = Vector3.Zero;
        foreach (var part in parts)
        {
            var partVolume = CadMeshMeasure.Volume(part.Mesh);
            volume += partVolume;
            area += CadMeshMeasure.Area(part.Mesh);
            mass += MassKg(part.Entity, partVolume);
            moment += CadMeshMeasure.Centroid(part.Mesh) * partVolume;
        }

        var density = volume > 1e-12f ? mass / volume : 0f;
        var weight = mass * CadMaterials.Gravity;
        var buoyancy = volume * fluidDensity * CadMaterials.Gravity;
        var centroid = volume > 1e-12f ? moment / volume : Vector3.Zero;
        return new CadMassReport
        {
            Name = documentName,
            Material = parts.Count == 1 ? CadMaterials.NameOf(parts[0].Entity) : "mixed",
            DensityKgPerM3 = density,
            VolumeM3 = volume,
            AreaM2 = area,
            MassKg = mass,
            WeightN = weight,
            BuoyancyN = buoyancy,
            NetBuoyancyN = buoyancy - weight,
            Centroid = CadVec.From(centroid),
            FluidDensityKgPerM3 = fluidDensity,
        };
    }

    private static CadBomLine LineOf(MeasuredPart part)
    {
        var volume = CadMeshMeasure.Volume(part.Mesh);
        return new CadBomLine
        {
            Name = part.Entity.Name ?? part.Entity.Kind,
            Kind = part.Entity.Kind,
            Material = CadMaterials.NameOf(part.Entity),
            DensityKgPerM3 = CadMaterials.DensityOf(part.Entity),
            VolumeM3 = volume,
            AreaM2 = CadMeshMeasure.Area(part.Mesh),
            MassKg = MassKg(part.Entity, volume),
        };
    }

    private static HashSet<Guid> OperandIds(CadDocument document)
    {
        var ids = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            if (!entity.Kind.Equals("boolean", StringComparison.OrdinalIgnoreCase))
                continue;
            if ((entity.TargetId ?? entity.LeftId) is { } left)
                ids.Add(left);
            if ((entity.CutterId ?? entity.RightId) is { } right)
                ids.Add(right);
        }

        return ids;
    }

    private static string Csv(CadBomDocument bom)
    {
        var sb = new StringBuilder();
        sb.AppendLine("name,kind,material,quantity,densityKgPerM3,volumeM3,areaM2,massKg");
        foreach (var line in bom.Lines)
        {
            sb.Append(CsvCell(line.Name)).Append(',')
                .Append(CsvCell(line.Kind)).Append(',')
                .Append(CsvCell(line.Material)).Append(',')
                .Append(line.Quantity.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(F(line.DensityKgPerM3)).Append(',')
                .Append(F(line.VolumeM3)).Append(',')
                .Append(F(line.AreaM2)).Append(',')
                .Append(F(line.MassKg)).AppendLine();
        }

        sb.Append("total,,,,,")
            .Append(F(bom.VolumeM3)).Append(',')
            .Append(F(bom.AreaM2)).Append(',')
            .Append(F(bom.MassKg)).AppendLine();
        return sb.ToString();
    }

    private static string CsvCell(string value) =>
        value.Contains(',') || value.Contains('"')
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);

    private readonly record struct MeasuredPart(CadEntity Entity, EditableMesh Mesh);
}
