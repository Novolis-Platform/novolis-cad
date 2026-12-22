namespace Novolis.Cad.Primitives;

/// <summary>One moving panel of a door, French door, sliding door, hatch, or ramp.</summary>
public sealed class CadLeaf
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Name { get; set; }

    /// <summary>Hinge point in document meters.</summary>
    public float[] Hinge { get; set; } = [0f, 0f, 0f];

    /// <summary>Closed free-edge point. For a ramp this is the closed top of the leaf.</summary>
    public float[] Latch { get; set; } = [1f, 0f, 0f];

    public float Width { get; set; }

    public float Height { get; set; }

    public float Thickness { get; set; } = 0.04f;

    /// <summary><c>left</c>, <c>right</c>, or <c>bottom</c> for a ramp hinged at the sill.</summary>
    public string Hand { get; set; } = "left";

    /// <summary><c>in</c> or <c>out</c> relative to the host wall or hull.</summary>
    public string Face { get; set; } = "in";

    public CadLeafSwing Swing { get; set; } = new();
}
