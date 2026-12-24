namespace Novolis.Cad.Primitives;

/// <summary>Authored min/max override for one discovered state channel.</summary>
public sealed class CadStateLimit
{
    public string Id { get; set; } = "";

    public float? Min { get; set; }

    public float? Max { get; set; }
}
