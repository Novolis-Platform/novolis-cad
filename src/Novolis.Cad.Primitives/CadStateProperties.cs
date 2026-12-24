using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Reads <see cref="CadStateProperty"/> values from an entity bag.</summary>
public static class CadStateProperties
{
    public static string ToSchema(CadStateProperty property) => property switch
    {
        CadStateProperty.IntensityMax => "intensityMax",
        _ => throw new ArgumentOutOfRangeException(nameof(property), property, null),
    };

    public static bool TrySingle(CadEntity entity, CadStateProperty property, out float value)
    {
        value = 0f;
        return entity.Properties is not null
            && entity.Properties.TryGetValue(ToSchema(property), out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetSingle(out value);
    }
}
