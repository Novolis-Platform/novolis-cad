using System.Numerics;

namespace Novolis.Cad.Query;

/// <summary>Named triangle mesh used by OBJ and STEP interchange.</summary>
public sealed record CadNamedMesh(string Name, IReadOnlyList<Vector3> Vertices, IReadOnlyList<int> Indices);
