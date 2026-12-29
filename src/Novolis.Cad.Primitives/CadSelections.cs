using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Reads named working sets from first-class <c>selections</c> or the older properties bag.</summary>
public static class CadSelections
{
    public const string DocumentPropertyKey = "selections";

    public static IReadOnlyDictionary<string, Guid[]> Read(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Selections is { Count: > 0 })
            return document.Selections;

        if (document.Properties is not null
            && document.Properties.TryGetValue(DocumentPropertyKey, out var element)
            && element.ValueKind == JsonValueKind.Object)
        {
            var parsed = element.Deserialize<Dictionary<string, Guid[]>>(CadJson.Options);
            if (parsed is { Count: > 0 })
                return parsed;
        }

        return new Dictionary<string, Guid[]>(StringComparer.Ordinal);
    }
}
