namespace Novolis.Cad.Query;

/// <summary>Compact document report for CLI and script hosts.</summary>
public sealed class CadSessionReport
{
    public required string Name { get; init; }

    public required string Summary { get; init; }

    public required IReadOnlyList<string> Roots { get; init; }

    public required IReadOnlyList<CadQueryHit> Entities { get; init; }

    public CadQueryBounds? Bounds { get; init; }

    public string? Selected { get; init; }

    public IReadOnlyList<CadFaceInfo> Faces { get; init; } = [];
}
