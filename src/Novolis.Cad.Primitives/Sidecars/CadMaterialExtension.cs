using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

public sealed class CadMaterialExtension
{
    public string? Preset { get; set; }
    public float[]? Albedo { get; set; }
    public float Roughness { get; set; } = 0.5f;
    public float Metalness { get; set; }

    /// <summary>Optional density in kg/m³. Named presets still resolve through <see cref="CadMaterials"/>.</summary>
    public float? Density { get; set; }
}
