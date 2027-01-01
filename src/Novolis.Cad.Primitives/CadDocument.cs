using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>In-memory / on-disk <c>novolis.cad</c> document (.cadjson).</summary>
public sealed class CadDocument
{
    public string Format { get; set; } = "novolis.cad";

    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = "Untitled";

    public CadGenerator Generator { get; set; } = new();

    public string? CreatedAt { get; set; }

    public string? ModifiedAt { get; set; }

    public float UnitScaleMeters { get; set; } = 1f;

    public string LinearUnit { get; set; } = "meter";

    public string AngleUnit { get; set; } = "radian";

    public CadCoordinateSystem CoordinateSystem { get; set; } = new();

    /// <summary>Optional sidecar path (layers catalog).</summary>
    public string? LayersDocument { get; set; }

    /// <summary>Optional sidecar path (shapes catalog).</summary>
    public string? ShapesDocument { get; set; }

    public List<CadLayer> Layers { get; set; } = [];

    public List<CadLinetype> Linetypes { get; set; } = [new() { Name = "Continuous" }];

    /// <summary>Optional inline shapes (may also use a sidecar).</summary>
    public List<CadShapeRef>? Shapes { get; set; }

    /// <summary>Reusable local definitions or hash-pinned sibling documents.</summary>
    public List<CadDefinition>? Definitions { get; set; }
    public List<CadMotion>? Motion { get; set; }

    public List<CadInstance>? Instances { get; set; }

    public List<CadEntity> Entities { get; set; } = [];

    public CadCamera Camera { get; set; } = new();

    /// <summary>Sun and sky used by Raylib and Cycles. Omitted documents use the default daylight environment.</summary>
    public CadEnvironment? Environment { get; set; }

    /// <summary>Named configurations and authored limits for movable CAD state.</summary>
    public CadDocumentStates? States { get; set; }

    /// <summary>Named working sets of entity ids. Older documents may store the same map in <c>properties.selections</c>.</summary>
    public Dictionary<string, Guid[]>? Selections { get; set; }

    public Dictionary<string, JsonElement>? Properties { get; set; }
}
