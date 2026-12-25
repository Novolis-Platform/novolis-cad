using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

public sealed record CadTourSolid(V[] Vertices, int[] Indices, V Center, V Half, V Color, string Name, Guid EntityId)
{
    public IReadOnlyList<string> Tags { get; init; } = [];
}
