using System.Numerics;
using System.Runtime.CompilerServices;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Keeps <c>insert</c> placements live: expand referenced CADJSON for editing,
/// then strip the resolved members on save so the parent file stays a reference.
/// </summary>
public static class CadInsertDisplay
{
    private const int MaxDepth = 32;
    private sealed record Snapshot(HashSet<Guid> Members);
    private static readonly ConditionalWeakTable<CadDocument, Snapshot> Expanded = new();

    public static bool IsExpanded(CadDocument document) => Expanded.TryGetValue(document, out _);

    public static bool IsMember(CadDocument document, Guid id) =>
        Expanded.TryGetValue(document, out var snapshot) && snapshot.Members.Contains(id);

    public static IReadOnlyCollection<Guid> MembersOf(CadDocument document, Guid insertId)
    {
        if (!Expanded.TryGetValue(document, out var snapshot))
            return [];

        var ids = new List<Guid>();
        foreach (var entity in document.Entities)
        {
            if (!snapshot.Members.Contains(entity.Id))
                continue;
            if (OwnedBy(document, entity, insertId))
                ids.Add(entity.Id);
        }

        return ids;
    }

    public static List<CadEntity> Local(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!Expanded.TryGetValue(document, out var snapshot))
            return document.Entities;
        return document.Entities.Where(entity => !snapshot.Members.Contains(entity.Id)).ToList();
    }

    public static void Expand(CadDocument document, string documentPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        Collapse(document);
        var members = new HashSet<Guid>();
        var stack = new HashSet<string>(PathComparer);
        Expand(document, Path.GetFullPath(documentPath), members, stack, 0);
        Expanded.AddOrUpdate(document, new Snapshot(members));
    }

    public static void Adopt(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var inserts = document.Entities.Where(CadInsert.Is).Select(entity => entity.Id).ToHashSet();
        if (inserts.Count == 0)
        {
            Expanded.Remove(document);
            return;
        }

        var members = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            if (CadInsert.Is(entity))
                continue;
            if (inserts.Any(insertId => OwnedBy(document, entity, insertId)))
                members.Add(entity.Id);
        }

        Expanded.AddOrUpdate(document, new Snapshot(members));
    }

    public static void Collapse(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!Expanded.TryGetValue(document, out var snapshot))
            return;
        document.Entities.RemoveAll(entity => snapshot.Members.Contains(entity.Id));
        Expanded.Remove(document);
    }

    public static CadEntity Place(CadDocument document, string documentPath, string unitPath, string name, Vector3 center, float yawRadians = 0f)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!File.Exists(unitPath))
            throw new InvalidOperationException($"Insert source not found: {Path.GetFullPath(unitPath)}");

        var insert = CadInsert.Create(name, CadInsert.RelativeSource(documentPath, unitPath), center, yawRadians);
        insert.LayerId = CadVec.EnsureDefaultLayer(document);
        document.Entities.Add(insert);
        Expand(document, documentPath);
        return insert;
    }

    private static void Expand(
        CadDocument document,
        string documentPath,
        HashSet<string> stack,
        int depth) =>
        Expand(document, documentPath, [], stack, depth);

    private static void Expand(
        CadDocument document,
        string documentPath,
        HashSet<Guid> members,
        HashSet<string> stack,
        int depth)
    {
        if (depth > MaxDepth)
            throw new InvalidOperationException("Insert nesting is deeper than 32.");
        if (!stack.Add(documentPath))
            throw new InvalidOperationException($"Insert cycle includes '{documentPath}'.");

        try
        {
            foreach (var insert in document.Entities.Where(CadInsert.Is).ToList())
                ExpandInsert(document, documentPath, insert, members, stack, depth);
        }
        finally
        {
            stack.Remove(documentPath);
        }
    }

    private static void ExpandInsert(
        CadDocument document,
        string documentPath,
        CadEntity insert,
        HashSet<Guid> members,
        HashSet<string> stack,
        int depth)
    {
        if (string.IsNullOrWhiteSpace(insert.Source))
            throw new InvalidOperationException($"Insert '{insert.Name ?? insert.Id.ToString("N")}' has no source.");
        if (insert.Transform is null)
            throw new InvalidOperationException($"Insert '{insert.Name ?? insert.Id.ToString("N")}' has no transform.");

        var unitPath = CadInsert.ResolvePath(documentPath, insert.Source);
        if (!File.Exists(unitPath))
            throw new InvalidOperationException($"Insert source not found: {unitPath}");
        if (stack.Contains(unitPath))
            throw new InvalidOperationException($"Insert cycle includes '{unitPath}'.");

        var child = CadDocumentFile.Open(unitPath);
        if (CadDocumentResolve.HasInserts(child))
            Expand(child, unitPath, stack, depth + 1);

        var before = document.Entities.Select(entity => entity.Id).ToHashSet();
        CadDocumentMerge.Merge(document, child, insert.Transform, insert.Name ?? "insert");
        foreach (var entity in document.Entities)
        {
            if (before.Contains(entity.Id))
                continue;
            members.Add(entity.Id);
            if (CadEntityOwnership.ParentOf(entity) is null)
                CadEntityOwnership.SetParent(entity, insert.Id);
        }
    }

    private static bool OwnedBy(CadDocument document, CadEntity entity, Guid insertId)
    {
        var seen = new HashSet<Guid>();
        var current = entity;
        while (CadEntityOwnership.ParentOf(current) is { } parentId)
        {
            if (!seen.Add(parentId))
                return false;
            if (parentId == insertId)
                return true;
            var parent = document.Entities.FirstOrDefault(candidate => candidate.Id == parentId);
            if (parent is null)
                return false;
            current = parent;
        }

        return false;
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
