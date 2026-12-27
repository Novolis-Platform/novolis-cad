using System.Globalization;
using System.Text;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Compact load / describe / find / bounds helpers over <see cref="CadDocument"/>.</summary>
public static class CadQuery
{
    public static CadDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return CadDocumentFile.Open(path);
    }

    public static void Save(CadDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        CadDocumentFile.Save(document, path);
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

    /// <summary>Select a working set by name, kind, property, classification, and optional related children.</summary>
    public static IReadOnlyList<CadEntity> Pick(CadDocument document, CadPick pick) =>
        CadWorkingSet.Pick(document, pick);

    /// <summary>Ownership tree from semantic registry and parent links.</summary>
    public static CadHierarchyNode Hierarchy(CadDocument document) =>
        CadDocumentHierarchy.Build(document);

    /// <summary>Entities owned by a named assembly or part, or classified by space, layer, or tag.</summary>
    public static IReadOnlyList<CadEntity> Members(CadDocument document, string nameOrId) =>
        CadDocumentHierarchy.Members(document, nameOrId);

    /// <summary>Copy a working set into a small document that keeps entity IDs, layers, and units.</summary>
    public static CadDocument Isolate(CadDocument document, CadPick pick, bool local = false) =>
        CadWorkingSet.Isolate(document, pick, local);

    /// <summary>Write an isolated working set back into the parent document by entity ID.</summary>
    public static void Commit(CadDocument parent, CadDocument isolated) =>
        CadWorkingSet.Commit(parent, isolated);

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

        // A named operand has its own bounds. Only resolve the graph root when
        // an operation and its stock share the same name.
        var matches = document.Entities.Where(e =>
            string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        var entity = matches.Length == 1 ? matches[0] : CadSession.RequireRoot(document, name);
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

    /// <summary>Bounds of one entity, including boolean and feature results.</summary>
    public static bool TryBounds(CadDocument document, CadEntity entity, out CadQueryBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        if (CadSolidBounds.TryGet(document, entity, out var min, out var max))
        {
            bounds = new CadQueryBounds(min, max);
            return true;
        }

        bounds = default;
        return false;
    }

    /// <summary>Remaining live solid for a name, including a boolean that reused the stock name.</summary>
    public static CadTourSolid Live(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var root = CadSession.RequireRoot(document, name);
        var solids = CadTourSolids.Remaining(document, root.Id);
        if (solids.Count == 0)
            throw new InvalidOperationException($"Solid '{name}' has no remaining mesh.");
        return solids.LastOrDefault(solid => solid.EntityId == root.Id) ?? solids[^1];
    }

    /// <summary>
    /// Closest distance between two live named solids. Works on open plate meshes.
    /// </summary>
    public static CadQueryJoint Joint(CadDocument document, string aName, string bName) =>
        CadQueryJointMeasure.Measure(document, aName, bName);

    private static void AppendVec(StringBuilder sb, System.Numerics.Vector3 v)
    {
        sb.Append(v.X.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Y.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Z.ToString("0.###", CultureInfo.InvariantCulture));
    }
}
