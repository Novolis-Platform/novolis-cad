namespace Novolis.Cad.Primitives;

/// <summary>Paint and layered decals on one named face. Stock stays on the entity.</summary>
public sealed class CadFaceLook
{
    public string Name { get; set; } = "";

    public float[]? Sample { get; set; }

    public float[]? Normal { get; set; }

    /// <summary>Face coating. Overrides the entity coating on this face.</summary>
    public string? Coating { get; set; }

    public List<CadFaceDecal>? Decals { get; set; }
}
