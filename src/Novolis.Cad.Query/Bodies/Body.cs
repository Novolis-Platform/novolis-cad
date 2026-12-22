using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query.Bodies;

/// <summary>
/// Immutable solid with named faces. Operations return a new body and leave the operands unchanged.
/// Units are meters. +Y is up.
/// </summary>
public sealed class Body
{
    private readonly List<FaceSeed> _faces;

    internal Body(CadDocument document, Guid rootId, IReadOnlyList<FaceSeed>? faces = null)
    {
        Document = document;
        RootId = rootId;
        _faces = faces is null ? BodyFaces.Seed(this) : [.. faces];
    }

    public CadDocument Document { get; }

    public Guid RootId { get; }

    public string? Name => Root.Name;

    internal IReadOnlyList<FaceSeed> FaceTable => _faces;

    public FaceRef Top => NamedOrBounds("top", Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);

    public FaceRef Bottom => NamedOrBounds("bottom", -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);

    public FaceRef Right => NamedOrBounds("right", Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);

    public FaceRef Left => NamedOrBounds("left", -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);

    public FaceRef Back => NamedOrBounds("back", Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);

    public FaceRef Front => NamedOrBounds("front", -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);

    /// <summary>A stored named face. Throws when the name is missing.</summary>
    public FaceRef Face(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var stored = BodyFaces.Find(this, name)
            ?? throw new InvalidOperationException($"Face '{name}' is not on this body.");
        return stored.Bind(this);
    }

    /// <summary>Tangent face at +X on a cylinder, including a cylinder that has been cut or joined.</summary>
    public FaceRef Wall => WallAt(0f);

    /// <summary>
    /// Tangent face on a +Y cylinder. <paramref name="degrees"/> is 0 at +X and increases toward +Z.
    /// </summary>
    public FaceRef WallAt(float degrees)
    {
        var cylinder = FindCylinder()
            ?? throw new InvalidOperationException("Face 'wall' exists on a cylinder.");
        var center = CadVec.To(cylinder.Center);
        var radians = degrees * (MathF.PI / 180f);
        var normal = new Vector3(MathF.Cos(radians), 0f, MathF.Sin(radians));
        var right = new Vector3(normal.Z, 0f, -normal.X);
        var origin = center + normal * cylinder.Radius;
        return new FaceRef(
            this,
            "wall",
            origin,
            right,
            Vector3.UnitY,
            normal,
            cylinder.Radius * 2f,
            cylinder.Height,
            rectangular: false);
    }

    /// <summary>Tangent face at +Y on a sphere, including a sphere that has been cut or joined.</summary>
    public FaceRef Surface
    {
        get
        {
            var sphere = FindSphere();
            if (sphere is not null)
            {
                var center = CadVec.To(sphere.Center);
                var origin = center + new Vector3(0f, sphere.Radius, 0f);
                BodySurface.RequireHit(this, "surface", origin, Vector3.UnitY);
                return new FaceRef(
                    this,
                    "surface",
                    origin,
                    Vector3.UnitX,
                    -Vector3.UnitZ,
                    Vector3.UnitY,
                    0f,
                    0f,
                    rectangular: false);
            }

            var stored = BodyFaces.Find(this, "surface")
                ?? throw new InvalidOperationException("Face 'surface' exists on a sphere or cone.");
            BodySurface.RequireHit(this, "surface", stored.Origin, stored.Normal);
            return stored.Bind(this);
        }
    }

    internal CadEntity Root =>
        Document.Entities.FirstOrDefault(e => e.Id == RootId)
        ?? throw new InvalidOperationException($"Body root {RootId} is missing.");

    /// <summary>Axis-aligned bounds of this solid.</summary>
    public CadQueryBounds Bounds
    {
        get
        {
            if (!CadSolidBounds.TryGet(Document, Root, out var min, out var max))
                throw new InvalidOperationException($"Solid '{Name}' has no bounds.");
            return new CadQueryBounds(min, max);
        }
    }

    /// <summary>Mesh volume in cubic meters.</summary>
    public float Volume
    {
        get
        {
            var mesh = CadStlWriter.Collect(Document, RootId);
            double volume = 0;
            for (var i = 0; i < mesh.Indices.Count; i += 3)
            {
                var a = mesh.Vertices[mesh.Indices[i]];
                var b = mesh.Vertices[mesh.Indices[i + 1]];
                var c = mesh.Vertices[mesh.Indices[i + 2]];
                volume += Vector3.Dot(a, Vector3.Cross(b, c));
            }

            return (float)System.Math.Abs(volume / 6.0);
        }
    }

    /// <summary>Open a named root solid from an existing document. Faces reseed from the current bounds.</summary>
    public static Body Open(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var root = CadSession.RequireRoot(document, name);
        return new Body(document, root.Id);
    }

    /// <summary>Box centered at the origin. <paramref name="width"/> is X, <paramref name="depth"/> is Z, <paramref name="height"/> is Y.</summary>
    public static Body Box(float width, float depth, float height, string? name = null, float[]? color = null)
    {
        if (width <= 0f || depth <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Box extents must be positive.");
        return BodyCompiler.Single(new CadEntity
        {
            Name = name ?? "Box",
            Kind = CadKinds.ToSchema(CadEntityKind.Box),
            Center = CadVec.From(Vector3.Zero),
            HalfExtents = [width * 0.5f, height * 0.5f, depth * 0.5f],
            Color = color,
        });
    }

    /// <summary>Cylinder centered at the origin, axis along +Y. <paramref name="diameter"/> is the full diameter.</summary>
    public static Body Cylinder(float diameter, float height, string? name = null, float[]? color = null)
    {
        if (diameter <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Cylinder diameter and height must be positive.");
        return BodyCompiler.Single(new CadEntity
        {
            Name = name ?? "Cylinder",
            Kind = CadKinds.ToSchema(CadEntityKind.Cylinder),
            Center = CadVec.From(Vector3.Zero),
            Radius = diameter * 0.5f,
            Height = height,
            Color = color,
        });
    }

    /// <summary>Sphere centered at the origin. <paramref name="diameter"/> is the full diameter.</summary>
    public static Body Sphere(float diameter, string? name = null, float[]? color = null)
    {
        if (diameter <= 0f)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Sphere diameter must be positive.");
        return BodyCompiler.Single(new CadEntity
        {
            Name = name ?? "Sphere",
            Kind = CadKinds.ToSchema(CadEntityKind.Sphere),
            Center = CadVec.From(Vector3.Zero),
            Radius = diameter * 0.5f,
            Color = color,
        });
    }

    /// <summary>Cone centered at the origin, apex toward +Y. <paramref name="diameter"/> is the base diameter.</summary>
    public static Body Cone(float diameter, float height, string? name = null, float[]? color = null)
    {
        if (diameter <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Cone diameter and height must be positive.");
        return BodyCompiler.Single(new CadEntity
        {
            Name = name ?? "Cone",
            Kind = CadKinds.ToSchema(CadEntityKind.Cone),
            Center = CadVec.From(Vector3.Zero),
            Radius = diameter * 0.5f,
            Height = height,
            Color = color,
        });
    }

    /// <summary>Wedge centered at the origin. The ridge runs along X at −Z. <paramref name="width"/> is X, <paramref name="depth"/> is Z, <paramref name="height"/> is Y.</summary>
    public static Body Wedge(float width, float depth, float height, string? name = null, float[]? color = null)
    {
        if (width <= 0f || depth <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Wedge extents must be positive.");
        return BodyCompiler.Single(new CadEntity
        {
            Name = name ?? "Wedge",
            Kind = CadKinds.ToSchema(CadEntityKind.Wedge),
            Center = CadVec.From(Vector3.Zero),
            HalfExtents = [width * 0.5f, height * 0.5f, depth * 0.5f],
            Color = color,
        });
    }

    /// <summary>Tube centered at the origin, axis along +Y. A coaxial cylinder is subtracted from the outer cylinder.</summary>
    public static Body Tube(float outerDiameter, float innerDiameter, float height, string? name = null, float[]? color = null)
    {
        if (outerDiameter <= 0f || innerDiameter <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(outerDiameter), "Tube diameters and height must be positive.");
        if (innerDiameter >= outerDiameter)
            throw new ArgumentOutOfRangeException(nameof(innerDiameter), "Tube inner diameter must be smaller than the outer diameter.");
        var outer = Cylinder(outerDiameter, height, name ?? "Tube", color);
        var inner = Cylinder(innerDiameter, height + 4e-4f, (name ?? "Tube") + "Hole");
        return outer - inner;
    }

    /// <summary>Rectangular pyramid centered at the origin, apex toward +Y.</summary>
    public static Body Pyramid(float width, float depth, float height, string? name = null, float[]? color = null)
    {
        if (width <= 0f || depth <= 0f || height <= 0f)
            throw new ArgumentOutOfRangeException(nameof(width), "Pyramid extents must be positive.");
        return BodyCompiler.Pyramid(width, depth, height, name ?? "Pyramid", color);
    }

    /// <summary>Sit <paramref name="part"/> on the face so its near side touches <paramref name="at"/>, or the face center.</summary>
    public static Body Place(Body part, FaceRef on, FacePoint? at = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(on);
        var point = at ?? on.Center;
        BodySurface.RequireHit(on.Owner, on.Name, point.World, on.Normal);
        return BodyCompiler.Sit(part, point.World, on.Normal);
    }

    /// <summary>
    /// Union bodies that touch or intersect. A gap larger than 0.2 mm throws.
    /// <c>+</c> stays a plain union and does not require contact.
    /// </summary>
    public static Body Weld(params Body[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Length == 0)
            throw new ArgumentException("Weld needs at least one body.", nameof(parts));
        if (parts.Length == 1)
            return parts[0];

        RequireConnected(parts);
        var fused = parts[0];
        for (var i = 1; i < parts.Length; i++)
            fused += parts[i];
        return fused;
    }

    public Body Move(float x, float y, float z) => BodyCompiler.TranslateCopy(this, new Vector3(x, y, z));

    /// <summary>Turn the solid around its bounds center. A turn that leaves an analytic solid off axis bakes a mesh.</summary>
    public Body Rotate(Vector3 axis, float degrees) => BodyCompiler.Rotate(this, axis, degrees);

    /// <summary>Mirror across a coordinate plane. The default is YZ, which flips X.</summary>
    public Body Mirror(CadPlane plane = CadPlane.Yz)
    {
        var normal = plane switch
        {
            CadPlane.Yz => Vector3.UnitX,
            CadPlane.Xz => Vector3.UnitY,
            CadPlane.Yx => Vector3.UnitZ,
            _ => throw new ArgumentOutOfRangeException(nameof(plane), plane, null),
        };
        return BodyCompiler.Mirror(this, new Plane(normal, 0f));
    }

    public static Body operator +(Body left, Body right) => BodyCompiler.Combine(left, right, CadBooleanOp.Union);

    public static Body operator -(Body left, Body right) => BodyCompiler.Combine(left, right, CadBooleanOp.Subtract);

    public static Body operator &(Body left, Body right) => BodyCompiler.Combine(left, right, CadBooleanOp.Intersect);

    public void Save(string path) => CadQuery.Save(Document, path);

    public void ExportStl(string path) => CadStlWriter.Write(Document, path, RootId);

    public void ExportObj(string path) => CadObjWriter.Write(Document, path, RootId);

    public void ExportStep(string path) => CadStepWriter.Write(Document, path, RootId);

    public void ExportPng(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WritePng(Document, path, CadPreview.Resolve(camera), RootId);

    public void ExportSvg(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WriteSvg(Document, path, CadPreview.Resolve(camera), RootId);

    public void Snapshot(string path) => CadPreview.WriteContactSheet(Document, path, RootId);

    internal Body ReplaceFaces(IReadOnlyList<FaceSeed> faces) => new(Document, RootId, faces);

    private CadEntity? FindCylinder()
    {
        foreach (var node in CadSolidGraph.RequireOrder(Document, RootId))
        {
            if (CadKinds.Is(node.Entity, CadEntityKind.Cylinder) && node.Entity.Center is not null)
                return node.Entity;
        }

        return null;
    }

    private CadEntity? FindSphere()
    {
        foreach (var node in CadSolidGraph.RequireOrder(Document, RootId))
        {
            if (CadKinds.Is(node.Entity, CadEntityKind.Sphere) && node.Entity.Center is not null)
                return node.Entity;
        }

        return null;
    }

    private FaceRef NamedOrBounds(string name, Vector3 normal, Vector3 right, Vector3 up)
    {
        var stored = BodyFaces.Find(this, name);
        if (stored is not null && BodySurface.HitsPlane(this, stored.Origin, stored.Normal))
            return stored.Bind(this);
        return AxisFace(name, normal, right, up);
    }

    private FaceRef AxisFace(string name, Vector3 normal, Vector3 right, Vector3 up)
    {
        if (!CadSolidBounds.TryGet(Document, Root, out var min, out var max))
            throw new InvalidOperationException($"Solid '{Name}' has no bounds for face '{name}'.");
        var size = max - min;
        var center = (min + max) * 0.5f;
        var origin = center + normal * (Vector3.Dot(size, Vector3.Abs(normal)) * 0.5f);
        var width = Vector3.Dot(size, Vector3.Abs(right));
        var height = Vector3.Dot(size, Vector3.Abs(up));
        return new FaceRef(this, name, origin, right, up, normal, width, height, rectangular: true);
    }

    private static void RequireConnected(Body[] parts)
    {
        const float gap = 0.0002f;
        var n = parts.Length;
        var seen = new bool[n];
        var queue = new Queue<int>();
        seen[0] = true;
        queue.Enqueue(0);
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            for (var j = 0; j < n; j++)
            {
                if (seen[j] || !Touches(parts[i], parts[j], gap))
                    continue;
                seen[j] = true;
                queue.Enqueue(j);
            }
        }

        for (var i = 0; i < n; i++)
        {
            if (seen[i])
                continue;
            var isolated = true;
            for (var j = 0; j < n; j++)
            {
                if (i != j && Touches(parts[i], parts[j], gap))
                {
                    isolated = false;
                    break;
                }
            }

            var name = parts[i].Name ?? $"part{i}";
            throw new InvalidOperationException(isolated
                ? $"Weld body '{name}' touches none of the others."
                : $"Weld selection is not one connected group; '{name}' is separate.");
        }
    }

    private static bool Touches(Body left, Body right, float gap)
    {
        var a = left.Bounds;
        var b = right.Bounds;
        return a.Min.X <= b.Max.X + gap && b.Min.X <= a.Max.X + gap
            && a.Min.Y <= b.Max.Y + gap && b.Min.Y <= a.Max.Y + gap
            && a.Min.Z <= b.Max.Z + gap && b.Min.Z <= a.Max.Z + gap;
    }
}
