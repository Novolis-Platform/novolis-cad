using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Compact entity hit from <see cref="CadQuery.Find"/>.</summary>
public readonly record struct CadQueryHit(Guid Id, CadEntityKind? Kind, string? Name, string Summary);
