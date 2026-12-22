using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Novolis.Cad.Primitives;
using Novolis.Cad.SceneBridge;
using Novolis.Math.Geometry;

namespace Novolis.Cad.Evaluation;

/// <summary>Tessellates CAD solids into <c>novolis.cad.phys</c> with primitive or triangle-mesh colliders.</summary>
public sealed class CadPhysExporter
{
    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public CadPhysDocument Build(CadDocument document, string? baseDocumentRelative = "draft.cadjson")
    {
        ArgumentNullException.ThrowIfNull(document);
        var now = DateTime.UtcNow.ToString("O");
        var phys = new CadPhysDocument
        {
            Name = document.Name,
            UnitScaleMeters = document.UnitScaleMeters,
            BaseDocument = baseDocumentRelative,
            CreatedAt = now,
            ModifiedAt = now,
            Generator = new CadGenerator { Name = "Novolis.Cad", Version = "2026.1.0" },
        };

        var cache = new CadModelEvaluator().Evaluate(document);
        var consumed = OperandIds(document);
        foreach (var entity in document.Entities)
        {
            if (consumed.Contains(entity.Id))
                continue;
            if (entity.Kind.Equals("space", StringComparison.OrdinalIgnoreCase))
                continue;
            if (TryAddPrimitive(phys, entity))
                continue;
            var mesh = MeshOf(entity, cache);
            if (mesh is not { TriangleCount: > 0 })
                continue;
            AddMeshCollider(phys, entity, mesh);
        }

        return phys;
    }

    public void Write(CadPhysDocument phys, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(phys, _json));
    }

    private static bool TryAddPrimitive(CadPhysDocument phys, CadEntity entity)
    {
        switch (entity.Kind.ToLowerInvariant())
        {
            case "box" when CadShipGeometry.TryGetBox(entity, out var boxCenter, out var he):
            {
                var (mesh, verts, inds) = BoxMeshLocal(he);
                mesh.EntityId = entity.Id;
                mesh.Name = (entity.Name ?? "box") + "-mesh";
                mesh.Material = entity.Material;
                phys.Meshes.Add(mesh);
                phys.Colliders.Add(new CadCollider
                {
                    EntityId = entity.Id,
                    Kind = "box",
                    Center = CadVec.From(boxCenter),
                    HalfExtents = CadVec.From(he),
                    Body = BodyOf(entity, 8f * he.X * he.Y * he.Z, BoxInertia(1f, he)),
                });
                _ = verts;
                _ = inds;
                return true;
            }
            case "sphere" when entity.Center is not null:
            {
                var (mesh, _) = SphereMeshLocal(entity.Radius, 16, 24);
                mesh.EntityId = entity.Id;
                mesh.Name = (entity.Name ?? "sphere") + "-mesh";
                mesh.Material = entity.Material;
                phys.Meshes.Add(mesh);
                phys.Colliders.Add(new CadCollider
                {
                    EntityId = entity.Id,
                    Kind = "sphere",
                    Center = (float[])entity.Center.Clone(),
                    Radius = entity.Radius,
                    Body = BodyOf(
                        entity,
                        4f / 3f * MathF.PI * entity.Radius * entity.Radius * entity.Radius,
                        [
                            0.4f * entity.Radius * entity.Radius,
                            0.4f * entity.Radius * entity.Radius,
                            0.4f * entity.Radius * entity.Radius,
                        ]),
                });
                return true;
            }
            case "cylinder" when entity.Center is not null:
            {
                var (mesh, _) = CylinderMeshLocal(entity.Radius, entity.Height, 24);
                mesh.EntityId = entity.Id;
                mesh.Name = (entity.Name ?? "cylinder") + "-mesh";
                mesh.Material = entity.Material;
                phys.Meshes.Add(mesh);
                phys.Colliders.Add(new CadCollider
                {
                    EntityId = entity.Id,
                    Kind = "capsule",
                    A = CadVec.Xyz(entity.Center[0], entity.Center[1] - entity.Height * 0.5f, entity.Center[2]),
                    B = CadVec.Xyz(entity.Center[0], entity.Center[1] + entity.Height * 0.5f, entity.Center[2]),
                    Radius = entity.Radius,
                    Body = BodyOf(entity, MathF.PI * entity.Radius * entity.Radius * entity.Height, inertia: null),
                });
                return true;
            }
            default:
                return false;
        }
    }

    private static void AddMeshCollider(CadPhysDocument phys, CadEntity entity, EditableMesh source)
    {
        var mesh = new CadMesh
        {
            EntityId = entity.Id,
            Name = (entity.Name ?? entity.Kind) + "-mesh",
            Material = entity.Material,
            Space = "world",
            Winding = "ccw",
            Vertices = source.Vertices.Select(CadVec.From).ToList(),
            Indices = [.. source.Indices],
        };
        phys.Meshes.Add(mesh);
        var volume = CadMeshMeasure.Volume(source);
        var he = HalfExtents(source);
        phys.Colliders.Add(new CadCollider
        {
            EntityId = entity.Id,
            Kind = "triangleMesh",
            MeshId = mesh.Id,
            Center = CadVec.From(CadMeshMeasure.Centroid(source)),
            Body = BodyOf(entity, volume, BoxInertia(1f, he)),
        });
    }

    private static EditableMesh? MeshOf(CadEntity entity, CadEvaluationCache cache)
    {
        if (cache.CadMeshes.TryGetValue(entity.Id, out var evaluated) && evaluated.TriangleCount > 0)
            return evaluated;
        return CadEntityTessellator.TryTessellate(entity);
    }

    private static HashSet<Guid> OperandIds(CadDocument document)
    {
        var ids = new HashSet<Guid>();
        foreach (var entity in document.Entities)
        {
            if (!entity.Kind.Equals("boolean", StringComparison.OrdinalIgnoreCase))
                continue;
            if ((entity.TargetId ?? entity.LeftId) is { } left)
                ids.Add(left);
            if ((entity.CutterId ?? entity.RightId) is { } right)
                ids.Add(right);
        }

        return ids;
    }

    private static Vector3 HalfExtents(EditableMesh mesh)
    {
        if (mesh.VertexCount == 0)
            return new Vector3(0.5f, 0.5f, 0.5f);
        var min = mesh.Vertices[0];
        var max = mesh.Vertices[0];
        foreach (var vertex in mesh.Vertices)
        {
            min = Vector3.Min(min, vertex);
            max = Vector3.Max(max, vertex);
        }

        var he = (max - min) * 0.5f;
        return new Vector3(MathF.Max(he.X, 1e-4f), MathF.Max(he.Y, 1e-4f), MathF.Max(he.Z, 1e-4f));
    }

    private static CadColliderBody BodyOf(CadEntity entity, float volumeM3, float[]? inertia)
    {
        var mass = CadMassProperties.MassKg(entity, volumeM3);
        if (mass <= 0f)
            mass = 1f;
        if (inertia is { Length: 3 })
        {
            inertia =
            [
                inertia[0] * mass,
                inertia[1] * mass,
                inertia[2] * mass,
            ];
        }

        return new CadColliderBody
        {
            Mass = mass,
            InertiaDiagonal = inertia ?? [1f, 1f, 1f],
            Kinematic = false,
        };
    }

    private static float[] BoxInertia(float mass, Vector3 he)
    {
        var w = he.X * 2f;
        var h = he.Y * 2f;
        var d = he.Z * 2f;
        return
        [
            mass * (h * h + d * d) / 12f,
            mass * (w * w + d * d) / 12f,
            mass * (w * w + h * h) / 12f,
        ];
    }

    private static (CadMesh Mesh, List<Vector3> Verts, List<int> Inds) BoxMeshLocal(Vector3 he)
    {
        var verts = new List<Vector3>
        {
            new(-he.X, -he.Y, -he.Z), new(he.X, -he.Y, -he.Z), new(he.X, he.Y, -he.Z), new(-he.X, he.Y, -he.Z),
            new(-he.X, -he.Y, he.Z), new(he.X, -he.Y, he.Z), new(he.X, he.Y, he.Z), new(-he.X, he.Y, he.Z),
        };
        var inds = new List<int>
        {
            0, 1, 2, 0, 2, 3,
            4, 6, 5, 4, 7, 6,
            0, 4, 5, 0, 5, 1,
            2, 6, 7, 2, 7, 3,
            0, 3, 7, 0, 7, 4,
            1, 5, 6, 1, 6, 2,
        };
        return (ToMesh(verts, inds), verts, inds);
    }

    private static (CadMesh Mesh, List<Vector3> Verts) SphereMeshLocal(float radius, int rings, int slices)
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
                inds.Add(i1);
                inds.Add(i0 + 1);
                inds.Add(i0 + 1);
                inds.Add(i1);
                inds.Add(i1 + 1);
            }
        }

        return (ToMesh(verts, inds), verts);
    }

    private static (CadMesh Mesh, List<Vector3> Verts) CylinderMeshLocal(float radius, float height, int slices)
    {
        var verts = new List<Vector3>();
        var inds = new List<int>();
        var hy = height * 0.5f;
        for (var i = 0; i <= slices; i++)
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
            inds.Add(i0);
            inds.Add(i0 + 1);
            inds.Add(i0 + 2);
            inds.Add(i0 + 2);
            inds.Add(i0 + 1);
            inds.Add(i0 + 3);
        }

        return (ToMesh(verts, inds), verts);
    }

    private static CadMesh ToMesh(List<Vector3> verts, List<int> inds) =>
        new()
        {
            Vertices = verts.Select(CadVec.From).ToList(),
            Indices = inds,
            Space = "local",
            Winding = "ccw",
        };
}