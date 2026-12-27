using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

namespace Novolis.Cad.SceneBridge.Tessellation;

/// <summary>Tessellates analytic CAD solids into <see cref="EditableMesh"/>.</summary>
public static class CadSolidTessellator
{
    public static EditableMesh? TryTessellate(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        switch (entity.Kind.ToLowerInvariant())
        {
            case "box" when CadBoxGeometry.TryGetBox(entity, out var center, out var he):
            {
                var mesh = Box(he);
                mesh.Transform(Matrix4x4.CreateTranslation(center));
                return mesh;
            }
            case "sphere" when entity.Center is not null:
            {
                var mesh = Sphere(entity.Radius, 12, 16);
                mesh.Transform(Matrix4x4.CreateTranslation(CadVec.To(entity.Center)));
                return mesh;
            }
            case "cylinder" when entity.Center is not null:
            {
                var mesh = Cylinder(entity.Radius, entity.Height, 24);
                mesh.Transform(CadCylinderAxis.Placement(entity));
                return mesh;
            }
            case "tube" when entity.Center is not null:
            {
                var inner = entity.RadiusTop > 1e-5f ? entity.RadiusTop : MathF.Max(0f, entity.Radius - MathF.Max(entity.Thickness, 0.01f));
                var mesh = Tube(entity.Radius, inner, entity.Height, 24);
                mesh.Transform(CadCylinderAxis.Placement(entity));
                return mesh;
            }
            case "cone" when entity.Center is not null:
            {
                var mesh = Cone(entity.Radius, entity.Height, 24, entity.RadiusTop);
                mesh.Transform(Matrix4x4.CreateTranslation(CadVec.To(entity.Center)));
                return mesh;
            }
            case "wedge" when CadBoxGeometry.TryGetBox(entity, out var wedgeCenter, out var wedgeHe):
            {
                var mesh = Wedge(wedgeHe);
                mesh.Transform(Matrix4x4.CreateTranslation(wedgeCenter));
                return mesh;
            }
            case "mesh" when entity.MeshVertices is { Count: > 0 } && entity.MeshIndices is { Count: > 0 }:
                return FromStored(entity);
            default:
                return null;
        }
    }

    public static EditableMesh FromStored(CadEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var verts = entity.MeshVertices!.Select(v => CadVec.To(v)).ToList();
        return new EditableMesh(verts, entity.MeshIndices!);
    }

    public static void StoreOnEntity(CadEntity entity, EditableMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(mesh);
        entity.MeshVertices = mesh.Vertices.Select(v => CadVec.From(v)).ToList();
        entity.MeshIndices = mesh.Indices.ToList();
    }

    public static EditableMesh Box(Vector3 he)
    {
        var verts = new Vector3[]
        {
            new(-he.X, -he.Y, -he.Z), new(he.X, -he.Y, -he.Z), new(he.X, he.Y, -he.Z), new(-he.X, he.Y, -he.Z),
            new(-he.X, -he.Y, he.Z), new(he.X, -he.Y, he.Z), new(he.X, he.Y, he.Z), new(-he.X, he.Y, he.Z),
        };
        int[] inds =
        [
            0, 2, 1, 0, 3, 2,
            4, 5, 6, 4, 6, 7,
            0, 5, 4, 0, 1, 5,
            2, 7, 6, 2, 3, 7,
            0, 7, 3, 0, 4, 7,
            1, 6, 5, 1, 2, 6,
        ];
        return new EditableMesh(verts, inds);
    }

    public static EditableMesh Sphere(float radius, int rings, int slices)
    {
        var verts = new List<Vector3>();
        var inds = new List<int>();
        for (var y = 0; y <= rings; y++)
        {
            var v = y / (float)rings;
            var phi = v * MathF.PI;
            for (var x = 0; x <= slices; x++)
            {
                var u = x / (float)slices;
                var theta = u * MathF.PI * 2f;
                verts.Add(new Vector3(
                    MathF.Sin(phi) * MathF.Cos(theta) * radius,
                    MathF.Cos(phi) * radius,
                    MathF.Sin(phi) * MathF.Sin(theta) * radius));
            }
        }

        for (var y = 0; y < rings; y++)
        {
            for (var x = 0; x < slices; x++)
            {
                var i0 = y * (slices + 1) + x;
                var i1 = i0 + slices + 1;
                inds.Add(i0);
                inds.Add(i0 + 1);
                inds.Add(i1);
                inds.Add(i0 + 1);
                inds.Add(i1 + 1);
                inds.Add(i1);
            }
        }

        return new EditableMesh(verts, inds);
    }

    public static EditableMesh Cylinder(float radius, float height, int slices)
    {
        var verts = new List<Vector3>();
        var inds = new List<int>();
        var hy = height * 0.5f;
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var x = MathF.Cos(a) * radius;
            var z = MathF.Sin(a) * radius;
            verts.Add(new Vector3(x, -hy, z));
            verts.Add(new Vector3(x, hy, z));
        }

        for (var i = 0; i < slices; i++)
        {
            var i0 = i * 2;
            var i1 = ((i + 1) % slices) * 2;
            inds.Add(i0);
            inds.Add(i0 + 1);
            inds.Add(i1);
            inds.Add(i1);
            inds.Add(i0 + 1);
            inds.Add(i1 + 1);
        }

        var bottomCenter = verts.Count;
        verts.Add(new Vector3(0, -hy, 0));
        var topCenter = verts.Count;
        verts.Add(new Vector3(0, hy, 0));
        for (var i = 0; i < slices; i++)
        {
            var i0 = i * 2;
            var i1 = ((i + 1) % slices) * 2;
            inds.Add(bottomCenter);
            inds.Add(i0);
            inds.Add(i1);
            inds.Add(topCenter);
            inds.Add(i1 + 1);
            inds.Add(i0 + 1);
        }

        return new EditableMesh(verts, inds);
    }

    public static EditableMesh Tube(float outerRadius, float innerRadius, float height, int slices)
    {
        var outer = MathF.Max(outerRadius, 1e-4f);
        var inner = System.Math.Clamp(innerRadius, 1e-4f, outer - 1e-4f);
        var verts = new List<Vector3>();
        var inds = new List<int>();
        var hy = height * 0.5f;
        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var c = MathF.Cos(a);
            var s = MathF.Sin(a);
            verts.Add(new Vector3(c * outer, -hy, s * outer));
            verts.Add(new Vector3(c * outer, hy, s * outer));
            verts.Add(new Vector3(c * inner, -hy, s * inner));
            verts.Add(new Vector3(c * inner, hy, s * inner));
        }

        for (var i = 0; i < slices; i++)
        {
            var i0 = i * 4;
            var i1 = ((i + 1) % slices) * 4;
            inds.Add(i0);
            inds.Add(i0 + 1);
            inds.Add(i1);
            inds.Add(i1);
            inds.Add(i0 + 1);
            inds.Add(i1 + 1);

            inds.Add(i0 + 2);
            inds.Add(i1 + 2);
            inds.Add(i0 + 3);
            inds.Add(i1 + 2);
            inds.Add(i1 + 3);
            inds.Add(i0 + 3);

            inds.Add(i0);
            inds.Add(i1);
            inds.Add(i0 + 2);
            inds.Add(i1);
            inds.Add(i1 + 2);
            inds.Add(i0 + 2);

            inds.Add(i0 + 1);
            inds.Add(i0 + 3);
            inds.Add(i1 + 1);
            inds.Add(i1 + 1);
            inds.Add(i0 + 3);
            inds.Add(i1 + 3);
        }

        return new EditableMesh(verts, inds);
    }

    public static EditableMesh Cone(float radius, float height, int slices, float radiusTop = 0f)
    {
        var verts = new List<Vector3>();
        var inds = new List<int>();
        var hy = height * 0.5f;
        var top = MathF.Max(0f, radiusTop);
        if (top <= 1e-5f)
        {
            var apex = 0;
            verts.Add(new Vector3(0, hy, 0));
            for (var i = 0; i < slices; i++)
            {
                var a = i / (float)slices * MathF.PI * 2f;
                verts.Add(new Vector3(MathF.Cos(a) * radius, -hy, MathF.Sin(a) * radius));
            }

            for (var i = 0; i < slices; i++)
            {
                var current = i + 1;
                var next = (i + 1) % slices + 1;
                inds.Add(apex);
                inds.Add(next);
                inds.Add(current);
            }

            var pointedBottom = verts.Count;
            verts.Add(new Vector3(0, -hy, 0));
            for (var i = 0; i < slices; i++)
            {
                var current = i + 1;
                var next = (i + 1) % slices + 1;
                inds.Add(pointedBottom);
                inds.Add(current);
                inds.Add(next);
            }

            return new EditableMesh(verts, inds);
        }

        for (var i = 0; i < slices; i++)
        {
            var a = i / (float)slices * MathF.PI * 2f;
            var c = MathF.Cos(a);
            var s = MathF.Sin(a);
            verts.Add(new Vector3(c * radius, -hy, s * radius));
            verts.Add(new Vector3(c * top, hy, s * top));
        }

        for (var i = 0; i < slices; i++)
        {
            var i0 = i * 2;
            var i1 = ((i + 1) % slices) * 2;
            inds.Add(i0);
            inds.Add(i0 + 1);
            inds.Add(i1);
            inds.Add(i1);
            inds.Add(i0 + 1);
            inds.Add(i1 + 1);
        }

        var bottomCenter = verts.Count;
        verts.Add(new Vector3(0, -hy, 0));
        var topCenter = verts.Count;
        verts.Add(new Vector3(0, hy, 0));
        for (var i = 0; i < slices; i++)
        {
            var i0 = i * 2;
            var i1 = ((i + 1) % slices) * 2;
            inds.Add(bottomCenter);
            inds.Add(i0);
            inds.Add(i1);
            inds.Add(topCenter);
            inds.Add(i1 + 1);
            inds.Add(i0 + 1);
        }

        return new EditableMesh(verts, inds);
    }

    public static EditableMesh Wedge(Vector3 he)
    {
        var verts = new Vector3[]
        {
            new(-he.X, -he.Y, -he.Z),
            new(he.X, -he.Y, -he.Z),
            new(he.X, -he.Y, he.Z),
            new(-he.X, -he.Y, he.Z),
            new(-he.X, he.Y, -he.Z),
            new(he.X, he.Y, -he.Z),
        };
        int[] inds =
        [
            0, 1, 2, 0, 2, 3,
            0, 5, 1, 0, 4, 5,
            0, 3, 4,
            1, 5, 2,
            3, 5, 4, 3, 2, 5,
        ];
        return new EditableMesh(verts, inds);
    }
}
