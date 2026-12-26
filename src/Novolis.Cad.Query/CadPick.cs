using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>
/// Typesafe working-set query. Axes combine with AND.
/// An empty pick is rejected so a whole document cannot be selected by accident.
/// </summary>
public sealed class CadPick
{
    /// <summary>Exact entity name, case-insensitive. Use <see cref="NameContains"/> for a substring.</summary>
    public string? Name { get; set; }

    /// <summary>Name substring, case-insensitive.</summary>
    public string? NameContains { get; set; }

    public CadEntityKind? Kind { get; set; }

    /// <summary>Match <c>properties</c> key, optionally with <see cref="PropertyValue"/>.</summary>
    public string? Property { get; set; }

    public string? PropertyValue { get; set; }

    public CadClassificationFilter Classification { get; set; } = new();

    /// <summary>
    /// Include descendants linked by <c>parentId</c> or <c>properties.physicalRelationship.parent</c>,
    /// plus each descendant solid graph.
    /// </summary>
    public bool Related { get; set; }

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Name)
        && string.IsNullOrWhiteSpace(NameContains)
        && Kind is null
        && string.IsNullOrWhiteSpace(Property)
        && Classification.IsEmpty;

    public static CadPick Named(string name) => new() { Name = name };

    public CadPick WithRelated()
    {
        Related = true;
        return this;
    }
}
