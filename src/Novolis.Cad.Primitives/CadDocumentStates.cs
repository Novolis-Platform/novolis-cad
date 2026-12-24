namespace Novolis.Cad.Primitives;

/// <summary>Persisted CAD configurations, current values, and authored limits.</summary>
public sealed class CadDocumentStates
{
    public string? Current { get; set; }

    public Dictionary<string, CadNamedState>? Named { get; set; }

    public Dictionary<string, float>? Values { get; set; }

    public List<CadStateLimit>? Limits { get; set; }
}
