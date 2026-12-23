using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Bounds and inventory for a <c>novolis.cad</c> document. File extension <c>.cadspec</c>.</summary>
public sealed class CadSpecDocument
{
    public string Format { get; set; } = "novolis.cadspec";

    public int SchemaVersion { get; set; } = 1;

    public string Name { get; set; } = "Untitled";

    /// <summary>Relative path to the <c>.cadjson</c> document, resolved from the spec directory.</summary>
    public string Document { get; set; } = "";

    public string Units { get; set; } = "meter";

    public CadCoordinateSystem? CoordinateSystem { get; set; }

    public double ToleranceM { get; set; } = 0.002;

    public string? Notes { get; set; }

    public List<CadSpecEnvelope>? Envelopes { get; set; }

    public List<CadSpecLevel>? Levels { get; set; }

    public List<CadSpecSpace>? Spaces { get; set; }

    public List<CadSpecOpening>? Openings { get; set; }

    public List<CadSpecStation>? Stations { get; set; }
}
