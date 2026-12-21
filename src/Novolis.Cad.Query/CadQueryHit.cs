namespace Novolis.Cad.Query;

/// <summary>Compact entity hit from <see cref="CadQuery.Find"/>.</summary>
public readonly record struct CadQueryHit(Guid Id, string Kind, string? Name, string Summary);
