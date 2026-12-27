using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Creates history features on a <see cref="CadDocument"/>.</summary>
public static class CadFeatureAuthoring
{
    public const string ActiveSketchProperty = "activeSketchId";

    public static CadEntity AddSketch(CadDocument document, CadSketchFrame frame, string? name = null, Guid? hostId = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var sketch = new CadEntity
        {
            Name = name ?? NextName(document, "Sketch"),
            Kind = CadFeatureKinds.Sketch,
            Center = CadVec.From(frame.Origin),
            PlanePoint = CadVec.From(frame.Origin),
            Normal = CadVec.From(frame.Normal),
            Axis = CadVec.From(frame.U),
            Mode = hostId is null ? "plane" : "face",
            SourceId = hostId,
            MemberIds = [],
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(sketch);
        SetActiveSketch(document, sketch.Id);
        Touch(document);
        return sketch;
    }

    public static CadEntity AddSketchFromPoints(CadDocument document, IReadOnlyList<float[]> points, float elevation, string? name = null)
    {
        var worlds = points.Select(p => CadVec.To(p)).ToList();
        var sketch = AddSketch(document, CadSketchFrame.FromPoints(worlds, elevation), name);
        sketch.Points = points.Select(p => (float[])p.Clone()).ToList();
        sketch.Closed = true;
        Touch(document);
        return sketch;
    }

    public static void Attach(CadDocument document, CadEntity sketch, CadEntity member)
    {
        member.ParentId = sketch.Id;
        sketch.MemberIds ??= [];
        if (!sketch.MemberIds.Contains(member.Id))
            sketch.MemberIds.Add(member.Id);
    }

    public static CadEntity AddRelation(CadDocument document, CadEntity sketch, string mode, params Guid[] members)
    {
        var relation = new CadEntity
        {
            Name = mode,
            Kind = CadFeatureKinds.SketchRelation,
            Mode = mode,
            MemberIds = [.. members],
            ParentId = sketch.Id,
            LayerId = sketch.LayerId,
        };
        document.Entities.Add(relation);
        Attach(document, sketch, relation);
        CadSketchSolver.Solve(document, sketch.Id);
        Touch(document);
        return relation;
    }

    public static CadEntity AddDrivingDimension(CadDocument document, CadEntity sketch, Vector3 a, Vector3 b, float value, Guid? sourceId = null)
    {
        var dim = new CadEntity
        {
            Name = "Dimension",
            Kind = CadFeatureKinds.Dimension,
            Mode = "driving",
            A = CadVec.From(a),
            B = CadVec.From(b),
            Value = value,
            Height = 0.35f,
            SourceId = sourceId,
            ParentId = sketch.Id,
            LayerId = sketch.LayerId,
        };
        document.Entities.Add(dim);
        Attach(document, sketch, dim);
        CadSketchSolver.Solve(document, sketch.Id);
        Touch(document);
        return dim;
    }

    public static CadEntity AddExtrude(
        CadDocument document,
        Guid sketchId,
        float height,
        bool cut = false,
        Guid? targetId = null,
        string endCondition = "blind",
        string? name = null)
    {
        var extrude = new CadEntity
        {
            Name = name ?? NextName(document, cut ? "Cut-Extrude" : "Extrude"),
            Kind = CadFeatureKinds.Extrude,
            SourceId = sketchId,
            TargetId = targetId,
            LeftId = targetId,
            Height = height,
            Mode = cut ? "cut" : "boss",
            Operation = endCondition,
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(extrude);
        Touch(document);
        return extrude;
    }

    public static CadEntity AddRevolve(
        CadDocument document,
        Guid sketchId,
        Vector3 axisOrigin,
        Vector3 axis,
        float degrees = 360f,
        bool cut = false,
        Guid? targetId = null,
        string? name = null)
    {
        var revolve = new CadEntity
        {
            Name = name ?? NextName(document, cut ? "Cut-Revolve" : "Revolve"),
            Kind = CadFeatureKinds.Revolve,
            SourceId = sketchId,
            TargetId = targetId,
            Center = CadVec.From(axisOrigin),
            Axis = CadVec.From(axis.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(axis)),
            EndAngle = degrees * (MathF.PI / 180f),
            Height = degrees,
            Mode = cut ? "cut" : "boss",
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(revolve);
        Touch(document);
        return revolve;
    }

    public static CadEntity AddHole(
        CadDocument document,
        Guid targetId,
        Vector3 center,
        Vector3 normal,
        float diameter,
        float? depth,
        string? name = null)
    {
        var hole = new CadEntity
        {
            Name = name ?? NextName(document, "Hole"),
            Kind = CadFeatureKinds.Hole,
            TargetId = targetId,
            LeftId = targetId,
            Center = CadVec.From(center),
            Normal = CadVec.From(normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normal)),
            Radius = diameter * 0.5f,
            Height = depth ?? 0f,
            Mode = depth is null ? "through" : "blind",
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        var target = document.Entities.FirstOrDefault(e => e.Id == targetId);
        if (target?.Name is { } targetName)
            hole.Name = targetName;
        if (target?.LayerId is { } layerId)
            hole.LayerId = layerId;
        if (target?.Material is { } material)
            hole.Material = material;
        if (target?.ShapeId is { } shapeId)
            hole.ShapeId = shapeId;
        document.Entities.Add(hole);
        Touch(document);
        return hole;
    }

    public static CadEntity AddFillet(CadDocument document, Guid targetId, float radius, string? name = null)
    {
        var fillet = new CadEntity
        {
            Name = name ?? NextName(document, "Fillet"),
            Kind = CadFeatureKinds.Fillet,
            TargetId = targetId,
            SourceId = targetId,
            Radius = radius,
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        CopyRootName(document, targetId, fillet);
        document.Entities.Add(fillet);
        Touch(document);
        return fillet;
    }

    public static CadEntity AddChamfer(CadDocument document, Guid targetId, float distance, string? name = null)
    {
        var chamfer = new CadEntity
        {
            Name = name ?? NextName(document, "Chamfer"),
            Kind = CadFeatureKinds.Chamfer,
            TargetId = targetId,
            SourceId = targetId,
            Thickness = distance,
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        CopyRootName(document, targetId, chamfer);
        document.Entities.Add(chamfer);
        Touch(document);
        return chamfer;
    }

    public static CadEntity AddSweep(
        CadDocument document,
        Guid profileId,
        Guid pathId,
        bool cut = false,
        Guid? targetId = null,
        string? name = null)
    {
        var sweep = new CadEntity
        {
            Name = name ?? NextName(document, cut ? "Cut-Sweep" : "Sweep"),
            Kind = CadFeatureKinds.Sweep,
            SourceId = profileId,
            TargetId = pathId,
            LeftId = targetId,
            Mode = cut ? "cut" : "boss",
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(sweep);
        Touch(document);
        return sweep;
    }

    public static CadEntity AddLoft(
        CadDocument document,
        IReadOnlyList<Guid> profileIds,
        bool cut = false,
        Guid? targetId = null,
        string? name = null)
    {
        var loft = new CadEntity
        {
            Name = name ?? NextName(document, cut ? "Cut-Loft" : "Loft"),
            Kind = CadFeatureKinds.Loft,
            MemberIds = [.. profileIds],
            SourceId = profileIds.Count > 0 ? profileIds[0] : null,
            TargetId = profileIds.Count > 1 ? profileIds[^1] : null,
            LeftId = targetId,
            Mode = cut ? "cut" : "boss",
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        document.Entities.Add(loft);
        Touch(document);
        return loft;
    }

    public static CadEntity AddShell(CadDocument document, Guid targetId, float thickness, string? name = null)
    {
        var shell = new CadEntity
        {
            Name = name ?? NextName(document, "Shell"),
            Kind = CadFeatureKinds.Shell,
            TargetId = targetId,
            SourceId = targetId,
            LeftId = targetId,
            Thickness = thickness,
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        CopyRootName(document, targetId, shell);
        document.Entities.Add(shell);
        Touch(document);
        return shell;
    }

    public static Guid? ActiveSketchId(CadDocument document)
    {
        if (document.Properties is null)
            return null;
        if (!document.Properties.TryGetValue(ActiveSketchProperty, out var value))
            return null;
        return value.ValueKind == System.Text.Json.JsonValueKind.String && Guid.TryParse(value.GetString(), out var id)
            ? id
            : null;
    }

    public static CadEntity? ActiveSketch(CadDocument document)
    {
        if (ActiveSketchId(document) is not { } id)
            return document.Entities.LastOrDefault(e => CadFeatureKinds.IsSketch(e.Kind));
        return document.Entities.FirstOrDefault(e => e.Id == id);
    }

    public static void SetActiveSketch(CadDocument document, Guid sketchId)
    {
        document.Properties ??= new Dictionary<string, System.Text.Json.JsonElement>();
        document.Properties[ActiveSketchProperty] = System.Text.Json.JsonSerializer.SerializeToElement(sketchId.ToString());
    }

    public static bool TrySetSize(CadEntity entity, string field, float value)
    {
        switch (CadFeatureKinds.Normalize(field))
        {
            case "radius":
                entity.Radius = value;
                return true;
            case "diameter":
                entity.Radius = value * 0.5f;
                return true;
            case "height" when entity.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase):
                return CadDoors.TrySetClearSize(entity, "clearheight", value);
            case "height" or "depth" or "amount":
                entity.Height = value;
                return true;
            case "thickness" or "distance":
                entity.Thickness = value;
                return true;
            case "value":
                entity.Value = value;
                return true;
            case "width" when entity.Kind.Equals("opening", StringComparison.OrdinalIgnoreCase):
                return CadDoors.TrySetClearSize(entity, "clearwidth", value);
            case "width" when entity.HalfExtents is { Length: >= 3 }:
                entity.HalfExtents[0] = value * 0.5f;
                return true;
            case "clearwidth" or "openingwidth":
                return CadDoors.TrySetClearSize(entity, "clearwidth", value);
            case "clearheight" or "openingheight":
                return CadDoors.TrySetClearSize(entity, "clearheight", value);
            case "boxheight" when entity.HalfExtents is { Length: >= 3 }:
                entity.HalfExtents[1] = value * 0.5f;
                return true;
            case "boxdepth" when entity.HalfExtents is { Length: >= 3 }:
                entity.HalfExtents[2] = value * 0.5f;
                return true;
            default:
                return false;
        }
    }

    private static void CopyRootName(CadDocument document, Guid targetId, CadEntity feature)
    {
        var target = document.Entities.FirstOrDefault(e => e.Id == targetId);
        if (target?.Name is { } name)
            feature.Name = name;
    }

    private static string NextName(CadDocument document, string prefix)
    {
        var used = document.Entities.Select(e => e.Name).Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (used.Add(prefix))
            return prefix;
        for (var i = 2; ; i++)
        {
            var candidate = $"{prefix}{i}";
            if (used.Add(candidate))
                return candidate;
        }
    }

    private static void Touch(CadDocument document) =>
        document.ModifiedAt = DateTime.UtcNow.ToString("O");
}
