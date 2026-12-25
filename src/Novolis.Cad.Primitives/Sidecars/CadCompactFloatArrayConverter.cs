using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Compact <c>float[]</c> such as color, center, and translation.</summary>
public sealed class CadCompactFloatArrayConverter : JsonConverter<float[]>
{
    public override float[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<float[]>(ref reader, CadCompactJson.Bare)!;

    public override void Write(Utf8JsonWriter writer, float[] value, JsonSerializerOptions options) =>
        CadCompactJson.Write(writer, value);
}
