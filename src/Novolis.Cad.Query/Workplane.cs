using System.Numerics;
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
        TranslateSolid(_model.RequireSolid(), x, y, z);
        _frame = _frame.WithOrigin(_frame.Origin + new Vector3(x, y, z));
        return this;
    }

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
        if (ReferenceEquals(other._model, _model))
            return solid.Id;

        var clone = new CadEntity
        {
            Name = solid.Name,
            Kind = solid.Kind,
            Center = solid.Center is null ? null : (float[])solid.Center.Clone(),
            HalfExtents = solid.HalfExtents is null ? null : (float[])solid.HalfExtents.Clone(),
            Radius = solid.Radius,
            Height = solid.Height,
            MeshVertices = solid.MeshVertices?.Select(v => (float[])v.Clone()).ToList(),
            MeshIndices = solid.MeshIndices is null ? null : [.. solid.MeshIndices],
            Operation = solid.Operation,
            LeftId = solid.LeftId,
            RightId = solid.RightId,
            TargetId = solid.TargetId,
            CutterId = solid.CutterId,
        };
        return _model.Add(clone).Id;
    }

    private void TranslateSolid(CadEntity entity, float x, float y, float z)
    {
        CadVec.TranslateEntity(entity, x, y, z);
        if (!CadKinds.Is(entity, CadEntityKind.Boolean))
            return;
        foreach (var id in new[] { entity.TargetId ?? entity.LeftId, entity.CutterId ?? entity.RightId })
        {
            if (id is not { } operand)
                continue;
            var child = _model.Document.Entities.FirstOrDefault(e => e.Id == operand);
            if (child is not null)
                TranslateSolid(child, x, y, z);
        }
    }

    private bool IsYNormal() => MathF.Abs(_frame.Normal.Y) >= 0.99f;
}
