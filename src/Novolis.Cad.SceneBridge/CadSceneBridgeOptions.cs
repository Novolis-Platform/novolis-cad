using Novolis.Cad.Primitives;

namespace Novolis.Cad.SceneBridge;

/// <summary>Options for <see cref="CadSceneBridge"/>.</summary>
public sealed class CadSceneBridgeOptions
{
    /// <summary>When true and the scene has no lights after conversion, add Key/Fill/Rim. CAD render paths leave this false.</summary>
    public bool EnsureStudioLights { get; set; }

    /// <summary>When false, skip CAD camera entities. 4D stages keep stage cameras.</summary>
    public bool IncludeCameras { get; set; } = true;

    /// <summary>When false, skip the CAD environment sun. 4D stages own the sun.</summary>
    public bool IncludeEnvironmentSun { get; set; } = true;

    /// <summary>When false, skip CAD light entities.</summary>
    public bool IncludeCadLights { get; set; } = true;

    /// <summary>When false, skip fixture lamps synthesized from emissive solids.</summary>
    public bool IncludeFixtureLights { get; set; } = true;

    /// <summary>Optional path to a <c>.cadshapejson</c> catalog for side shape colors.</summary>
    public string? ShapeCatalogPath { get; set; }

    /// <summary>Include ceiling plates when tessellating spaces.</summary>
    public bool IncludeSpaceCeilings { get; set; }

    /// <summary>When set, tessellate only entities that match layers, spaces, and tags.</summary>
    public CadClassificationFilter? Classification { get; set; }

    /// <summary>When set, tessellate only remaining roots of this selection.</summary>
    public IReadOnlyCollection<Guid>? SolidIds { get; set; }

    /// <summary>Optional CAD source path stored on the scene link.</summary>
    public string? SourcePath { get; set; }
}
