namespace Novolis.Cad.Primitives;

/// <summary>
/// Discovers limited CAD state, writes clamped values onto the document,
/// and stores named configurations.
/// </summary>
public static class CadStates
{
    public static IReadOnlyList<CadStateChannel> Discover(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var channels = new List<CadStateChannel>();
        var names = UniqueNames(document);

        foreach (var layer in document.Layers)
        {
            channels.Add(Channel(
                CadStateIds.Layer(layer),
                CadStateKind.LayerVisible,
                CadStateUnit.Flag,
                0f,
                1f,
                layer.Visible ? 1f : 0f,
                layerId: layer.Id));
        }

        foreach (var entity in document.Entities)
        {
            var key = names[entity.Id];
            if (CadDoors.IsDoor(entity) && entity.Leaves is { Count: > 0 })
            {
                for (var i = 0; i < entity.Leaves.Count; i++)
                {
                    var leaf = entity.Leaves[i];
                    var kind = leaf.Swing.IsSlide ? CadStateKind.Slide : CadStateKind.Open;
                    channels.Add(Channel(
                        CadStateIds.Leaf(key, i, entity.Leaves.Count, kind),
                        kind,
                        CadStateUnit.Percent,
                        0f,
                        100f,
                        CadDoors.OpenPercent(leaf),
                        entity.Id,
                        leafIndex: i));
                }
            }
            else if (CadDoors.IsDoor(entity))
            {
                var kind = string.Equals(entity.OpeningType, "sliding", StringComparison.OrdinalIgnoreCase)
                    ? CadStateKind.Slide
                    : CadStateKind.Open;
                channels.Add(Channel(
                    CadStateIds.Leaf(key, 0, 1, kind),
                    kind,
                    CadStateUnit.Percent,
                    0f,
                    100f,
                    CadDoors.InitialOpenPercent(entity),
                    entity.Id));
            }

            if (CadElevators.IsElevator(entity) && entity.Travel is not null)
            {
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Travel),
                    CadStateKind.Travel,
                    CadStateUnit.Percent,
                    0f,
                    100f,
                    entity.Travel.ClampPercent(entity.Travel.Percent),
                    entity.Id));
            }

            if (IsLight(entity))
            {
                var max = IntensityMax(entity);
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Intensity),
                    CadStateKind.Intensity,
                    CadStateUnit.Watt,
                    0f,
                    max,
                    System.Math.Clamp(entity.Intensity, 0f, max),
                    entity.Id));
                var dim = max <= 1e-6f ? 0f : System.Math.Clamp(entity.Intensity, 0f, max) / max * 100f;
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Dim),
                    CadStateKind.Dim,
                    CadStateUnit.Percent,
                    0f,
                    100f,
                    dim,
                    entity.Id));
                foreach (CadColorChannel channel in Enum.GetValues<CadColorChannel>())
                {
                    channels.Add(Channel(
                        CadStateIds.Color(key, channel),
                        CadStateKind.Color,
                        CadStateUnit.Fraction,
                        0f,
                        1f,
                        CadColorChannels.Get(entity, channel),
                        entity.Id,
                        colorChannel: channel));
                }
            }

            if (CadMannequin.Is(entity))
            {
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Pose),
                    CadStateKind.Pose,
                    CadStateUnit.Index,
                    (float)CadMannequinPose.Stand,
                    (float)CadMannequinPose.Reach,
                    (float)CadMannequin.PoseOf(entity),
                    entity.Id,
                    poseChoices: Enum.GetValues<CadMannequinPose>()));
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Height),
                    CadStateKind.Height,
                    CadStateUnit.Meter,
                    CadMannequin.MinHeightMeters,
                    CadMannequin.MaxHeightMeters,
                    CadMannequin.HeightOf(entity),
                    entity.Id));
                channels.Add(Channel(
                    CadStateIds.Entity(key, CadStateKind.Yaw),
                    CadStateKind.Yaw,
                    CadStateUnit.Degree,
                    -180f,
                    180f,
                    ClampYaw(entity.RotationY),
                    entity.Id));
                var angles = CadMannequinAngles.FromEntity(entity);
                foreach (CadMannequinJoint joint in Enum.GetValues<CadMannequinJoint>())
                {
                    var (min, max) = CadMannequinLimits.Range(joint);
                    channels.Add(Channel(
                        CadStateIds.Joint(key, joint),
                        CadStateKind.Joint,
                        CadStateUnit.Degree,
                        min,
                        max,
                        angles[joint],
                        entity.Id,
                        joint: joint));
                }
            }

            channels.Add(Channel(
                CadStateIds.Entity(key, CadStateKind.Visible),
                CadStateKind.Visible,
                CadStateUnit.Flag,
                0f,
                1f,
                entity.Visible ? 1f : 0f,
                entity.Id));
        }

        foreach (var space in OccupiedSpaces(document))
        {
            var members = SpaceMembers(document, space);
            var present = members.Count(member => member.Visible);
            var fill = members.Count == 0 ? 0f : present / (float)members.Count * 100f;
            channels.Add(Channel(
                CadStateIds.Entity(names[space.Id], CadStateKind.Fill),
                CadStateKind.Fill,
                CadStateUnit.Percent,
                0f,
                100f,
                fill,
                space.Id));
        }

        foreach (var instance in CadAssembly.Movable(document))
            channels.Add(new CadStateChannel { Id = $"instance/{instance.Id}/position",
                Kind = CadStateKind.Position, EntityId = instance.Id, Value = instance.Position ?? 0 });
        ApplyAuthoredLimits(document, channels);
        return channels;
    }

    public static string Id(CadDocument document, CadEntity entity, CadStateKind kind, int leafIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        var key = UniqueNames(document)[entity.Id];
        if (kind is CadStateKind.Open or CadStateKind.Slide)
        {
            var count = entity.Leaves?.Count ?? 1;
            return CadStateIds.Leaf(key, leafIndex, count, kind);
        }

        return CadStateIds.Entity(key, kind);
    }

    public static string Id(CadDocument document, CadEntity entity, CadMannequinJoint joint)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        return CadStateIds.Joint(UniqueNames(document)[entity.Id], joint);
    }

    public static string Id(CadDocument document, CadEntity entity, CadColorChannel channel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(entity);
        return CadStateIds.Color(UniqueNames(document)[entity.Id], channel);
    }

    public static string Id(CadLayer layer) => CadStateIds.Layer(layer);

    public static CadStateChannel Require(CadDocument document, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return Discover(document).FirstOrDefault(channel => channel.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No CAD state channel '{id}'.");
    }

    public static CadStateChannel Require(CadDocument document, CadEntity entity, CadStateKind kind, int leafIndex = 0) =>
        Require(document, Id(document, entity, kind, leafIndex));

    public static float Get(CadDocument document, string id) => Require(document, id).Value;

    public static float Get(CadDocument document, CadEntity entity, CadStateKind kind, int leafIndex = 0) =>
        Require(document, entity, kind, leafIndex).Value;

    public static float Get(CadDocument document, CadEntity entity, CadMannequinJoint joint) =>
        Require(document, Id(document, entity, joint)).Value;

    public static float Get(CadDocument document, CadEntity entity, CadColorChannel channel) =>
        Require(document, Id(document, entity, channel)).Value;

    public static float Set(CadDocument document, string id, float value)
    {
        ArgumentNullException.ThrowIfNull(document);
        var channel = Require(document, id);
        var clamped = channel.Clamp(value);
        Write(document, channel, clamped);
        document.States ??= new CadDocumentStates();
        document.States.Values ??= new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        document.States.Values[channel.Id] = clamped;
        document.States.Current = null;
        return clamped;
    }

    public static float Set(CadDocument document, CadEntity entity, CadStateKind kind, float value, int leafIndex = 0) =>
        Set(document, Id(document, entity, kind, leafIndex), value);

    public static float Set(CadDocument document, CadEntity entity, CadMannequinJoint joint, float degrees) =>
        Set(document, Id(document, entity, joint), degrees);

    public static float Set(CadDocument document, CadEntity entity, CadColorChannel channel, float value) =>
        Set(document, Id(document, entity, channel), value);

    public static void SetRgb(CadDocument document, CadEntity entity, float red, float green, float blue)
    {
        Set(document, entity, CadColorChannel.Red, red);
        Set(document, entity, CadColorChannel.Green, green);
        Set(document, entity, CadColorChannel.Blue, blue);
    }

    public static void Set(CadDocument document, CadEntity entity, CadMannequinPose pose) =>
        Set(document, entity, CadStateKind.Pose, (float)pose);

    public static void SetMany(CadDocument document, IReadOnlyDictionary<string, float> values)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (id, value) in values)
            Set(document, id, value);
    }

    public static CadNamedState Capture(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var snapshot = new CadNamedState
        {
            Name = name.Trim(),
            Values = Discover(document).ToDictionary(channel => channel.Id, channel => channel.Value, StringComparer.OrdinalIgnoreCase),
        };
        document.States ??= new CadDocumentStates();
        document.States.Named ??= new Dictionary<string, CadNamedState>(StringComparer.OrdinalIgnoreCase);
        document.States.Named[snapshot.Name] = snapshot;
        document.States.Values = new Dictionary<string, float>(snapshot.Values, StringComparer.OrdinalIgnoreCase);
        document.States.Current = snapshot.Name;
        return snapshot;
    }

    public static void Apply(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var named = document.States?.Named;
        if (named is null || !named.TryGetValue(name.Trim(), out var snapshot))
            throw new InvalidOperationException($"No named CAD state '{name}'.");
        SetMany(document, snapshot.Values);
        document.States!.Current = snapshot.Name;
    }

    public static void ApplyCurrent(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.States?.Values is { Count: > 0 } values)
            SetMany(document, values);
    }

    public static void Validate(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (var channel in Discover(document))
        {
            if (channel.Max < channel.Min)
                throw new InvalidOperationException($"State '{channel.Id}' has an inverted limit.");
            if (channel.Value < channel.Min - 1e-4f || channel.Value > channel.Max + 1e-4f)
                throw new InvalidOperationException($"State '{channel.Id}' is outside its limit.");
        }
    }

    private static void Write(CadDocument document, CadStateChannel channel, float value)
    {
        switch (channel.Kind)
        {
            case CadStateKind.Position:
                CadAssembly.SetPositions(document, new Dictionary<Guid,float> { [channel.EntityId!.Value] = value });
                return;
            case CadStateKind.LayerVisible:
                var layer = document.Layers.First(item => item.Id == channel.LayerId);
                layer.Visible = value >= 0.5f;
                return;
            case CadStateKind.Open:
            case CadStateKind.Slide:
                var door = RequireEntity(document, channel);
                CadDoors.EnsureLeaves(door);
                CadDoors.SetOpenPercent(door, value, channel.LeafIndex);
                return;
            case CadStateKind.Travel:
                CadElevators.SetPercent(RequireEntity(document, channel), value);
                return;
            case CadStateKind.Intensity:
                RequireEntity(document, channel).Intensity = value;
                return;
            case CadStateKind.Dim:
                var lamp = RequireEntity(document, channel);
                lamp.Intensity = IntensityMax(lamp) * (value / 100f);
                return;
            case CadStateKind.Color:
                if (channel.ColorChannel is not { } colorChannel)
                    throw new InvalidOperationException($"State '{channel.Id}' has no color channel.");
                CadColorChannels.Set(RequireEntity(document, channel), colorChannel, value);
                return;
            case CadStateKind.Visible:
                RequireEntity(document, channel).Visible = value >= 0.5f;
                return;
            case CadStateKind.Fill:
                ApplyFill(document, RequireEntity(document, channel), value);
                return;
            case CadStateKind.Pose:
                CadMannequinAuthoring.ApplyPose(RequireEntity(document, channel), PoseFromValue(value));
                return;
            case CadStateKind.Height:
                CadMannequinAuthoring.SetHeight(RequireEntity(document, channel), value);
                return;
            case CadStateKind.Yaw:
                RequireEntity(document, channel).RotationY = ClampYaw(value);
                return;
            case CadStateKind.Joint:
                if (channel.Joint is not { } joint)
                    throw new InvalidOperationException($"State '{channel.Id}' has no mannequin joint.");
                var figure = RequireEntity(document, channel);
                CadMannequinAuthoring.SetJoint(figure, joint, value);
                figure.Joints ??= new Dictionary<string, float>(StringComparer.Ordinal);
                figure.Joints[CadMannequinJointNames.ToSchema(joint)] = CadMannequinLimits.Clamp(joint, value);
                return;
            default:
                throw new InvalidOperationException($"Unknown CAD state kind '{channel.Kind}'.");
        }
    }

    private static void ApplyFill(CadDocument document, CadEntity space, float percent)
    {
        var members = SpaceMembers(document, space);
        var keep = (int)MathF.Round(members.Count * (percent / 100f));
        for (var i = 0; i < members.Count; i++)
            members[i].Visible = i < keep;
    }

    private static List<CadEntity> OccupiedSpaces(CadDocument document) =>
        document.Entities
            .Where(entity => CadEntityKinds.Is(entity, CadEntityKind.Space) && SpaceMembers(document, entity).Count > 0)
            .ToList();

    private static List<CadEntity> SpaceMembers(CadDocument document, CadEntity space) =>
        document.Entities
            .Where(entity => entity.Id != space.Id && entity.SpaceIds?.Contains(space.Id) == true)
            .OrderBy(entity => entity.Name ?? entity.Id.ToString("N"), StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool IsLight(CadEntity entity) =>
        CadEntityKinds.Is(entity, CadEntityKind.Light)
        || entity.Intensity > 0f
        || IsLuminaire(entity);

    private static bool IsLuminaire(CadEntity entity)
    {
        if (ContainsLightToken(entity.Name))
            return true;
        if (entity.Properties is null)
            return false;
        if (!entity.Properties.TryGetValue("fitoutFunction", out var raw))
            return false;
        var text = raw.ValueKind == System.Text.Json.JsonValueKind.String ? raw.GetString() : raw.ToString();
        return ContainsLightToken(text);
    }

    private static bool ContainsLightToken(string? text) =>
        !string.IsNullOrWhiteSpace(text)
        && (text.Contains("light", StringComparison.OrdinalIgnoreCase)
            || text.Contains("lamp", StringComparison.OrdinalIgnoreCase)
            || text.Contains("luminaire", StringComparison.OrdinalIgnoreCase));

    private static float IntensityMax(CadEntity entity)
    {
        if (CadStateProperties.TrySingle(entity, CadStateProperty.IntensityMax, out var authored) && authored > 0f)
            return authored;
        return MathF.Max(entity.Intensity, 100f);
    }

    private static void ApplyAuthoredLimits(CadDocument document, List<CadStateChannel> channels)
    {
        if (document.States?.Limits is not { Count: > 0 } limits)
            return;
        foreach (var limit in limits)
        {
            var channel = channels.FirstOrDefault(item => item.Id.Equals(limit.Id, StringComparison.OrdinalIgnoreCase));
            if (channel is null)
                continue;
            if (limit.Min is { } min)
                channel.Min = min;
            if (limit.Max is { } max)
                channel.Max = max;
            channel.Value = channel.Clamp(channel.Value);
        }
    }

    private static Dictionary<Guid, string> UniqueNames(CadDocument document)
    {
        var counts = document.Entities
            .GroupBy(entity => entity.Name ?? "", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<Guid, string>();
        foreach (var entity in document.Entities)
        {
            var name = entity.Name;
            names[entity.Id] = string.IsNullOrWhiteSpace(name) || counts[name] > 1
                ? entity.Id.ToString("N")
                : name;
        }

        return names;
    }

    private static CadEntity RequireEntity(CadDocument document, CadStateChannel channel) =>
        document.Entities.First(entity => entity.Id == channel.EntityId);

    private static CadMannequinPose PoseFromValue(float value)
    {
        var pose = (CadMannequinPose)(int)MathF.Round(value);
        return Enum.IsDefined(pose) ? pose : CadMannequinPose.Stand;
    }

    private static float ClampYaw(float yaw)
    {
        var wrapped = yaw % 360f;
        if (wrapped > 180f)
            wrapped -= 360f;
        if (wrapped < -180f)
            wrapped += 360f;
        return wrapped;
    }

    private static CadStateChannel Channel(
        string id,
        CadStateKind kind,
        CadStateUnit unit,
        float min,
        float max,
        float value,
        Guid? entityId = null,
        Guid? layerId = null,
        int leafIndex = 0,
        CadMannequinJoint? joint = null,
        CadMannequinPose[]? poseChoices = null,
        CadColorChannel? colorChannel = null) =>
        new()
        {
            Id = id,
            Kind = kind,
            Unit = unit,
            Min = min,
            Max = max,
            Value = value,
            EntityId = entityId,
            LayerId = layerId,
            LeafIndex = leafIndex,
            Joint = joint,
            PoseChoices = poseChoices,
            ColorChannel = colorChannel,
        };
}
