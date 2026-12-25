using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Compact <c>int[]</c> such as clone counts.</summary>
public sealed class CadCompactIntArrayConverter : JsonConverter<int[]>
{
    public override int[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<int[]>(ref reader, CadCompactJson.Bare)!;

    public override void Write(Utf8JsonWriter writer, int[] value, JsonSerializerOptions options) =>
        CadCompactJson.Write(writer, value);
}
