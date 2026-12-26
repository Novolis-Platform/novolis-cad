using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Evaluation;

/// <summary>World-space geometry for static interference checks. Input walls must be split at openings.</summary>
public static class StaticColliders
{
    public static CadPhysDocument Build(CadDocument doc)
    {
        var result = new CadPhysDocument { Name = doc.Name, UnitScaleMeters = doc.UnitScaleMeters };
        foreach (var e in doc.Entities)
        {
            if (e.Kind == "box" && e.RotationY == 0 && CadBoxGeometry.TryGetBox(e, out var c, out var h))
            {
                if (h.X <= 0 || h.Y <= 0 || h.Z <= 0) throw new InvalidDataException(e.Name);
                result.Colliders.Add(new() { Id = e.Id, EntityId = e.Id, Center = CadVec.From(c), HalfExtents = CadVec.From(h) });
                continue;
            }
            if (e.Kind is not ("wall" or "mesh" or "cylinder")) continue;
            var mesh = new CadMesh { Id = e.Id, EntityId = e.Id, Name = e.Name, Space = "world" };
            if (e.Kind == "mesh")
            {
                mesh.Vertices = e.MeshVertices?.Select(v => v.ToArray()).ToList() ?? [];
                mesh.Indices = e.MeshIndices?.ToList() ?? [];
            }
            else
            {
                var ring = e.Kind == "wall" ? Wall(e) : Cylinder(e);
                var lift = e.Kind == "wall"
                    ? new Vector3(0, e.Height, 0)
                    : CadCylinderAxis.Of(e) * e.Height;
                foreach (var (x, y, z) in ring)
                {
                    mesh.Vertices.Add([x, y, z]);
                    mesh.Vertices.Add([x + lift.X, y + lift.Y, z + lift.Z]);
                }
                for (int i = 0; i < ring.Length; i++)
                {
                    int a = i * 2, b = (i + 1) % ring.Length * 2;
                    mesh.Indices.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                    if (i > 0 && b != 0) mesh.Indices.AddRange(new[] { 0, a, b, 1, b + 1, a + 1 });
                }
            }
            if (mesh.Indices.Count == 0 || mesh.Indices.Count % 3 != 0 ||
                mesh.Indices.Any(i => i < 0 || i >= mesh.Vertices.Count) ||
                mesh.Vertices.Any(v => v.Length != 3 || v.Any(f => !float.IsFinite(f))))
                throw new InvalidDataException(e.Name);
            result.Meshes.Add(mesh);
            result.Colliders.Add(new() { Id = e.Id, EntityId = e.Id, Kind = "mesh", MeshId = mesh.Id });
        }
        return result;
    }

    private static (float,float,float)[] Wall(CadEntity e)
    {
        var a = e.A!;
        var b = e.B!;
        float x = b[0] - a[0], z = b[2] - a[2];
        float k = e.Thickness / (2 * float.Hypot(x, z));
        if (e.Height <= 0 || k <= 0 || a[1] != b[1]) throw new InvalidDataException(e.Name);
        return [(a[0]+z*k,a[1],a[2]-x*k),(b[0]+z*k,b[1],b[2]-x*k),
            (b[0]-z*k,b[1],b[2]+x*k),(a[0]-z*k,a[1],a[2]+x*k)];
    }

    // Circumscribed polygon bounds the curved surface conservatively.
    private static (float,float,float)[] Cylinder(CadEntity e)
    {
        var c = CadVec.To(e.Center);
        if (e.Radius <= 0 || e.Height <= 0) throw new InvalidDataException(e.Name);
        float radius = e.Radius / MathF.Cos(MathF.PI / 128);
        var axis = CadCylinderAxis.Of(e);
        CadCylinderAxis.Basis(axis, out var u, out var v);
        var bottom = c - axis * (e.Height * 0.5f);
        return Enumerable.Range(0, 128).Select(i =>
        {
            var (s, t) = MathF.SinCos(i * MathF.Tau / 128);
            var p = bottom + (u * t + v * s) * radius;
            return (p.X, p.Y, p.Z);
        }).ToArray();
    }
}