using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Single entity; unused fields stay null/default for the active <see cref="Kind"/>.</summary>
public sealed class CadEntity : IJsonOnDeserialized
{
    public string? SolidKernel { get; set; }

    public float[]? SolidOffset { get; set; }

    internal CadEntity ShallowCopy() => (CadEntity)MemberwiseClone();

    void IJsonOnDeserialized.OnDeserialized()
    {
        if(Kind!="solid")return;
        if(MeshVertices!=null || MeshIndices!=null)throw new InvalidDataException("Ambiguous solid source");
        CadFeatureSolid.Rebuild(this);
    }

    public Guid Id { get; set; } = Guid.NewGuid();

    public string? Name { get; set; }

    public Guid? LayerId { get; set; }

    public Guid? ParentId { get; set; }

    /// <summary>Sibling order in the Objects hierarchy. Null keeps name order until the user reorders.</summary>
    public int? Order { get; set; }

    /// <summary>
    /// Spaces this entity belongs to or bounds. A space entity is a member of itself.
    /// An entity may belong to more than one space.
    /// </summary>
    public List<Guid>? SpaceIds { get; set; }

    /// <summary>Orthogonal labels for include/exclude, independent of layers, spaces, and hierarchy.</summary>
    public List<string>? Tags { get; set; }

    public string Kind { get; set; } = "line";

    public List<CadHook>? Hooks { get; set; }

    public Guid? ShapeId { get; set; }

    public CadStyle? Style { get; set; }

    public string? Material { get; set; }

    /// <summary>Whole-part coating. Face coatings override this on named faces.</summary>
    public string? Coating { get; set; }

    /// <summary>Per-face paint and layered decals. Stock stays in <see cref="Material"/>.</summary>
    public List<CadFaceLook>? Faces { get; set; }

    public float[]? Color { get; set; }

    public float[]? A { get; set; }

    public float[]? B { get; set; }

    public float[]? Center { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Radius { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Height { get; set; }

    /// <summary>Top radius of a truncated cone. 0 keeps a pointed cone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float RadiusTop { get; set; }

    /// <summary>Driving dimension value in meters, or other feature scalar.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Value { get; set; }

    /// <summary>Wall / extruded thickness (meters). Also used as box width fallback.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Thickness { get; set; }

    /// <summary>
    /// Optional stacking index. 0 is the reference level; negative is below it.
    /// Documents can also stack by layer and by world Y.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Level { get; set; }

    public float[]? HalfExtents { get; set; }

    public float[]? Min { get; set; }

    public float[]? Max { get; set; }

    public float[]? Normal { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float StartAngle { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float EndAngle { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float RotationY { get; set; }

    public List<float[]>? Points { get; set; }

    public CadWallSides? Sides { get; set; }

    public Guid? FloorShapeId { get; set; }

    public Guid? CeilingShapeId { get; set; }

    public string? OpeningType { get; set; }

    public List<float[]>? Footprint { get; set; }

    public Guid? HostWallId { get; set; }

    public List<string>? ConnectsSides { get; set; }

    public CadOpeningSwing? Swing { get; set; }

    /// <summary>Moving panels of a door, French door, sliding door, hatch, or ramp. Each leaf carries its own swing.</summary>
    public List<CadLeaf>? Leaves { get; set; }

    /// <summary>Limited travel for an elevator car. Percent 0 is the lowest stop.</summary>
    public CadTravel? Travel { get; set; }

    public string? Operation { get; set; }

    public Guid? LeftId { get; set; }

    public Guid? RightId { get; set; }

    /// <summary>Boolean target alias for <see cref="LeftId"/>.</summary>
    public Guid? TargetId { get; set; }

    /// <summary>Boolean cutter alias for <see cref="RightId"/>.</summary>
    public Guid? CutterId { get; set; }

    /// <summary>Named operand role when this entity is linked under a generator (e.g. Target, Cutter, Source).</summary>
    public string? OperandRole { get; set; }

    public string? Mode { get; set; }

    public float? TouchEpsilonMeters { get; set; }

    public List<Guid>? MemberIds { get; set; }

    public Guid? PrototypeId { get; set; }

    /// <summary>
    /// Relative <c>.cadjson</c> path for an <c>insert</c> placement.
    /// Resolve copies that unit into the parent as ordinary entities.
    /// </summary>
    public string? Source { get; set; }

    /// <summary>Single-input stack link (mesh modifiers, MeshFromSolid source).</summary>
    public Guid? SourceId { get; set; }

    /// <summary>Modifier stack input (same as SourceId; preferred for weld/optimize/bridge).</summary>
    public Guid? InputId { get; set; }

    /// <summary>MeshFromSolid link mode: linked | detached | baked.</summary>
    public string? LinkMode { get; set; }

    /// <summary>Clone / array realization: instances | separateCopies | fusedSolid.</summary>
    public string? Realization { get; set; }

    /// <summary>Symmetry / split plane as point+normal (normal in <see cref="Normal"/>).</summary>
    public float[]? PlanePoint { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MergeAtPlane { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float MergeTolerance { get; set; }

    /// <summary>Inline baked mesh vertices (for mesh / baked MeshFromSolid).</summary>
    public List<float[]>? MeshVertices { get; set; }

    public List<int>? MeshIndices { get; set; }

    /// <summary>Fixture power in watts. Intensity solids become area lights for Raylib and Cycles.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Intensity { get; set; }

    /// <summary>Lamp kind. Area panels are the default fixture.</summary>
    public string? LightType { get; set; }

    /// <summary>True when the entity is drawn. Omitted from JSON when true.</summary>
    [JsonIgnore]
    public bool Visible { get; set; } = true;

    [JsonPropertyName("visible")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? VisibleStored
    {
        get => Visible ? null : false;
        set => Visible = value ?? true;
    }

    public CadTransform? Transform { get; set; }

    public CadTransform? BaseTransform { get; set; }

    public int[]? Counts { get; set; }

    public float[]? Spacing { get; set; }

    /// <summary>Radial clone: axis + step radians + count (Count in Counts[0] when set).</summary>
    public float[]? Axis { get; set; }

    public float? StepRadians { get; set; }

    public CadSpaceFlags? Flags { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Closed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Degree { get; set; }

    public List<float[]>? ControlPoints { get; set; }

    public float[]? Knots { get; set; }

    public float[]? Weights { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Periodic { get; set; }

    public List<float[]>? FitPoints { get; set; }

    public Dictionary<string, JsonElement>? Properties { get; set; }

    /// <summary>Clamped mannequin joint angles in degrees, keyed by simplified joint names.</summary>
    public Dictionary<string, float>? Joints { get; set; }

    [JsonIgnore]
    public bool IsSolid => Kind is "box" or "cylinder" or "tube" or "sphere" or "cone" or "wedge"
        or "mesh" or "extrude" or "revolve" or "hole" or "fillet" or "chamfer"
        or "sweep" or "loft" or "shell";

    [JsonIgnore]
    public string Summary
    {
        get
        {
            var name = Name ?? Kind;
            return Kind.ToLowerInvariant() switch
            {
                "line" when A is { Length: >= 3 } && B is { Length: >= 3 } =>
                    $"{name} — line ({A[0]:0.##},{A[2]:0.##})→({B[0]:0.##},{B[2]:0.##})",
                "circle" => $"{name} — circle r={Radius:0.##}",
                "rect" => $"{name} — rect",
                "spline" => $"{name} — spline deg={Degree} cps={ControlPoints?.Count ?? 0}",
                "box" when CadBoxGeometry.TryGetBox(this, out _, out var he) =>
                    $"{name} — box {he.X * 2:0.##}×{he.Y * 2:0.##}×{he.Z * 2:0.##}",
                "wall" => Level == 0
                    ? $"{name} — wall t={Thickness:0.##} h={Height:0.##}"
                    : $"{name} — wall t={Thickness:0.##} h={Height:0.##} level={Level}",
                "space" => Level == 0
                    ? $"{name} — space h={Height:0.##}"
                    : $"{name} — space h={Height:0.##} level={Level}",
                "opening" => Leaves is { Count: > 0 }
                    ? $"{name} — {OpeningType ?? "door"} leaves={Leaves.Count}"
                    : $"{name} — opening {OpeningType ?? "door"}",
                "elevator" => Travel is null
                    ? $"{name} — elevator"
                    : $"{name} — elevator {Travel.Percent:0.#}%",
                "cylinder" => $"{name} — cylinder r={Radius:0.##} h={Height:0.##}",
                "tube" => $"{name} — tube r={Radius:0.##}/{RadiusTop:0.##} h={Height:0.##}",
                "sphere" => $"{name} — sphere r={Radius:0.##}",
                "sketch" => $"{name} — sketch",
                "extrude" => $"{name} — extrude h={Height:0.##} {Mode ?? "boss"}",
                "revolve" => $"{name} — revolve {Height:0.##}°",
                "hole" => $"{name} — hole Ø={Radius * 2:0.##} {Mode ?? "through"}",
                "fillet" => $"{name} — fillet r={Radius:0.##}",
                "chamfer" => $"{name} — chamfer d={Thickness:0.##}",
                "sweep" => $"{name} — sweep",
                "loft" => $"{name} — loft",
                "shell" => $"{name} — shell t={Thickness:0.##}",
                "insert" => $"{name} — insert {Source}",
                "mannequin" => $"{name} — mannequin {(Mode ?? "stand")} h={(Height > 0f ? Height : 1.8f):0.##}",
                "dimension" => Value > 0f
                    ? $"{name} — dim {Value:0.###}"
                    : $"{name} — dimension",
                _ => $"{name} — {Kind}",
            };
        }
    }
}
