using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Writes number arrays on one line so indented documents stay readable without expanding every coordinate.</summary>
internal static class CadCompactJson
{
    internal static readonly JsonSerializerOptions Bare = new();

    public static void Write<T>(Utf8JsonWriter writer, T value) =>
        writer.WriteRawValue(JsonSerializer.SerializeToUtf8Bytes(value, Bare));
}
