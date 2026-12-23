namespace Novolis.Cad.Query;

/// <summary>Axis-aligned envelope. <c>inside</c> requires the measured box to lie within min/max. <c>match</c> requires equality within tolerance.</summary>
public sealed class CadSpecEnvelope
{
    public string Id { get; set; } = "";

    public string Mode { get; set; } = "inside";

    public string? Scope { get; set; }

    public List<string>? Entities { get; set; }

    public double[] Min { get; set; } = [0, 0, 0];

    public double[] Max { get; set; } = [0, 0, 0];

    public double? ToleranceM { get; set; }
}
