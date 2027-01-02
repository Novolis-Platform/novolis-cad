namespace Novolis.Cad.Primitives;

/// <summary>Select entities by layer, space, and tag. Hierarchy stays a separate axis.</summary>
public static class CadClassificationQuery
{
    public static IReadOnlyList<CadEntity> Select(CadDocument document, CadClassificationFilter filter)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.IsEmpty)
            return document.Entities.ToArray();

        var resolved = ResolvedFilter.Create(document, filter);
        return document.Entities.Where(entity => Matches(entity, resolved)).ToArray();
    }

    public static bool Matches(CadDocument document, CadEntity entity, CadClassificationFilter filter)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.IsEmpty)
            return true;
        return Matches(entity, ResolvedFilter.Create(document, filter));
    }

    public static HashSet<Guid> SelectIds(CadDocument document, CadClassificationFilter filter) =>
        Select(document, filter).Select(entity => entity.Id).ToHashSet();

    private static bool Matches(CadEntity entity, ResolvedFilter filter) =>
        MatchesLayer(entity, filter) && MatchesSpace(entity, filter) && MatchesTag(entity, filter);

    private static bool MatchesLayer(CadEntity entity, ResolvedFilter filter)
    {
        if (filter.HasIncludeLayer)
        {
            if (entity.LayerId is not { } layerId || !filter.IncludeLayerIds.Contains(layerId))
                return false;
        }

        return entity.LayerId is not { } excludeId || !filter.ExcludeLayerIds.Contains(excludeId);
    }

    private static bool MatchesSpace(CadEntity entity, ResolvedFilter filter)
    {
        var membership = CadClassification.SpaceMembership(entity);
        if (filter.HasIncludeSpace
            && !membership.Any(filter.IncludeSpaceIds.Contains)
            && !(filter.IncludeUnspaced && membership.Count == 0))
            return false;
        if (filter.ExcludeSpaceIds.Count == 0)
            return true;

        if (filter.HasIncludeSpace)
        {
            // Shared boundaries stay when they still belong to an included space that is not excluded.
            return membership.Any(id =>
                filter.IncludeSpaceIds.Contains(id) && !filter.ExcludeSpaceIds.Contains(id));
        }

        return !membership.Any(filter.ExcludeSpaceIds.Contains);
    }

    private static bool MatchesTag(CadEntity entity, ResolvedFilter filter)
    {
        if (filter.IncludeTags.Count > 0)
        {
            if (filter.RequireAllIncludeTags)
            {
                foreach (var tag in filter.IncludeTags)
                {
                    if (!MatchesTagName(entity, tag, filter.UseSystemTags))
                        return false;
                }
            }
            else if (!filter.IncludeTags.Any(tag => MatchesTagName(entity, tag, filter.UseSystemTags)))
            {
                return false;
            }
        }

        foreach (var tag in filter.ExcludeTags)
        {
            if (MatchesTagName(entity, tag, filter.UseSystemTags))
                return false;
        }

        return true;
    }

    private static bool MatchesTagName(CadEntity entity, string tag, bool useSystemTags) =>
        CadClassification.HasTag(entity, tag)
        || (useSystemTags && CadClassificationAxes.HasSystemTag(entity, tag));

    private sealed class ResolvedFilter
    {
        public HashSet<Guid> IncludeLayerIds { get; } = [];
        public HashSet<Guid> ExcludeLayerIds { get; } = [];
        public HashSet<Guid> IncludeSpaceIds { get; } = [];
        public HashSet<Guid> ExcludeSpaceIds { get; } = [];
        public List<string> IncludeTags { get; } = [];
        public List<string> ExcludeTags { get; } = [];
        public bool RequireAllIncludeTags { get; init; }
        public bool HasIncludeLayer { get; init; }
        public bool HasIncludeSpace { get; init; }
        public bool IncludeUnspaced { get; init; }
        public bool UseSystemTags { get; init; }

        public static ResolvedFilter Create(CadDocument document, CadClassificationFilter filter)
        {
            var resolved = new ResolvedFilter
            {
                RequireAllIncludeTags = filter.RequireAllIncludeTags,
                HasIncludeLayer = filter.IncludeLayerIds.Count > 0 || filter.IncludeLayerNames.Count > 0,
                HasIncludeSpace = filter.IncludeSpaceIds.Count > 0 || filter.IncludeSpaceNames.Count > 0,
                IncludeUnspaced = filter.IncludeSpaceNames.Any(name =>
                    string.Equals(name, CadClassificationAxes.HullSpaceName, StringComparison.OrdinalIgnoreCase)),
                UseSystemTags = CadClassificationAxes.HasDeckLayers(document),
            };

            CopyIds(filter.IncludeLayerIds, resolved.IncludeLayerIds);
            CopyIds(filter.ExcludeLayerIds, resolved.ExcludeLayerIds);
            AddLayersByName(document, filter.IncludeLayerNames, resolved.IncludeLayerIds);
            AddLayersByName(document, filter.ExcludeLayerNames, resolved.ExcludeLayerIds);
            CopyIds(filter.IncludeSpaceIds, resolved.IncludeSpaceIds);
            CopyIds(filter.ExcludeSpaceIds, resolved.ExcludeSpaceIds);
            AddSpacesByName(document, filter.IncludeSpaceNames, resolved.IncludeSpaceIds);
            AddSpacesByName(document, filter.ExcludeSpaceNames, resolved.ExcludeSpaceIds);
            resolved.IncludeTags.AddRange(filter.IncludeTags.Where(tag => !string.IsNullOrWhiteSpace(tag)));
            resolved.ExcludeTags.AddRange(filter.ExcludeTags.Where(tag => !string.IsNullOrWhiteSpace(tag)));
            return resolved;
        }

        private static void CopyIds(IEnumerable<Guid> source, HashSet<Guid> destination)
        {
            foreach (var id in source)
                destination.Add(id);
        }

        private static void AddLayersByName(CadDocument document, IEnumerable<string> names, HashSet<Guid> layerIds)
        {
            foreach (var name in names)
            {
                var layer = CadClassification.FindLayerByName(document, name);
                if (layer is not null)
                    layerIds.Add(layer.Id);
            }
        }

        private static void AddSpacesByName(CadDocument document, IEnumerable<string> names, HashSet<Guid> spaceIds)
        {
            foreach (var name in names)
            {
                foreach (var space in CadClassification.SpacesNamed(document, name))
                    spaceIds.Add(space.Id);
                foreach (var space in CadDocumentHierarchy.Spaces(document)
                             .Where(node => string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase)
                                            && node.EntityId is not null))
                    spaceIds.Add(space.EntityId!.Value);
                if (string.Equals(name, CadClassificationAxes.HullSpaceName, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
        }
    }
}
