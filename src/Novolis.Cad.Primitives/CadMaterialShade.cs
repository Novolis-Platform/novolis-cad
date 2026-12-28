using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Shared viewport shade from a resolved CAD material.</summary>
public static class CadMaterialShade
{
    public static float[] Evaluate(
        CadResolvedMaterial material,
        Vector3 normal,
        Vector3 light,
        Vector3 view)
    {
        ArgumentNullException.ThrowIfNull(material);
        var albedo = Normalize(material.Albedo);
        var n = normal.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(normal);
        var l = light.LengthSquared() < 1e-12f ? Vector3.UnitY : Vector3.Normalize(light);
        var v = view.LengthSquared() < 1e-12f ? l : Vector3.Normalize(view);
        var nDotL = MathF.Max(0f, Vector3.Dot(n, l));
        var half = l + v;
        if (half.LengthSquared() < 1e-12f)
            half = l;
        else
            half = Vector3.Normalize(half);
        var nDotH = MathF.Max(0f, Vector3.Dot(n, half));
        var nDotV = MathF.Max(0f, Vector3.Dot(n, v));
        var roughness = System.Math.Clamp(material.Roughness, 0.04f, 1f);
        var metal = System.Math.Clamp(material.Metalness, 0f, 1f);
        var specPower = MathF.Max(4f, (1f - roughness) * (1f - roughness) * 160f);
        var spec = MathF.Pow(nDotH, specPower) * (0.10f + 1.15f * (1f - roughness));
        spec += material.Coat * MathF.Pow(nDotH, 48f) * 0.35f;
        var sheen = material.Sheen * MathF.Pow(1f - nDotV, 3f) * 0.25f;
        var ior = material.Ior < 1f ? 1.5f : material.Ior;
        var dielectric = MathF.Pow((ior - 1f) / (ior + 1f), 2f);
        spec *= 0.65f + 8f * dielectric;
        var diffuse = (0.32f + 0.68f * nDotL) * (1f - 0.72f * System.Math.Clamp(material.Transmission, 0f, 1f));
        var specR = albedo[0] * metal + (1f - metal);
        var specG = albedo[1] * metal + (1f - metal);
        var specB = albedo[2] * metal + (1f - metal);
        var emit = MathF.Max(0f, material.Emission);
        var metalKeep = 1f - metal * 0.22f;
        return
        [
            Saturate(albedo[0] * diffuse * metalKeep + spec * specR + sheen + emit * albedo[0]),
            Saturate(albedo[1] * diffuse * metalKeep + spec * specG + sheen + emit * albedo[1]),
            Saturate(albedo[2] * diffuse * metalKeep + spec * specB + sheen + emit * albedo[2]),
        ];
    }

    public static float[] Normalize(float[]? albedo)
    {
        if (albedo is not { Length: >= 3 })
            return [0.64f, 0.72f, 0.75f];
        var scale = albedo[0] > 1f || albedo[1] > 1f || albedo[2] > 1f ? 1f / 255f : 1f;
        return [Saturate(albedo[0] * scale), Saturate(albedo[1] * scale), Saturate(albedo[2] * scale)];
    }

    private static float Saturate(float value) => System.Math.Clamp(value, 0f, 1f);
}
