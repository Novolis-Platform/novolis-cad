using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Fluent workplane that appends analytic solids to a <see cref="CadModel"/>.</summary>
public sealed class Workplane
{
    private readonly CadModel _model;
    private CadWorkplaneFrame _frame;

    internal Workplane(CadModel model, CadWorkplaneFrame frame)
    {
        _model = model;
        _frame = frame;
    }

    public CadModel Model => _model;

    public CadDocument Document => _model.Document;

    public Vector3 Origin => _frame.Origin;

    public Vector3 Normal => _frame.Normal;

    public Workplane Box(float x, float y, float z)
    {
        if (x <= 0 || y <= 0 || z <= 0)
            throw new ArgumentOutOfRangeException(nameof(x), "Box extents must be positive.");
        var entity = _model.Add(new CadEntity
        {
            Name = _model.NextName("Box"),
            Kind = CadKinds.ToSchema(CadEntityKind.Box),
            Center = CadVec.From(_frame.Origin),
            HalfExtents = [x * 0.5f, y * 0.5f, z * 0.5f],
        });
        _model.CurrentSolidId = entity.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Cylinder(float radius, float height)
    {
        if (radius <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "Cylinder radius and height must be positive.");
        var entity = _model.Add(CadOrientedSolids.Cylinder(
            _model.NextName("Cylinder"),
            _frame.Origin,
            _frame.Normal,
            radius,
            height));
        _model.CurrentSolidId = entity.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Sphere(float radius)
    {
        if (radius <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "Sphere radius must be positive.");
        var entity = _model.Add(new CadEntity
        {
            Name = _model.NextName("Sphere"),
            Kind = CadKinds.ToSchema(CadEntityKind.Sphere),
            Center = CadVec.From(_frame.Origin),
            Radius = radius,
        });
        _model.CurrentSolidId = entity.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Mannequin(
        string? name = null,
        CadMannequinPose pose = CadMannequinPose.Stand,
        float height = CadMannequin.DefaultHeightMeters)
    {
        CadMannequinAuthoring.Add(
            _model.Document,
            name ?? _model.NextName("Mannequin"),
            pose,
            height,
            _frame.Origin);
        return this;
    }

    public Workplane Rect(float w, float d)
    {
        if (w <= 0 || d <= 0)
            throw new ArgumentOutOfRangeException(nameof(w), "Rect size must be positive.");
        var hx = w * 0.5f;
        var hz = d * 0.5f;
        var o = _frame.Origin;
        _model.PendingProfile = _model.Add(new CadEntity
        {
            Name = _model.NextName("Rect"),
            Kind = CadKinds.ToSchema(CadEntityKind.Rect),
            A = CadVec.From(o + _frame.U * -hx + _frame.V * -hz),
            B = CadVec.From(o + _frame.U * hx + _frame.V * hz),
            Center = CadVec.From(o),
        });
        return this;
    }

    public Workplane Circle(float radius)
    {
        if (radius <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "Circle radius must be positive.");
        _model.PendingProfile = _model.Add(new CadEntity
        {
            Name = _model.NextName("Circle"),
            Kind = CadKinds.ToSchema(CadEntityKind.Circle),
            Center = CadVec.From(_frame.Origin),
            Radius = radius,
        });
        return this;
    }

    public Workplane Extrude(float height)
    {
        if (height <= 0)
            throw new ArgumentOutOfRangeException(nameof(height), "Extrude height must be positive.");
        var profile = _model.PendingProfile
                      ?? throw new InvalidOperationException("Extrude needs a Rect or Circle on this workplane.");
        CadEntity solid;
        if (CadKinds.Is(profile, CadEntityKind.Circle))
        {
            var center = CadVec.To(profile.Center) + Vector3.Normalize(_frame.Normal) * (height * 0.5f);
            solid = _model.Add(CadOrientedSolids.Cylinder(
                _model.NextName("Cylinder"),
                center,
                _frame.Normal,
                profile.Radius,
                height));
        }
        else if (IsYNormal())
        {
            var a = CadVec.To(profile.A);
            var b = CadVec.To(profile.B);
            var min = Vector3.Min(a, b);
            var max = Vector3.Max(a, b);
            var sizeX = MathF.Max(max.X - min.X, 1e-6f);
            var sizeZ = MathF.Max(max.Z - min.Z, 1e-6f);
            var center = new Vector3((min.X + max.X) * 0.5f, _frame.Origin.Y + height * 0.5f, (min.Z + max.Z) * 0.5f);
            solid = _model.Add(new CadEntity
            {
                Name = _model.NextName("Box"),
                Kind = CadKinds.ToSchema(CadEntityKind.Box),
                Center = CadVec.From(center),
                HalfExtents = [sizeX * 0.5f, height * 0.5f, sizeZ * 0.5f],
            });
        }
        else
        {
            var a = CadVec.To(profile.A);
            var b = CadVec.To(profile.B);
            var width = MathF.Max((b - a).Length() > 0 ? MathF.Abs(Vector3.Dot(b - a, _frame.U)) : 0f, 1e-6f);
            var depth = MathF.Max(MathF.Abs(Vector3.Dot(b - a, _frame.V)), 1e-6f);
            solid = _model.Add(CadOrientedSolids.BoxFromRect(
                _model.NextName("Box"),
                _frame.Origin,
                _frame.U,
                _frame.V,
                _frame.Normal,
                width,
                depth,
                height));
        }

        _model.CurrentSolidId = solid.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Hole(float diameter, float? depth = null)
    {
        if (diameter <= 0)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Hole diameter must be positive.");
        var target = _model.RequireSolid();
        if (!CadSolidBounds.TryGet(_model.Document, target, out var min, out var max))
            throw new InvalidOperationException("Current solid has no bounds for Hole.");
        var axis = Vector3.Normalize(_frame.Normal);
        var span = MathF.Abs(axis.X) * (max.X - min.X)
                   + MathF.Abs(axis.Y) * (max.Y - min.Y)
                   + MathF.Abs(axis.Z) * (max.Z - min.Z);
        var cut = (depth ?? MathF.Max(span, 1e-4f)) + 4e-4f;
        var center = _frame.Origin + axis * 2e-4f - axis * (cut * 0.5f);
        var cutter = _model.Add(CadOrientedSolids.Cylinder(
            _model.NextName("Hole"),
            center,
            axis,
            diameter * 0.5f,
            cut));
        return Boolean(CadBooleanOp.Subtract, target.Id, cutter.Id);
    }

    public Workplane Cut(Workplane other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var target = _model.RequireSolid();
        var cutterId = ImportSolid(other);
        return Boolean(CadBooleanOp.Subtract, target.Id, cutterId);
    }

    public Workplane Union(Workplane other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var target = _model.RequireSolid();
        var addId = ImportSolid(other);
        return Boolean(CadBooleanOp.Union, target.Id, addId);
    }

    public Workplane Translate(float x, float y, float z)
    {
        var order = CadSolidGraph.RequireOrder(Document, _model.RequireSolid().Id);
        foreach (var node in order)
            TranslateSolid(node.Entity, x, y, z);
        // CadModelEvaluator's document stamp includes ModifiedAt, not vertex coordinates.
        var now = DateTime.UtcNow;
        var stamp = now.ToString("O");
        Document.ModifiedAt = Document.ModifiedAt == stamp ? now.AddTicks(1).ToString("O") : stamp;
        _frame = _frame.WithOrigin(_frame.Origin + new Vector3(x, y, z));
        return this;
    }

    /// <summary>Choose an axis-aligned bounding plane. Its center may be outside the solid.</summary>
    public FaceSelector Faces(CadFace face)
    {
        var solid = _model.RequireSolid();
        if (!CadSolidBounds.TryGet(_model.Document, solid, out var min, out var max))
            throw new InvalidOperationException("Current solid has no bounds for Faces.");
        var (origin, normal) = face switch
        {
            CadFace.PlusX => (new Vector3(max.X, (min.Y + max.Y) * 0.5f, (min.Z + max.Z) * 0.5f), Vector3.UnitX),
            CadFace.MinusX => (new Vector3(min.X, (min.Y + max.Y) * 0.5f, (min.Z + max.Z) * 0.5f), -Vector3.UnitX),
            CadFace.PlusY => (new Vector3((min.X + max.X) * 0.5f, max.Y, (min.Z + max.Z) * 0.5f), Vector3.UnitY),
            CadFace.MinusY => (new Vector3((min.X + max.X) * 0.5f, min.Y, (min.Z + max.Z) * 0.5f), -Vector3.UnitY),
            CadFace.PlusZ => (new Vector3((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f, max.Z), Vector3.UnitZ),
            CadFace.MinusZ => (new Vector3((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f, min.Z), -Vector3.UnitZ),
            _ => throw new ArgumentOutOfRangeException(nameof(face), face, null),
        };
        return new FaceSelector(this, face, origin, normal);
    }

    public void Save(string path) => _model.Save(path);

    public void ExportStl(string path) => _model.ExportStl(path);

    public void ExportObj(string path) => _model.ExportObj(path);

    public void ExportStep(string path) => _model.ExportStep(path);

    public void ExportScene(string path) => _model.ExportScene(path);

    public void ExportPhys(string path) => _model.ExportPhys(path);

    public void ExportPng(string path, Func<CadView, CadView>? camera = null) =>
        _model.ExportPng(path, camera);

    public void ExportSvg(string path, Func<CadView, CadView>? camera = null) =>
        _model.ExportSvg(path, camera);

    internal Workplane WithFace(Vector3 origin, Vector3 normal)
    {
        _frame = _frame.WithNormal(origin, normal);
        return this;
    }

    private Workplane Boolean(CadBooleanOp operation, Guid left, Guid right)
    {
        var entity = _model.Add(new CadEntity
        {
            Name = _model.NextName("Boolean"),
            Kind = CadKinds.ToSchema(CadEntityKind.Boolean),
            Operation = CadKinds.ToSchema(operation),
            Mode = "solid",
            LeftId = left,
            RightId = right,
            TargetId = left,
            CutterId = right,
        });
        _model.CurrentSolidId = entity.Id;
        return this;
    }

    private Guid ImportSolid(Workplane other)
    {
        var solid = other._model.RequireSolid();
        var order = CadSolidGraph.RequireOrder(other.Document, solid.Id);
        if (ReferenceEquals(other._model, _model))
            return solid.Id;

        var ids = order.ToDictionary(node => node.Entity.Id, _ => Guid.NewGuid());
        var staged = new List<CadEntity>(order.Count);
        foreach (var (source, left, right) in order)
        {
            // This imports workplane solids only. Reject links to unsupported document structures.
            var shellSource = CadFeatureKinds.Normalize(source.Kind) == CadFeatureKinds.Shell
                && source.SourceId is { } sourceId && sourceId == left;
            if ((source.SourceId is not null && !shellSource)
                || source is { InputId: not null } or { PrototypeId: not null }
                or { ShapeId: not null } or { MemberIds.Count: > 0 } or { Hooks.Count: > 0 }
                or { FloorShapeId: not null } or { CeilingShapeId: not null } or { HostWallId: not null }
                || (source.ParentId is { } parent && !ids.ContainsKey(parent)))
                throw new InvalidOperationException($"Solid {source.Id} has external dependencies.");

            // Follow Save/Load for Mode, inline meshes and metadata.
            var bytes = JsonSerializer.SerializeToUtf8Bytes(source, CadJson.Options);
            var clone = JsonSerializer.Deserialize<CadEntity>(bytes, CadJson.Options)
                        ?? throw new InvalidOperationException($"Failed to clone solid {source.Id}.");
            clone.Id = ids[source.Id];
            clone.LayerId = null; // CadModel.Add assigns the destination layer.
            clone.ParentId = source.ParentId is { } parentId ? ids[parentId] : null;
            clone.LeftId = clone.TargetId = left is { } a ? ids[a] : null;
            clone.RightId = clone.CutterId = right is { } b ? ids[b] : null;
            if (shellSource)
                clone.SourceId = ids[source.SourceId!.Value];
            staged.Add(clone);
        }

        foreach (var clone in staged)
            _model.Add(clone);
        return ids[solid.Id];
    }

    private static void TranslateSolid(CadEntity entity, float x, float y, float z)
    {
        if ((CadKinds.Is(entity, CadEntityKind.Box) || CadKinds.Is(entity, CadEntityKind.Wedge))
            && entity.Points is { Count: >= 2 } points)
        {
            // Boxes store center and half-extents, not two positions.
            CadVec.Translate(points[0], x, y, z);
            if (!ReferenceEquals(entity.Center, points[0]))
                CadVec.Translate(entity.Center, x, y, z);
            CadVec.Translate(entity.Min, x, y, z);
            CadVec.Translate(entity.Max, x, y, z);
            return;
        }

        CadVec.TranslateEntity(entity, x, y, z);
    }

    private bool IsYNormal() => MathF.Abs(_frame.Normal.Y) >= 0.99f;
}
