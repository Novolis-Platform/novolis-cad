namespace Novolis.Cad.Evaluation;

/// <summary>Post-model validation report for collider health and intersections.</summary>
public sealed class CadValidationReport
{
    public string Name { get; set; } = "";

    public bool Ok { get; set; }

    public int ColliderCount { get; set; }

    public int ErrorCount { get; set; }

    public int WarningCount { get; set; }

    public List<CadValidationIssue> Issues { get; set; } = [];
}
