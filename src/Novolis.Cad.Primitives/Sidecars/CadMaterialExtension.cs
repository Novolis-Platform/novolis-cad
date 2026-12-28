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

    /// <summary>Surface emission strength for a diffuser, screen, or status lamp.</summary>
    public float Emission { get; set; }

    public float Coat { get; set; }
    public float Sheen { get; set; }
    public float GrainMm { get; set; }
    public float ReliefMm { get; set; }
    public float Transmission { get; set; }
    public float Ior { get; set; } = 1.5f;
    public float Alpha { get; set; } = 1f;
    public float Anisotropy { get; set; }
    public string? Surface { get; set; }
}
