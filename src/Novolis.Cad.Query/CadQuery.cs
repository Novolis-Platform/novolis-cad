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

    /// <summary>Mesh-to-mesh gap between two live named solids.</summary>
    public static float Gap(CadDocument document, string aName, string bName) =>
        CadQueryMesh.Gap(Live(document, aName), Live(document, bName));

    /// <summary>Mesh-to-mesh gap between two live solids.</summary>
    public static float Gap(CadTourSolid a, CadTourSolid b) =>
        CadQueryMesh.Gap(a, b);

    /// <summary>Closest point on a live named solid.</summary>
    public static System.Numerics.Vector3 Closest(CadDocument document, string name, System.Numerics.Vector3 point) =>
        Novolis.Cad.Evaluation.CadMeshClearance.ClosestOnMesh(point, CadQueryMesh.From(Live(document, name)));

    /// <summary>
    /// Sample a contact path on the seat solid and measure the gap to the leaf at each station.
    /// </summary>
    public static Novolis.Cad.Evaluation.CadContactPath ContactPath(
        CadDocument document,
        string leafName,
        string seatName,
        IReadOnlyList<System.Numerics.Vector3> stations,
        float squeezeM = 0f) =>
        CadQueryMesh.ContactPath(Live(document, leafName), Live(document, seatName), stations, squeezeM);

    /// <summary>Contact path between two live solids.</summary>
    public static Novolis.Cad.Evaluation.CadContactPath ContactPath(
        CadTourSolid leaf,
        CadTourSolid seat,
        IReadOnlyList<System.Numerics.Vector3> stations,
        float squeezeM = 0f) =>
        CadQueryMesh.ContactPath(leaf, seat, stations, squeezeM);

    /// <summary>Simply supported plate screening on measured spans.</summary>
    public static Novolis.Cad.Evaluation.CadPlateResult Plate(
        float spanA,
        float spanB,
        float thickness,
        float pressurePa,
        int terms = 19) =>
        Novolis.Cad.Evaluation.CadPlateStudy.Solve(spanA, spanB, thickness, pressurePa, terms);

    /// <summary>Cantilever beam screening from a measured free span.</summary>
    public static Novolis.Cad.Evaluation.CadCantileverResult Cantilever(
        float length,
        float width,
        float thickness,
        float pressurePa) =>
        Novolis.Cad.Evaluation.CadPlateStudy.Cantilever(length, width, thickness, pressurePa);

    /// <summary>Projected silhouette area of a live named solid.</summary>
    public static float PlanArea(
        CadDocument document,
        string name,
        System.Numerics.Vector3? axis = null,
        int grid = Novolis.Cad.Evaluation.CadPlanMeasure.DefaultGrid) =>
        PlanArea(Live(document, name), axis, grid);

    /// <summary>Projected silhouette area of a live solid.</summary>
    public static float PlanArea(
        CadTourSolid solid,
        System.Numerics.Vector3? axis = null,
        int grid = Novolis.Cad.Evaluation.CadPlanMeasure.DefaultGrid) =>
        Novolis.Cad.Evaluation.CadPlanMeasure.PlanArea(CadQueryMesh.From(solid), axis, grid);

    /// <summary>Stacked plan union and facing-side exposed areas of live named solids.</summary>
    public static Novolis.Cad.Evaluation.CadExposedPlan ExposedPlan(
        CadDocument document,
        IReadOnlyList<string> names,
        System.Numerics.Vector3 facing,
        int grid = Novolis.Cad.Evaluation.CadPlanMeasure.DefaultGrid) =>
        ExposedPlan(names.Select(name => Live(document, name)).ToArray(), facing, grid);

    /// <summary>Stacked plan union and facing-side exposed areas of live solids.</summary>
    public static Novolis.Cad.Evaluation.CadExposedPlan ExposedPlan(
        IReadOnlyList<CadTourSolid> solids,
        System.Numerics.Vector3 facing,
        int grid = Novolis.Cad.Evaluation.CadPlanMeasure.DefaultGrid) =>
        Novolis.Cad.Evaluation.CadPlanExposure.Measure(
            solids.Select(CadQueryMesh.From).ToArray(),
            facing,
            grid);

    /// <summary>Entity ids in a live solid graph, including sketches and consumed operands.</summary>
    public static IReadOnlyList<Guid> GraphIds(CadDocument document, Guid rootId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var index = document.Entities.ToDictionary(entity => entity.Id);
        var ids = new List<Guid>();
        var seen = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(rootId);
        while (stack.TryPop(out var id))
        {
            if (!seen.Add(id) || !index.TryGetValue(id, out var entity))
                continue;
            ids.Add(id);
            PushOperand(stack, entity.TargetId);
            PushOperand(stack, entity.CutterId);
            PushOperand(stack, entity.LeftId);
            PushOperand(stack, entity.RightId);
            PushOperand(stack, entity.SourceId);
        }

        return ids;
    }

    private static void PushOperand(Stack<Guid> stack, Guid? id)
    {
        if (id is { } value)
            stack.Push(value);
    }

    /// <summary>Translate a live solid graph in place, including consumed operands.</summary>
    public static void TranslateGraph(CadDocument document, Guid rootId, float dx, float dy, float dz) =>
        TranslateGraphs(document, [rootId], dx, dy, dz);

    /// <summary>Translate several live solid graphs, moving shared operands once.</summary>
    public static void TranslateGraphs(CadDocument document, IEnumerable<Guid> rootIds, float dx, float dy, float dz)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(rootIds);
        var delta = new System.Numerics.Vector3(dx, dy, dz);
        var moved = new HashSet<Guid>();
        foreach (var rootId in rootIds)
        {
            foreach (var id in GraphIds(document, rootId))
            {
                if (!moved.Add(id))
                    continue;
                var entity = document.Entities.FirstOrDefault(item => item.Id == id);
                if (entity is null)
                    continue;
                CadDocumentXform.Apply(entity, delta, 0f);
            }
        }
    }

    private static void AppendVec(StringBuilder sb, System.Numerics.Vector3 v)
    {
        sb.Append(v.X.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Y.ToString("0.###", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(v.Z.ToString("0.###", CultureInfo.InvariantCulture));
    }
}
