using System.Globalization;
using System.Text;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Compact load / describe / find / bounds helpers over <see cref="CadDocument"/>.</summary>
public static class CadQuery
{
    public static CadDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<CadDocument>(json, CadJson.Options)
               ?? throw new InvalidOperationException($"Failed to deserialize {path}");
    }

    public static void Save(CadDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        document.ModifiedAt = DateTime.UtcNow.ToString("O");
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(document, CadJson.Options));
    }

    public static string Describe(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var kinds = document.Entities
            .GroupBy(e => CadKinds.TryParse(e.Kind, out var kind) ? kind.ToString() : e.Kind, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{g.Key}={g.Count()}");
        var sb = new StringBuilder();
        sb.Append("name=").Append(document.Name);
        sb.Append(" entities=").Append(document.Entities.Count);
        if (TryBounds(document, out var bounds))
        {
            sb.Append(" bounds=");
            AppendVec(sb, bounds.Min);
            sb.Append("..");
            AppendVec(sb, bounds.Max);
        }

        sb.AppendLine();
        sb.Append("kinds ").Append(string.Join(' ', kinds));
        return sb.ToString();
    }

    public static IReadOnlyList<CadQueryHit> Find(CadDocument document, CadEntityKind? kind = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        IEnumerable<CadEntity> query = document.Entities;
        if (kind is { } wanted)
            query = query.Where(e => CadKinds.Is(e, wanted));
        if (!string.IsNullOrWhiteSpace(name))
            query = query.Where(e => e.Name is not null && e.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
        return query.Select(e => new CadQueryHit(
            e.Id,
            CadKinds.TryParse(e.Kind, out var parsed) ? parsed : null,
            e.Name,
            e.Summary)).ToArray();
    }

    /// <summary>Select entities by layer, space, and tag.</summary>
    public static IReadOnlyList<CadEntity> Select(CadDocument document, CadClassificationFilter filter) =>
        CadClassificationQuery.Select(document, filter);

    public static Novolis.Cad.Evaluation.CadMassReport Measure(
        CadDocument document,
        string? name = null,
        CadClassificationFilter? classification = null,
        float fluidDensityKgPerM3 = CadMaterials.FreshWaterDensity) =>
        Novolis.Cad.Evaluation.CadMassProperties.Measure(document, name, classification, fluidDensityKgPerM3);

    public static Novolis.Cad.Evaluation.CadBomDocument Bom(
        CadDocument document,
        CadClassificationFilter? classification = null) =>
        Novolis.Cad.Evaluation.CadMassProperties.Bom(document, classification);

    public static Novolis.Cad.Evaluation.CadValidationReport Validate(
        CadDocument document,
        CadClassificationFilter? classification = null) =>
        Novolis.Cad.Evaluation.CadGeometryValidator.Validate(document, classification);

    public static CadQueryBounds Bounds(CadDocument document, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(name))
        {
            if (!CadSolidBounds.TryGetDocument(document, out var min, out var max))
                throw new InvalidOperationException("Document has no measurable geometry.");
            return new CadQueryBounds(min, max);
        }

        var entity = document.Entities.FirstOrDefault(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (entity is null)
            throw new InvalidOperationException($"No entity named '{name}'.");
        if (!CadSolidBounds.TryGet(document, entity, out var emin, out var emax))
            throw new InvalidOperationException($"Entity '{name}' has no measurable bounds.");
        return new CadQueryBounds(emin, emax);
    }

    public static bool TryBounds(CadDocument document, out CadQueryBounds bounds)
    {
        if (CadSolidBounds.TryGetDocument(document, out var min, out var max))
        {
            bounds = new CadQueryBounds(min, max);
            return true;
        }

        bounds = default;
        return false;
    }

    private static void AppendVec(StringBuilder sb, System.Numerics.Vector3 v)
    {
        sb.Append(v.X.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Y.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Z.ToString("0.###", CultureInfo.InvariantCulture));
    }
}
