namespace Novolis.Cad.Primitives;

/// <summary>Sibling camera list for one CAD model. File name: <c>&lt;model-name&gt;.cameras.json</c>.</summary>
public sealed class CadCamerasDocument
{
    public string Format { get; set; } = "novolis.cameras";

    public int SchemaVersion { get; set; } = 1;

    public string? Model { get; set; }

    public string LinearUnit { get; set; } = "meter";

    /// <summary>Optional editor orbit pose. Named stills live in <see cref="Cameras"/>.</summary>
    public CadCamera? Viewport { get; set; }

    public List<CadNamedCamera> Cameras { get; set; } = [];
}
