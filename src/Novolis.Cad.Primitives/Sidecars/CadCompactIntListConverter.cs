using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Compact index lists such as <c>meshIndices</c>.</summary>
public sealed class CadCompactIntListConverter : JsonConverter<List<int>>
{
    public override List<int> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<List<int>>(ref reader, CadCompactJson.Bare)!;

    public override void Write(Utf8JsonWriter writer, List<int> value, JsonSerializerOptions options) =>
        CadCompactJson.Write(writer, value);
}
