using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>JSON options for .cadjson / sidecar interchange.</summary>
public static class CadJson
{
    /// <summary>Serializer options without stacking-index rewrite. Used by converters to avoid recursion.</summary>
    public static readonly JsonSerializerOptions PlainOptions = CreatePlain();

    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions CreatePlain() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new CadCompactFloatArrayConverter(),
            new CadCompactPointsConverter(),
            new CadCompactIntListConverter(),
            new CadCompactIntArrayConverter(),
            new CadCompactJsonElementConverter(),
        },
    };

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(PlainOptions);
        options.Converters.Add(new CadDocumentLevelConverter());
        options.Converters.Add(new CadEntityLevelConverter());
        options.Converters.Add(new CadInstanceLevelConverter());
        return options;
    }
}
