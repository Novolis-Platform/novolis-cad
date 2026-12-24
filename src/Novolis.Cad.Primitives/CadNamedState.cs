namespace Novolis.Cad.Primitives;

/// <summary>A named snapshot of CAD state channel values.</summary>
public sealed class CadNamedState
{
    public string Name { get; set; } = "";

    public Dictionary<string, float> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
