namespace Novolis.Cad.Primitives;

/// <summary>Parent links for the simplified mannequin parts.</summary>
public static class CadMannequinHierarchy
{
    private static readonly sbyte[] Parents =
    [
        -1, // Hips
        0,  // Spine
        1,  // Chest
        2,  // Neck
        3,  // Head
        0,  // LeftThigh
        5,  // LeftShin
        6,  // LeftFoot
        0,  // RightThigh
        8,  // RightShin
        9,  // RightFoot
        2,  // LeftShoulder
        11, // LeftUpperArm
        12, // LeftForearm
        13, // LeftHand
        2,  // RightShoulder
        15, // RightUpperArm
        16, // RightForearm
        17, // RightHand
    ];

    public static int Parent(CadMannequinPart part) => Parents[(int)part];

    public static CadMannequinPart? ParentPart(CadMannequinPart part)
    {
        var parent = Parent(part);
        return parent < 0 ? null : (CadMannequinPart)parent;
    }
}
