using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Maps the stacking index to <c>level</c>. Older documents stored the same
/// integer under a previous property name; load accepts either and save writes <c>level</c>.
/// </summary>
internal static class CadLegacyLevelJson
{
    internal const string CurrentKey = "level";
    internal const string PreviousKey = "deck";

    public static void Rewrite(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj.TryGetPropertyValue(PreviousKey, out var previous) && previous is not null
                    && !obj.ContainsKey(CurrentKey))
                    obj[CurrentKey] = previous.DeepClone();
                obj.Remove(PreviousKey);
                foreach (var pair in obj.ToList())
                    Rewrite(pair.Value);
                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is JsonObject or JsonArray)
                        Rewrite(item);
                }

                break;
        }
    }

    public static T Read<T>(ref Utf8JsonReader reader)
    {
        var node = JsonNode.Parse(ref reader)
            ?? throw new JsonException($"Empty {typeof(T).Name}.");
        Rewrite(node);
        return node.Deserialize<T>(CadJson.PlainOptions)
            ?? throw new JsonException($"Empty {typeof(T).Name}.");
    }

    public static void Write<T>(Utf8JsonWriter writer, T value) =>
        JsonSerializer.Serialize(writer, value, CadJson.PlainOptions);
}

internal sealed class CadDocumentLevelConverter : JsonConverter<CadDocument>
{
    public override CadDocument Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Read<CadDocument>(ref reader);

    public override void Write(Utf8JsonWriter writer, CadDocument value, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Write(writer, value);
}

internal sealed class CadEntityLevelConverter : JsonConverter<CadEntity>
{
    public override CadEntity Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Read<CadEntity>(ref reader);

    public override void Write(Utf8JsonWriter writer, CadEntity value, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Write(writer, value);
}

internal sealed class CadInstanceLevelConverter : JsonConverter<CadInstance>
{
    public override CadInstance Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Read<CadInstance>(ref reader);

    public override void Write(Utf8JsonWriter writer, CadInstance value, JsonSerializerOptions options) =>
        CadLegacyLevelJson.Write(writer, value);
}
