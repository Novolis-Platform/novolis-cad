using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Compact point lists such as <c>meshVertices</c> and <c>points</c>.</summary>
public sealed class CadCompactPointsConverter : JsonConverter<List<float[]>>
{
    public override List<float[]> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<List<float[]>>(ref reader, CadCompactJson.Bare)!;

    public override void Write(Utf8JsonWriter writer, List<float[]> value, JsonSerializerOptions options) =>
        CadCompactJson.Write(writer, value);
}
