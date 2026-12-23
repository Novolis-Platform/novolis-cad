using System.Numerics;
using Novolis.Cad.Rendering;

namespace Novolis.Cad.Query;

/// <summary>Default cameras and area lights scaled to a CAD stills subject.</summary>
public static class CadStillRig
{
    public static (Vector3 Min, Vector3 Max, Vector3 Center, float Size) Bounds(IReadOnlyList<CadTourSolid> solids)
    {
        ArgumentNullException.ThrowIfNull(solids);
        if (solids.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");

        var min = solids[0].Vertices[0];
        var max = min;
        foreach (var solid in solids)
        {
            foreach (var vertex in solid.Vertices)
            {
                min = Vector3.Min(min, vertex);
                max = Vector3.Max(max, vertex);
            }
        }

        var size = MathF.Max((max - min).Length(), 0.02f);
        return (min, max, (min + max) * 0.5f, size);
    }

    public static CadRenderView[] DefaultViews(IReadOnlyList<CadTourSolid> solids, IReadOnlyList<string>? names = null)
    {
        var (_, _, center, size) = Bounds(solids);
        var distance = MathF.Max(0.12f, size * 1.8f);
        var fill = size < 1f ? 1.0 : System.Math.Max(1.0, size * 1.5);
        var wanted = names is { Count: > 0 } ? names : ["iso", "front", "top"];
        return wanted.Select(name => View(name, center, distance, fill)).ToArray();
    }

    public static CadAreaLight[] DefaultLights(IReadOnlyList<CadTourSolid> solids)
    {
        var (_, _, center, size) = Bounds(solids);
        var span = MathF.Max(size, 0.05f);
        var watts = System.Math.Clamp(span * span * 80.0, 3.0, 8000.0);
        var lamp = MathF.Max(span * 0.8f, 0.08f);
        var lift = MathF.Max(span * 0.9f, 0.08f);
        return
        [
            new(
                center + new Vector3(span * 1.1f, lift, -span * 1.2f),
                center,
                watts,
                lamp,
                lamp,
                new Vector3(1f, 0.98f, 0.94f)),
            new(
                center + new Vector3(-span * 1.3f, lift * 0.7f, span * 0.6f),
                center,
                watts * 0.35,
                lamp * 1.2f,
                lamp * 0.7f,
                new Vector3(0.95f, 0.97f, 1f)),
        ];
    }

    public static CadFinish DefaultFinish(CadTourSolid _) => new(Metallic: .35, Roughness: .40);

    public static RenderPreset ParsePreset(string? preset)
    {
        var text = string.IsNullOrWhiteSpace(preset) ? "preview" : preset.Trim();
        if (Enum.TryParse<RenderPreset>(text, ignoreCase: true, out var parsed))
            return parsed;
        throw new ArgumentException("Preset must be preview, interactive, standard, cinematic, or hero.");
    }

    private static CadRenderView View(string name, Vector3 center, float distance, double fill)
    {
        var key = name.Trim().ToLowerInvariant();
        var eye = key switch
        {
            "iso" => center + Vector3.Normalize(new Vector3(1f, 0.72f, -1f)) * distance,
            "front" => center + new Vector3(0f, distance * 0.08f, -distance),
            "back" => center + new Vector3(0f, distance * 0.08f, distance),
            "right" => center + new Vector3(distance, distance * 0.08f, 0f),
            "left" => center + new Vector3(-distance, distance * 0.08f, 0f),
            "top" => center + new Vector3(0f, distance, -distance * 0.02f),
            "bottom" => center + new Vector3(0f, -distance, -distance * 0.02f),
            _ => throw new ArgumentException("Views must be iso, front, back, left, right, top, or bottom."),
        };
        if (eye == center)
            throw new InvalidOperationException("Camera eye collapsed onto the subject.");
        return new CadRenderView(key, eye, center, 35, fill);
    }
}
