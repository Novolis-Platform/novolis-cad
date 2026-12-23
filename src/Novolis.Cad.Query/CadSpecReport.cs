namespace Novolis.Cad.Query;

/// <summary>Result of checking a CAD document against a cadspec.</summary>
public sealed class CadSpecReport
{
    public string Format { get; set; } = "novolis.cadspec.report";

    public string? Spec { get; set; }

    public string? Document { get; set; }

    public string Status { get; set; } = "fail";

    public List<string> Findings { get; set; } = [];

    public bool Ok => Findings.Count == 0;
}
