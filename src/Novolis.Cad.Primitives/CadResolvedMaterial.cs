namespace Novolis.Cad.Primitives;

/// <summary>Physical and visual identity resolved from the CAD catalog and entity.</summary>
public sealed class CadResolvedMaterial
{
    public string Name { get; init; } = "unspecified";
    public float[] Albedo { get; init; } = [0.64f, 0.72f, 0.75f];
    public float Roughness { get; init; } = 0.48f;
    public float Metalness { get; init; } = 0.05f;
    public float Density { get; init; }
    public float Emission { get; init; }
    public float Coat { get; init; }
    public float Sheen { get; init; }
    public float GrainMm { get; init; }
    public float ReliefMm { get; init; }
    public float Transmission { get; init; }
    public float Ior { get; init; } = 1.5f;
    public float Alpha { get; init; } = 1f;
    public float Anisotropy { get; init; }
    public string? Surface { get; init; }
    public string? RecipeId { get; init; }
    public string? CoatingRecipeId { get; init; }
}
