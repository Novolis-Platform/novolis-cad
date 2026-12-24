namespace Novolis.Cad.Primitives;

/// <summary>One limited, writable value discovered on a CAD document.</summary>
public sealed class CadStateChannel
{
    public string Id { get; set; } = "";

    public CadStateKind Kind { get; set; }

    public Guid? EntityId { get; set; }

    public Guid? LayerId { get; set; }

    public int LeafIndex { get; set; }

    public CadMannequinJoint? Joint { get; set; }

    public CadColorChannel? ColorChannel { get; set; }

    public CadStateUnit Unit { get; set; } = CadStateUnit.Percent;

    public float Min { get; set; }

    public float Max { get; set; } = 100f;

    public float Value { get; set; }

    public CadMannequinPose[]? PoseChoices { get; set; }

    public float Clamp(float value) =>
        value < Min ? Min : value > Max ? Max : value;
}
