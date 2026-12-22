using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query.Bodies;

internal static class BodyCompiler
{
    private const float Embed = 1e-4f;

    public static Body Single(CadEntity entity)
    {
        var document = NewDocument(entity.Name ?? "Untitled");
        entity.LayerId = CadVec.EnsureDefaultLayer(document);
        document.Entities.Add(entity);
        return new Body(document, entity.Id);
    }

    public static Body Combine(Body left, Body right, CadBooleanOp operation)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var document = NewDocument(left.Name ?? "Body");
        var leftId = Import(document, left);
        var rightId = Import(document, right);
        var entity = new CadEntity
        {
            Name = NextName(document, operation.ToString()),
            Kind = CadKinds.ToSchema(CadEntityKind.Boolean),
            Operation = CadKinds.ToSchema(operation),
            Mode = "solid",
            LeftId = leftId,
            RightId = rightId,
            TargetId = leftId,
            CutterId = rightId,
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        entity.Color = left.Root.Color;
        document.Entities.Add(entity);
        return new Body(document, entity.Id);
    }

    public static Body Sit(Body part, Vector3 target, Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!CadSolidBounds.TryGet(part.Document, part.Root, out var min, out var max))
            throw new InvalidOperationException($"Solid '{part.Name}' has no bounds for Place.");
        var axis = Vector3.Normalize(normal);
        var center = (min + max) * 0.5f;
        var half = Vector3.Dot(max - min, Vector3.Abs(axis)) * 0.5f;
        var contact = center - axis * half;
        return TranslateCopy(part, target - contact);
    }

    public static Body TranslateCopy(Body body, Vector3 delta)
    {
        ArgumentNullException.ThrowIfNull(body);
        var document = NewDocument(body.Name ?? "Body");
        var rootId = Import(document, body);
        foreach (var entity in document.Entities)
            Translate(entity, delta.X, delta.Y, delta.Z);
        return new Body(document, rootId);
    }

    public static Body Mirror(Body body, Plane plane)
    {
        ArgumentNullException.ThrowIfNull(body);
        var mesh = CadStlWriter.Collect(body.Document, body.RootId).Mirror(plane);
        var entity = new CadEntity
        {
            Name = body.Name ?? "Mirror",
            Kind = CadKinds.ToSchema(CadEntityKind.Mesh),
            Color = body.Root.Color,
            MeshVertices = mesh.Vertices.Select(v => CadVec.From(v)).ToList(),
            MeshIndices = mesh.Indices.ToList(),
        };
        return Single(entity);
    }

    public static Body InwardCylinder(string name, Vector3 origin, Vector3 normal, float radius, float depth)
    {
        var length = depth + 2e-4f;
        var center = ThroughCenter(origin, normal, length);
        // ThroughCenter starts 2e-4 outside. Shift inward so the cut ends at the requested depth.
        var axis = Vector3.Normalize(normal);
        center -= axis * 1e-4f;
        return Single(AxisCylinder(name, center, axis, radius, length));
    }

    public static float ThroughLength(Body body, Vector3 normal)
    {
        if (!CadSolidBounds.TryGet(body.Document, body.Root, out var min, out var max))
            throw new InvalidOperationException($"Solid '{body.Name}' has no bounds for a through cut.");
        var axis = Vector3.Normalize(normal);
        var size = max - min;
        var span = MathF.Abs(axis.X) * size.X + MathF.Abs(axis.Y) * size.Y + MathF.Abs(axis.Z) * size.Z;
        return MathF.Max(span, 1e-4f) + 4e-4f;
    }

    public static Vector3 ThroughCenter(Vector3 origin, Vector3 normal, float length)
    {
        var axis = Vector3.Normalize(normal);
        return origin + axis * 2e-4f - axis * (length * 0.5f);
    }

    public static Vector3 OutwardCenter(Vector3 origin, Vector3 normal, float amount, out float length)
    {
        var axis = Vector3.Normalize(normal);
        length = amount + Embed;
        return origin + axis * (amount * 0.5f) - axis * (Embed * 0.5f);
    }

    public static CadEntity AxisBox(
        string name,
        Vector3 center,
        Vector3 right,
        Vector3 up,
        Vector3 normal,
        float width,
        float depth,
        float height)
    {
        var half = Vector3.Abs(right) * (width * 0.5f)
                   + Vector3.Abs(up) * (depth * 0.5f)
                   + Vector3.Abs(normal) * (height * 0.5f);
        if (IsAxis(right) && IsAxis(up) && IsAxis(normal))
        {
            return new CadEntity
            {
                Name = name,
                Kind = CadKinds.ToSchema(CadEntityKind.Box),
                Center = CadVec.From(center),
                HalfExtents = [half.X, half.Y, half.Z],
            };
        }

        var origin = center - Vector3.Normalize(normal) * (height * 0.5f);
        return CadOrientedSolids.BoxFromRect(name, origin, right, up, normal, width, depth, height);
    }

    public static CadEntity AxisCylinder(string name, Vector3 center, Vector3 axis, float radius, float height) =>
        CadOrientedSolids.Cylinder(name, center, axis, radius, height);

    private static Guid Import(CadDocument document, Body body)
    {
        var order = CadSolidGraph.RequireOrder(body.Document, body.RootId);
        var ids = order.ToDictionary(node => node.Entity.Id, _ => Guid.NewGuid());
        var staged = new List<CadEntity>(order.Count);
        foreach (var (source, left, right) in order)
        {
            if (source is { SourceId: not null } or { InputId: not null } or { PrototypeId: not null }
                or { ShapeId: not null } or { MemberIds.Count: > 0 } or { Hooks.Count: > 0 }
                or { FloorShapeId: not null } or { CeilingShapeId: not null } or { HostWallId: not null }
                || (source.ParentId is { } parent && !ids.ContainsKey(parent)))
                throw new InvalidOperationException($"Solid {source.Id} has external dependencies.");

            var bytes = JsonSerializer.SerializeToUtf8Bytes(source, CadJson.Options);
            var clone = JsonSerializer.Deserialize<CadEntity>(bytes, CadJson.Options)
                        ?? throw new InvalidOperationException($"Failed to clone solid {source.Id}.");
            clone.Id = ids[source.Id];
            clone.LayerId = null;
            clone.ParentId = source.ParentId is { } parentId ? ids[parentId] : null;
            clone.LeftId = clone.TargetId = left is { } a ? ids[a] : null;
            clone.RightId = clone.CutterId = right is { } b ? ids[b] : null;
            if (clone.Name is { } name)
                clone.Name = NextName(document, name, staged);
            staged.Add(clone);
        }

        var layer = CadVec.EnsureDefaultLayer(document);
        foreach (var clone in staged)
        {
            clone.LayerId = layer;
            document.Entities.Add(clone);
        }

        return ids[body.RootId];
    }

    private static void Translate(CadEntity entity, float x, float y, float z)
    {
        CadVec.TranslateEntity(entity, x, y, z);
        if (CadKinds.Is(entity, CadEntityKind.Mesh))
            CadVec.TranslateAll(entity.MeshVertices, x, y, z);
    }

    private static CadDocument NewDocument(string name)
    {
        var document = new CadDocument
        {
            Name = name,
            CreatedAt = DateTime.UtcNow.ToString("O"),
            Generator = new CadGenerator { Name = "Novolis.Cad.Query", Version = "2027.0.0" },
        };
        CadVec.EnsureDefaultLayer(document);
        return document;
    }

    private static string NextName(CadDocument document, string name, List<CadEntity>? staged = null)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in document.Entities)
            if (entity.Name is { } existing)
                used.Add(existing);
        if (staged is not null)
        {
            foreach (var entity in staged)
                if (entity.Name is { } existing)
                    used.Add(existing);
        }

        if (used.Add(name))
            return name;
        var suffix = 2;
        while (!used.Add($"{name}_{suffix}"))
            suffix++;
        return $"{name}_{suffix}";
    }

    private static bool IsAxis(Vector3 axis)
    {
        var a = Vector3.Abs(axis);
        return a.X > 0.99f || a.Y > 0.99f || a.Z > 0.99f;
    }
}
