using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Default 1.80 m A-pose bind, scaled by stature. +Y up, facing +Z.</summary>
public static class CadMannequinBind
{
    public static Vector3[] Create(float heightMeters = CadMannequin.DefaultHeightMeters)
    {
        var height = System.Math.Clamp(heightMeters, CadMannequin.MinHeightMeters, CadMannequin.MaxHeightMeters);
        var s = height / CadMannequin.DefaultHeightMeters;
        var world = new Vector3[(int)CadMannequinPart.Count];

        void Set(CadMannequinPart part, float x, float y, float z) =>
            world[(int)part] = new Vector3(x * s, y * s, z * s);

        Set(CadMannequinPart.Hips, 0f, 0.92f, 0f);
        Set(CadMannequinPart.Spine, 0f, 1.08f, 0f);
        Set(CadMannequinPart.Chest, 0f, 1.30f, 0f);
        Set(CadMannequinPart.Neck, 0f, 1.48f, 0f);
        Set(CadMannequinPart.Head, 0f, 1.68f, 0f);

        Set(CadMannequinPart.LeftThigh, -0.09f, 0.88f, 0f);
        Set(CadMannequinPart.LeftShin, -0.09f, 0.48f, 0.01f);
        Set(CadMannequinPart.LeftFoot, -0.09f, 0.06f, 0.08f);
        Set(CadMannequinPart.RightThigh, 0.09f, 0.88f, 0f);
        Set(CadMannequinPart.RightShin, 0.09f, 0.48f, 0.01f);
        Set(CadMannequinPart.RightFoot, 0.09f, 0.06f, 0.08f);

        Set(CadMannequinPart.LeftShoulder, -0.16f, 1.36f, 0f);
        Set(CadMannequinPart.LeftUpperArm, -0.20f, 1.16f, 0.02f);
        Set(CadMannequinPart.LeftForearm, -0.22f, 0.92f, 0.04f);
        Set(CadMannequinPart.LeftHand, -0.23f, 0.72f, 0.05f);
        Set(CadMannequinPart.RightShoulder, 0.16f, 1.36f, 0f);
        Set(CadMannequinPart.RightUpperArm, 0.20f, 1.16f, 0.02f);
        Set(CadMannequinPart.RightForearm, 0.22f, 0.92f, 0.04f);
        Set(CadMannequinPart.RightHand, 0.23f, 0.72f, 0.05f);
        return world;
    }

    public static float Radius(CadMannequinPart part, float heightMeters)
    {
        var s = System.Math.Clamp(heightMeters, CadMannequin.MinHeightMeters, CadMannequin.MaxHeightMeters)
                / CadMannequin.DefaultHeightMeters;
        var radius = part switch
        {
            CadMannequinPart.Hips => 0.12f,
            CadMannequinPart.Spine => 0.12f,
            CadMannequinPart.Chest => 0.13f,
            CadMannequinPart.Neck => 0.055f,
            CadMannequinPart.Head => 0.12f,
            CadMannequinPart.LeftThigh or CadMannequinPart.RightThigh => 0.085f,
            CadMannequinPart.LeftShin or CadMannequinPart.RightShin => 0.065f,
            CadMannequinPart.LeftFoot or CadMannequinPart.RightFoot => 0.045f,
            CadMannequinPart.LeftShoulder or CadMannequinPart.RightShoulder => 0.07f,
            CadMannequinPart.LeftUpperArm or CadMannequinPart.RightUpperArm => 0.055f,
            CadMannequinPart.LeftForearm or CadMannequinPart.RightForearm => 0.045f,
            _ => 0.038f,
        };
        return radius * s;
    }
}
