using System.Globalization;
using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Creates and updates CAD mannequin entities.</summary>
public static class CadMannequinAuthoring
{
    public static CadEntity Add(
        CadDocument document,
        string? name = null,
        CadMannequinPose pose = CadMannequinPose.Stand,
        float heightMeters = CadMannequin.DefaultHeightMeters,
        Vector3? ground = null,
        float yawDegrees = 0f)
    {
        ArgumentNullException.ThrowIfNull(document);
        var entity = new CadEntity
        {
            Name = string.IsNullOrWhiteSpace(name) ? NextName(document, "Mannequin") : name.Trim(),
            Kind = CadMannequin.Kind,
            Height = System.Math.Clamp(heightMeters, CadMannequin.MinHeightMeters, CadMannequin.MaxHeightMeters),
            Center = CadVec.From(ground ?? Vector3.Zero),
            RotationY = yawDegrees,
            Mode = CadMannequinPoseNames.ToSchema(pose),
            Color = [0.76f, 0.62f, 0.45f],
            LayerId = CadVec.EnsureDefaultLayer(document),
        };
        WritePose(entity, pose, CadMannequinAngles.FromPreset(pose));
        document.Entities.Add(entity);
        Touch(document);
        return entity;
    }

    public static CadEntity Require(CadDocument document, string name)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var matches = document.Entities
            .Where(entity => CadMannequin.Is(entity)
                             && string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0)
            throw new InvalidOperationException($"No mannequin named '{name}'.");
        if (matches.Count > 1)
            throw new InvalidOperationException($"More than one mannequin is named '{name}'.");
        return matches[0];
    }

    public static void WritePose(CadEntity entity, CadMannequinPose pose, CadMannequinAngles angles)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(angles);
        entity.Kind = CadMannequin.Kind;
        entity.Mode = CadMannequinPoseNames.ToSchema(pose);
        var map = angles.ToDictionary();
        entity.Joints = map.Count == 0 ? null : map;
        entity.Height = CadMannequin.HeightOf(entity);
    }

    public static void ApplyPose(CadEntity entity, CadMannequinPose pose) =>
        WritePose(entity, pose, CadMannequinAngles.FromPreset(pose));

    public static void SetJoint(CadEntity entity, CadMannequinJoint joint, float degrees)
    {
        var angles = CadMannequinAngles.FromEntity(entity);
        angles[joint] = degrees;
        WritePose(entity, CadMannequin.PoseOf(entity), angles);
    }

    public static void Place(CadEntity entity, Vector3 ground, float? yawDegrees = null)
    {
        entity.Center = CadVec.From(ground);
        if (yawDegrees is { } yaw)
            entity.RotationY = yaw;
    }

    public static void SetHeight(CadEntity entity, float heightMeters) =>
        entity.Height = System.Math.Clamp(heightMeters, CadMannequin.MinHeightMeters, CadMannequin.MaxHeightMeters);

    /// <summary>
    /// Apply CLI or agent text such as <c>sit; leftKnee=95</c>.
    /// Query code should use <see cref="CadMannequinPose"/> and <see cref="CadMannequinJoint"/> instead.
    /// </summary>
    public static void ApplyText(CadEntity entity, string text)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        foreach (var raw in text.Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (CadMannequinPoseNames.TryParse(raw, out var pose))
            {
                ApplyPose(entity, pose);
                continue;
            }

            var eq = raw.IndexOf('=');
            if (eq <= 0)
                throw new ArgumentException($"Unknown mannequin assignment '{raw}'.");
            var key = raw[..eq].Trim();
            if (!CadMannequinJointNames.TryParse(key, out var joint))
                throw new ArgumentException($"Unknown mannequin joint '{key}'.");
            if (!float.TryParse(raw[(eq + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var degrees))
                throw new ArgumentException($"Joint '{key}' needs a numeric angle.");
            SetJoint(entity, joint, degrees);
        }
    }

    private static string NextName(CadDocument document, string prefix)
    {
        var n = 1;
        while (document.Entities.Any(entity =>
                   string.Equals(entity.Name, prefix + n, StringComparison.OrdinalIgnoreCase)))
            n++;
        return prefix + n;
    }

    private static void Touch(CadDocument document) =>
        document.ModifiedAt = DateTime.UtcNow.ToString("O");
}
