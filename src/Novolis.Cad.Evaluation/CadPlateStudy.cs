namespace Novolis.Cad.Evaluation;

/// <summary>
/// Simply supported rectangular plate under uniform pressure (Navier series).
/// Screening only: not a contact finite-element analysis.
/// </summary>
public static class CadPlateStudy
{
    public const float SteelModulusPa = 200e9f;
    public const float Poisson = 0.30f;

    public static CadPlateResult Solve(float spanA, float spanB, float thickness, float pressurePa, int terms = 19)
    {
        if (spanA <= 0f || spanB <= 0f || thickness <= 0f)
            throw new ArgumentOutOfRangeException(nameof(spanA), "Plate spans and thickness must be positive.");

        var d = SteelModulusPa * thickness * thickness * thickness / (12f * (1f - Poisson * Poisson));
        var wMax = 0f;
        var stressMax = 0f;
        const int samples = 21;
        for (var ix = 0; ix < samples; ix++)
        for (var iy = 0; iy < samples; iy++)
        {
            var sample = Sample(spanA, spanB, thickness, pressurePa, spanA * ix / (samples - 1), spanB * iy / (samples - 1), terms);
            wMax = MathF.Max(wMax, sample.DeflectionM);
            stressMax = MathF.Max(stressMax, sample.StressMPa);
        }

        return new CadPlateResult(spanA, spanB, thickness, pressurePa, wMax, stressMax, wMax * 0.15f);
    }

    public static CadPlateSample Sample(float spanA, float spanB, float thickness, float pressurePa, float x, float y, int terms = 19)
    {
        if (spanA <= 0f || spanB <= 0f || thickness <= 0f)
            throw new ArgumentOutOfRangeException(nameof(spanA), "Plate spans and thickness must be positive.");

        x = System.Math.Clamp(x, 0f, spanA);
        y = System.Math.Clamp(y, 0f, spanB);
        var d = SteelModulusPa * thickness * thickness * thickness / (12f * (1f - Poisson * Poisson));
        var w = 0f;
        var mx = 0f;
        var my = 0f;
        for (var m = 1; m <= terms; m += 2)
        for (var n = 1; n <= terms; n += 2)
        {
            var pmn = 16f * pressurePa / (MathF.PI * MathF.PI * m * n);
            var alpha = m * MathF.PI / spanA;
            var beta = n * MathF.PI / spanB;
            var denom = d * MathF.Pow(alpha * alpha + beta * beta, 2f);
            var wmn = pmn / denom;
            var s = MathF.Sin(alpha * x) * MathF.Sin(beta * y);
            w += wmn * s;
            mx += d * wmn * (alpha * alpha + Poisson * beta * beta) * s;
            my += d * wmn * (beta * beta + Poisson * alpha * alpha) * s;
        }

        var stress = 6f * MathF.Max(MathF.Abs(mx), MathF.Abs(my)) / (thickness * thickness) / 1_000_000f;
        return new CadPlateSample(MathF.Abs(w), stress);
    }

    /// <summary>
    /// Cantilever beam under uniform pressure. Length is the free span from the support.
    /// Screening only: not a contact finite-element analysis.
    /// </summary>
    public static CadCantileverResult Cantilever(float length, float width, float thickness, float pressurePa)
    {
        if (length <= 0f || width <= 0f || thickness <= 0f)
            throw new ArgumentOutOfRangeException(nameof(length), "Cantilever length, width, and thickness must be positive.");

        var inertia = width * thickness * thickness * thickness / 12f;
        var loadPerM = pressurePa * width;
        var deflection = loadPerM * length * length * length * length / (8f * SteelModulusPa * inertia);
        var moment = loadPerM * length * length * 0.5f;
        var stressMPa = moment * (thickness * 0.5f) / inertia / 1_000_000f;
        return new CadCantileverResult(length, width, thickness, pressurePa, deflection, stressMPa);
    }
}
