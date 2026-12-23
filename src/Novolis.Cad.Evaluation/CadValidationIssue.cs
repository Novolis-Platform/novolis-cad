namespace Novolis.Cad.Evaluation;

/// <summary>One geometry validation finding after treating solids as colliders.</summary>
public sealed class CadValidationIssue
{
    public string Severity { get; set; } = "error";

    public string Code { get; set; } = "";

    public string Message { get; set; } = "";

    public string? Name { get; set; }

    public string? OtherName { get; set; }

    public float OverlapVolumeM3 { get; set; }
}
