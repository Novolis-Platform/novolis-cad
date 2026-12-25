using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

public sealed class CadLayer
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "0";

    [JsonIgnore]
    public bool Visible { get; set; } = true;

    [JsonPropertyName("visible")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? VisibleStored
    {
        get => Visible ? null : false;
        set => Visible = value ?? true;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Locked { get; set; }

    public float[]? Color { get; set; }
}
