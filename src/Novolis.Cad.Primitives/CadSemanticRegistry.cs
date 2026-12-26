using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>
/// Document <c>properties.semanticRegistry</c>: assemblies, parts, and references.
/// Ownership lives here. Geometry stays on <see cref="CadEntity"/>.
/// </summary>
public sealed class CadSemanticRegistry
{
    public const string DocumentPropertyKey = "semanticRegistry";

    public List<CadSemanticAssembly> Assemblies { get; set; } = [];

    public List<CadSemanticPart> Parts { get; set; } = [];

    public List<CadSemanticReference> References { get; set; } = [];
}

/// <summary>Named assembly in <see cref="CadSemanticRegistry"/>.</summary>
public sealed class CadSemanticAssembly
{
    public string Id { get; set; } = "";

    public string System { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string Kind { get; set; } = "";

    public string? ParentId { get; set; }

    public int Functions { get; set; }

    public List<string> MemberPartIds { get; set; } = [];
}

/// <summary>Named part in <see cref="CadSemanticRegistry"/>.</summary>
public sealed class CadSemanticPart
{
    public string Id { get; set; } = "";

    public string AssemblyId { get; set; } = "";

    public string System { get; set; } = "";

    public string Kind { get; set; } = "";

    public int Functions { get; set; }

    public string DisplayName { get; set; } = "";

    public Guid? EntityId { get; set; }

    public bool Classified { get; set; } = true;
}

/// <summary>Named reference object in <see cref="CadSemanticRegistry"/>.</summary>
public sealed class CadSemanticReference
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? ParentId { get; set; }

    public Guid? EntityId { get; set; }
}

/// <summary>One node in the document ownership tree, or a space, layer, or tag axis entry.</summary>
public sealed class CadHierarchyNode
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary><c>document</c>, <c>assembly</c>, <c>part</c>, <c>space</c>, <c>layer</c>, <c>entity</c>, or <c>group</c>.</summary>
    public required string Kind { get; init; }

    public Guid? EntityId { get; init; }

    public List<Guid> EntityIds { get; init; } = [];

    public List<CadHierarchyNode> Children { get; init; } = [];

    [JsonIgnore]
    public int MemberCount => EntityIds.Count;
}
