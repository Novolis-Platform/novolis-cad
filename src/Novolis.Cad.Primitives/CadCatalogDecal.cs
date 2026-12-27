namespace Novolis.Cad.Primitives;

/// <summary>Sidecar decal artwork entry.</summary>
public sealed class CadCatalogDecal
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Name { get; set; }

    /// <summary>Image path relative to the document, or a built-in artwork name.</summary>
    public string? Artwork { get; set; }
}
