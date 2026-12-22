namespace Novolis.Cad.Primitives;

/// <summary>
/// Include / exclude over layers, spaces, and tags. Axes combine with AND.
/// Within an axis, include lists are OR. An empty include list leaves that axis open.
/// Exclude lists subtract after include. A shared boundary stays when it still belongs
/// to an included space that is not itself excluded.
/// </summary>
public sealed class CadClassificationFilter
{
    public List<Guid> IncludeLayerIds { get; set; } = [];

    public List<string> IncludeLayerNames { get; set; } = [];

    public List<Guid> ExcludeLayerIds { get; set; } = [];

    public List<string> ExcludeLayerNames { get; set; } = [];

    public List<Guid> IncludeSpaceIds { get; set; } = [];

    public List<string> IncludeSpaceNames { get; set; } = [];

    public List<Guid> ExcludeSpaceIds { get; set; } = [];

    public List<string> ExcludeSpaceNames { get; set; } = [];

    public List<string> IncludeTags { get; set; } = [];

    public List<string> ExcludeTags { get; set; } = [];

    /// <summary>When true, an entity must carry every <see cref="IncludeTags"/> value.</summary>
    public bool RequireAllIncludeTags { get; set; }

    public bool HasLayerConstraint =>
        IncludeLayerIds.Count > 0 || IncludeLayerNames.Count > 0
        || ExcludeLayerIds.Count > 0 || ExcludeLayerNames.Count > 0;

    public bool HasSpaceConstraint =>
        IncludeSpaceIds.Count > 0 || IncludeSpaceNames.Count > 0
        || ExcludeSpaceIds.Count > 0 || ExcludeSpaceNames.Count > 0;

    public bool HasTagConstraint => IncludeTags.Count > 0 || ExcludeTags.Count > 0;

    public bool IsEmpty => !HasLayerConstraint && !HasSpaceConstraint && !HasTagConstraint;
}
