using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>CadQuery-like workplane that appends analytic solids to a <see cref="CadModel"/>.</summary>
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
            Kind = "box",
            Center = CadVec.From(_frame.Origin),
            HalfExtents = [x * 0.5f, y * 0.5f, z * 0.5f],
        });
        _model.CurrentSolidId = entity.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Cylinder(float radius, float height)
    {
        RequireYNormal("Cylinder");
        if (radius <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "Cylinder radius and height must be positive.");
        var entity = _model.Add(new CadEntity
        {
            Name = _model.NextName("Cylinder"),
            Kind = "cylinder",
            Center = CadVec.From(_frame.Origin),
            Radius = radius,
            Height = height,
        });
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
            Kind = "sphere",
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
            Kind = "rect",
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
            Kind = "circle",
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
        RequireYNormal("Extrude");
        CadEntity solid;
        if (string.Equals(profile.Kind, "circle", StringComparison.OrdinalIgnoreCase))
        {
            var center = CadVec.To(profile.Center) + _frame.Normal * (height * 0.5f);
            solid = _model.Add(new CadEntity
            {
                Name = _model.NextName("Cylinder"),
                Kind = "cylinder",
                Center = CadVec.From(center),
                Radius = profile.Radius,
                Height = height,
            });
        }
        else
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
                Kind = "box",
                Center = CadVec.From(center),
                HalfExtents = [sizeX * 0.5f, height * 0.5f, sizeZ * 0.5f],
            });
        }

        _model.CurrentSolidId = solid.Id;
        _model.PendingProfile = null;
        return this;
    }

    public Workplane Hole(float diameter, float? depth = null)
    {
        RequireYNormal("Hole");
        if (diameter <= 0)
            throw new ArgumentOutOfRangeException(nameof(diameter), "Hole diameter must be positive.");
        var target = _model.RequireSolid();
        if (!CadSolidBounds.TryGet(_model.Document, target, out var min, out var max))
            throw new InvalidOperationException("Current solid has no bounds for Hole.");
        var cut = depth ?? MathF.Max(max.Y - min.Y, 1e-4f);
        var radius = diameter * 0.5f;
        var sign = _frame.Normal.Y >= 0 ? -1f : 1f;
        var center = _frame.Origin + new Vector3(0, sign * cut * 0.5f, 0);
        var cutter = _model.Add(new CadEntity
        {
            Name = _model.NextName("Hole"),
            Kind = "cylinder",
            Center = CadVec.From(center),
            Radius = radius,
            Height = cut,
        });
        return Boolean("subtract", target.Id, cutter.Id);
    }

    public Workplane Cut(Workplane other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var target = _model.RequireSolid();
        var cutterId = ImportSolid(other);
        return Boolean("subtract", target.Id, cutterId);
    }

    public Workplane Union(Workplane other)
    {
        ArgumentNullException.ThrowIfNull(other);
        var target = _model.RequireSolid();
        var addId = ImportSolid(other);
        return Boolean("union", target.Id, addId);
    }

    public Workplane Translate(float x, float y, float z)
    {
        TranslateSolid(_model.RequireSolid(), x, y, z);
        _frame = _frame.WithOrigin(_frame.Origin + new Vector3(x, y, z));
        return this;
    }

    public FaceSelector Faces(string selector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        var solid = _model.RequireSolid();
        if (!CadSolidBounds.TryGet(_model.Document, solid, out var min, out var max))
            throw new InvalidOperationException("Current solid has no bounds for Faces.");
        var key = selector.Trim();
        var (origin, normal) = key switch
        {
            ">X" => (new Vector3(max.X, (min.Y + max.Y) * 0.5f, (min.Z + max.Z) * 0.5f), Vector3.UnitX),
            "<X" => (new Vector3(min.X, (min.Y + max.Y) * 0.5f, (min.Z + max.Z) * 0.5f), -Vector3.UnitX),
            ">Y" => (new Vector3((min.X + max.X) * 0.5f, max.Y, (min.Z + max.Z) * 0.5f), Vector3.UnitY),
            "<Y" => (new Vector3((min.X + max.X) * 0.5f, min.Y, (min.Z + max.Z) * 0.5f), -Vector3.UnitY),
            ">Z" => (new Vector3((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f, max.Z), Vector3.UnitZ),
            "<Z" => (new Vector3((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f, min.Z), -Vector3.UnitZ),
            _ => throw new ArgumentOutOfRangeException(nameof(selector), selector, "Use >X, <X, >Y, <Y, >Z, or <Z."),
        };
        return new FaceSelector(this, key, origin, normal);
    }

    public void Save(string path) => _model.Save(path);

    public void ExportStl(string path) => _model.ExportStl(path);

    public void ExportScene(string path) => _model.ExportScene(path);

    public void ExportPhys(string path) => _model.ExportPhys(path);

    internal Workplane WithFace(Vector3 origin, Vector3 normal)
    {
        _frame = _frame.WithNormal(origin, normal);
        return this;
    }

    private Workplane Boolean(string operation, Guid left, Guid right)
    {
        var entity = _model.Add(new CadEntity
        {
            Name = _model.NextName("Boolean"),
            Kind = "boolean",
            Operation = operation,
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
        };
        return _model.Add(clone).Id;
    }

    private void TranslateSolid(CadEntity entity, float x, float y, float z)
    {
        CadVec.TranslateEntity(entity, x, y, z);
        if (!string.Equals(entity.Kind, "boolean", StringComparison.OrdinalIgnoreCase))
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

    private void RequireYNormal(string op)
    {
        if (MathF.Abs(_frame.Normal.Y) < 0.99f)
            throw new InvalidOperationException($"{op} currently requires a workplane whose normal is ±Y.");
    }
}
