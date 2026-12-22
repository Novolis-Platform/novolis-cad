using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query.Bodies;

/// <summary>
/// Immutable solid with named faces. Operations return a new body and leave the operands unchanged.
/// Units are meters. +Y is up.
/// </summary>
public sealed class Body
{
    internal Body(CadDocument document, Guid rootId)
    {
        Document = document;
        RootId = rootId;
    }

    public CadDocument Document { get; }

    public Guid RootId { get; }

    public string? Name => Root.Name;

    public FaceRef Top => AxisFace("top", Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);

    public FaceRef Bottom => AxisFace("bottom", -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);

    public FaceRef Right => AxisFace("right", Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);

    public FaceRef Left => AxisFace("left", -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);

    public FaceRef Back => AxisFace("back", Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);

    public FaceRef Front => AxisFace("front", -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);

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

    /// <summary>Tangent face at +Y on a sphere.</summary>
    public FaceRef Surface
    {
        get
        {
            var root = Root;
            if (!CadKinds.Is(root, CadEntityKind.Sphere) || root.Center is null)
                throw new InvalidOperationException("Face 'surface' exists on a sphere.");
            var center = CadVec.To(root.Center);
            var origin = center + new Vector3(0f, root.Radius, 0f);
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

    /// <summary>Sit <paramref name="part"/> on the face so its near side touches <paramref name="at"/>, or the face center.</summary>
    public static Body Place(Body part, FaceRef on, FacePoint? at = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(on);
        var point = at ?? on.Center;
        BodySurface.RequireHit(on.Owner, on.Name, point.World, on.Normal);
        return BodyCompiler.Sit(part, point.World, on.Normal);
    }

    public Body Move(float x, float y, float z) => BodyCompiler.TranslateCopy(this, new Vector3(x, y, z));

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

    public void ExportPng(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WritePng(Document, path, CadPreview.Resolve(camera), RootId);

    public void ExportSvg(string path, Func<CadView, CadView>? camera = null) =>
        CadPreview.WriteSvg(Document, path, CadPreview.Resolve(camera), RootId);

    public void Snapshot(string path) => CadPreview.WriteContactSheet(Document, path, RootId);

    private CadEntity? FindCylinder()
    {
        foreach (var node in CadSolidGraph.RequireOrder(Document, RootId))
        {
            if (CadKinds.Is(node.Entity, CadEntityKind.Cylinder) && node.Entity.Center is not null)
                return node.Entity;
        }

        return null;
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
}
