using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Stock plus whole-part and face looks for one solid.</summary>
public sealed class CadResolvedLook
{
    public required CadResolvedMaterial Material { get; init; }

    public string? Coating { get; init; }

    public IReadOnlyList<CadResolvedFaceLook> Faces { get; init; } = [];
}
