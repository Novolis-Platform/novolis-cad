using System.Text.Json;
using System.Text.Json.Serialization;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Blueprint;

/// <summary>Stacked level used by walls, spaces, and openings.</summary>
public sealed class CadBlueprintLevel
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Stable index. 0 is the reference level.</summary>
    public int Index { get; set; }

    public string Name { get; set; } = "Level 0";

    /// <summary>Finished-floor elevation in document meters.</summary>
    public float Elevation { get; set; }

    public float? ClearHeight { get; set; }

    public string? Description { get; set; }
}
