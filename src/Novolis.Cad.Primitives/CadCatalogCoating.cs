namespace Novolis.Cad.Primitives;

/// <summary>Sidecar coating entry.</summary>
public sealed class CadCatalogCoating
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Name { get; set; }

    public float[]? Albedo { get; set; }

    public float Roughness { get; set; } = 0.46f;

    public float Metalness { get; set; } = 0.08f;

    public float Coat { get; set; }

    public float Sheen { get; set; }

    public float ThicknessMm { get; set; } = 0.08f;

    public string? Surface { get; set; }
}
