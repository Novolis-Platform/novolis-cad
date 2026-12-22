using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge.Tessellation;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Query;

internal static class CadOrientedSolids
{
    public static CadEntity Cylinder(string name, Vector3 center, Vector3 axis, float radius, float height)
    {
        var n = Vector3.Normalize(axis);
        if (MathF.Abs(n.Y) > 0.99f)
        {
            return new CadEntity
            {
                Name = name,
                Kind = CadKinds.ToSchema(CadEntityKind.Cylinder),
                Center = CadVec.From(center),
                Radius = radius,
                Height = height,
            };
        }

        var mesh = CadSolidTessellator.Cylinder(radius, height, 24);
        mesh.Transform(RotationFromY(n) * Matrix4x4.CreateTranslation(center));
        return MeshEntity(name, mesh);
    }

    public static CadEntity BoxFromRect(string name, Vector3 origin, Vector3 u, Vector3 v, Vector3 normal, float width, float depth, float height)
    {
        var hx = width * 0.5f;
        var hz = depth * 0.5f;
        var hy = height * 0.5f;
        var center = origin + Vector3.Normalize(normal) * hy;
        var mesh = CadSolidTessellator.Box(new Vector3(hx, hy, hz));
        var basis = Basis(u, normal, v);
        mesh.Transform(basis * Matrix4x4.CreateTranslation(center));
        return MeshEntity(name, mesh);
    }

    private static CadEntity MeshEntity(string name, EditableMesh mesh) => new()
    {
        Name = name,
        Kind = CadKinds.ToSchema(CadEntityKind.Mesh),
        MeshVertices = mesh.Vertices.Select(v => CadVec.From(v)).ToList(),
        MeshIndices = mesh.Indices.ToList(),
    };

    private static Matrix4x4 RotationFromY(Vector3 axis)
    {
        var y = Vector3.Normalize(axis);
        var x = Vector3.Normalize(Vector3.Cross(MathF.Abs(y.Y) > 0.9f ? Vector3.UnitZ : Vector3.UnitY, y));
        if (x.LengthSquared() < 1e-8f)
            x = Vector3.UnitX;
        var z = Vector3.Normalize(Vector3.Cross(x, y));
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0,
            y.X, y.Y, y.Z, 0,
            z.X, z.Y, z.Z, 0,
            0, 0, 0, 1);
    }

    private static Matrix4x4 Basis(Vector3 u, Vector3 normal, Vector3 v)
    {
        var x = Vector3.Normalize(u);
        var y = Vector3.Normalize(normal);
        var z = Vector3.Normalize(v);
        return new Matrix4x4(
            x.X, x.Y, x.Z, 0,
            y.X, y.Y, y.Z, 0,
            z.X, z.Y, z.Z, 0,
            0, 0, 0, 1);
    }
}
