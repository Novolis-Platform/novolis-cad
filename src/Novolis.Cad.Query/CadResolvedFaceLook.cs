using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Resolved coating and ordered decals on one face.</summary>
public sealed class CadResolvedFaceLook
{
    public required string Name { get; init; }

    public required CadFaceInfo Frame { get; init; }

    public string? Coating { get; init; }

    public required CadResolvedMaterial Shade { get; init; }

    public IReadOnlyList<CadFaceDecal> Decals { get; init; } = [];
}
