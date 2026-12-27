namespace Novolis.Cad.Primitives;

/// <summary>Artwork placed on one face. <see cref="Order"/> is the draw level; default 0.</summary>
public sealed class CadFaceDecal
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Name { get; set; }

    /// <summary>Catalog name, built-in artwork, or image path.</summary>
    public string Artwork { get; set; } = "";

    /// <summary>Draw level. Lower draws first. Same level cannot occupy the same face area.</summary>
    public int Order { get; set; }

    /// <summary>Unrotated lower-left U in face metres.</summary>
    public float U { get; set; }

    /// <summary>Unrotated lower-left V in face metres.</summary>
    public float V { get; set; }

    public float Width { get; set; }

    public float Height { get; set; }

    public float RotationDeg { get; set; }
}
