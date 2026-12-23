namespace Novolis.Cad.Primitives;

/// <summary>
/// Flatten <c>insert</c> placements into ordinary entities.
/// Nested inserts resolve first. The published document needs no sibling files.
/// </summary>
public static class CadDocumentResolve
{
    private const int MaxDepth = 32;

    public static void Resolve(CadDocument document, string documentPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        var stack = new HashSet<string>(PathComparer);
        Resolve(document, Path.GetFullPath(documentPath), stack, 0);
    }

    public static bool HasInserts(CadDocument document) =>
        document.Entities.Any(CadInsert.Is);

    private static void Resolve(CadDocument document, string documentPath, HashSet<string> stack, int depth)
    {
        if (depth > MaxDepth)
            throw new InvalidOperationException("Insert nesting is deeper than 32.");
        if (!stack.Add(documentPath))
            throw new InvalidOperationException($"Insert cycle includes '{documentPath}'.");

        try
        {
            while (true)
            {
                var insert = document.Entities.FirstOrDefault(CadInsert.Is);
                if (insert is null)
                    return;
                Flatten(document, documentPath, insert, stack, depth);
            }
        }
        finally
        {
            stack.Remove(documentPath);
        }
    }

    private static void Flatten(
        CadDocument document,
        string documentPath,
        CadEntity insert,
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
        Resolve(child, unitPath, stack, depth + 1);
        CadDocumentMerge.Merge(document, child, insert.Transform, insert.Name ?? "insert");
        document.Entities.Remove(insert);
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
