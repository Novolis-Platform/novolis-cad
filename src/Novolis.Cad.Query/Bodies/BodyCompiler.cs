using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Math.Geometry;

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
        var result = new Body(document, entity.Id, []);
        return result.ReplaceFaces(BodyFaces.Merge(result, left, right));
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
        if (NeedsBake(body))
        {
            var mesh = CadStlWriter.Collect(body.Document, body.RootId).Clone();
            mesh.Transform(Matrix4x4.CreateTranslation(delta));
            var baked = Single(MeshEntity(body.Name ?? "Move", mesh, body.Root.Color));
            return baked.ReplaceFaces(body.FaceTable.Select(face => face.Moved(delta)).ToList());
        }

        var document = NewDocument(body.Name ?? "Body");
        var rootId = Import(document, body);
        foreach (var entity in document.Entities)
            Translate(entity, delta.X, delta.Y, delta.Z);
        return new Body(document, rootId, body.FaceTable.Select(face => face.Moved(delta)).ToList());
    }

    private static bool NeedsBake(Body body) =>
        body.Document.Entities.Any(entity =>
            CadKinds.Is(entity, CadEntityKind.Boolean)
            || CadKinds.Is(entity, CadEntityKind.Mesh)
            || CadKinds.Is(entity, CadEntityKind.Hole)
            || CadKinds.Is(entity, CadEntityKind.Fillet)
            || CadKinds.Is(entity, CadEntityKind.Chamfer)
            || CadKinds.Is(entity, CadEntityKind.Extrude)
            || CadKinds.Is(entity, CadEntityKind.Revolve));

    public static Body Mirror(Body body, Plane plane)
    {
        ArgumentNullException.ThrowIfNull(body);
        var mesh = CadStlWriter.Collect(body.Document, body.RootId).Mirror(plane);
        var baked = Single(MeshEntity(body.Name ?? "Mirror", mesh, body.Root.Color));
        return baked.ReplaceFaces(body.FaceTable.Select(face => face.Mirrored(plane)).ToList());
    }

    public static Body Rotate(Body body, Vector3 axis, float degrees)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (axis.LengthSquared() < 1e-12f)
            throw new ArgumentOutOfRangeException(nameof(axis), "Rotate axis must be non-zero.");
        var pivot = body.Bounds.Center;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), degrees * (MathF.PI / 180f));
        var mesh = CadStlWriter.Collect(body.Document, body.RootId).Clone();
        var matrix = Matrix4x4.CreateTranslation(-pivot)
                     * Matrix4x4.CreateFromQuaternion(rotation)
                     * Matrix4x4.CreateTranslation(pivot);
        mesh.Transform(matrix);
        var baked = Single(MeshEntity(body.Name ?? "Rotate", mesh, body.Root.Color));
        return baked.ReplaceFaces(body.FaceTable.Select(face => face.Rotated(pivot, rotation)).ToList());
    }

    public static Body Pyramid(float width, float depth, float height, string name, float[]? color)
    {
        var hw = width * 0.5f;
        var hd = depth * 0.5f;
        var hy = height * 0.5f;
        Vector3[] verts =
        [
            new(-hw, -hy, -hd),
            new(hw, -hy, -hd),
            new(hw, -hy, hd),
            new(-hw, -hy, hd),
            new(0f, hy, 0f),
        ];
        int[] inds =
        [
            0, 2, 1, 0, 3, 2,
            0, 1, 4,
            1, 2, 4,
            2, 3, 4,
            3, 0, 4,
        ];
        var body = Single(MeshEntity(name, new EditableMesh(verts, inds), color));
        return body.ReplaceFaces(PyramidFaces(verts));
    }

    public static Body Prism(
        string name,
        FacePoint at,
        IReadOnlyList<Vector2> profile,
        float length,
        bool through,
        float[]? color = null)
    {
        var axis = Vector3.Normalize(at.Normal);
        var start = through ? at.World + axis * 2e-4f : at.World - axis * Embed;
        var end = through ? start - axis * length : at.World + axis * length;
        var ring = profile.Count;
        var verts = new List<Vector3>(ring * 2);
        foreach (var p in profile)
            verts.Add(start + at.Right * p.X + at.Up * p.Y);
        foreach (var p in profile)
            verts.Add(end + at.Right * p.X + at.Up * p.Y);

        var inds = new List<int>();
        for (var i = 1; i < ring - 1; i++)
        {
            inds.Add(0);
            inds.Add(i + 1);
            inds.Add(i);
            inds.Add(ring);
            inds.Add(ring + i);
            inds.Add(ring + i + 1);
        }

        for (var i = 0; i < ring; i++)
        {
            var j = (i + 1) % ring;
            inds.Add(i);
            inds.Add(j);
            inds.Add(ring + j);
            inds.Add(i);
            inds.Add(ring + j);
            inds.Add(ring + i);
        }

        var body = Single(MeshEntity(name, new EditableMesh(verts, inds), color));
        var width = profile.Max(p => p.X) - profile.Min(p => p.X);
        var height = profile.Max(p => p.Y) - profile.Min(p => p.Y);
        var faces = body.FaceTable.ToList();
        faces.AddRange(BodyFaces.ExtrudeCaps(at, through ? length : length, width, height, rectangular: false));
        return body.ReplaceFaces(faces);
    }

    public static Body WithExtrudeCaps(Body body, FacePoint at, float amount, float width, float height, bool rectangular)
    {
        var faces = body.FaceTable.ToList();
        faces.AddRange(BodyFaces.ExtrudeCaps(at, amount, width, height, rectangular));
        return body.ReplaceFaces(faces);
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
            // A shell's SourceId is an alias for its host, which is already in
            // this graph. Other SourceIds may reference unsupported profiles.
            var shellSource = CadFeatureKinds.Normalize(source.Kind) == CadFeatureKinds.Shell
                && source.SourceId is { } sourceId && sourceId == left;
            if ((source.SourceId is not null && !shellSource)
                || source is { InputId: not null } or { PrototypeId: not null }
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
            if (shellSource)
                clone.SourceId = ids[source.SourceId!.Value];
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
        if (entity.SolidKernel == null && CadKinds.Is(entity, CadEntityKind.Mesh))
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

    private static CadEntity MeshEntity(string name, EditableMesh mesh, float[]? color) => new()
    {
        Name = name,
        Kind = CadKinds.ToSchema(CadEntityKind.Mesh),
        Color = color,
        MeshVertices = mesh.Vertices.Select(v => CadVec.From(v)).ToList(),
        MeshIndices = mesh.Indices.ToList(),
    };

    private static List<FaceSeed> PyramidFaces(Vector3[] verts)
    {
        var bottom = (verts[0] + verts[1] + verts[2] + verts[3]) * 0.25f;
        var faces = new List<FaceSeed>
        {
            new("bottom", bottom, Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY, verts[1].X - verts[0].X, verts[3].Z - verts[0].Z, true),
        };
        AddSide(faces, "front", verts[0], verts[1], verts[4]);
        AddSide(faces, "right", verts[1], verts[2], verts[4]);
        AddSide(faces, "back", verts[2], verts[3], verts[4]);
        AddSide(faces, "left", verts[3], verts[0], verts[4]);
        return faces;
    }

    private static void AddSide(List<FaceSeed> faces, string name, Vector3 a, Vector3 b, Vector3 apex)
    {
        var origin = (a + b + apex) / 3f;
        var normal = Vector3.Normalize(Vector3.Cross(b - a, apex - a));
        var right = Vector3.Normalize(b - a);
        var up = Vector3.Normalize(Vector3.Cross(normal, right));
        faces.Add(new FaceSeed(name, origin, right, up, normal, Vector3.Distance(a, b), Vector3.Distance((a + b) * 0.5f, apex), false));
    }
}
