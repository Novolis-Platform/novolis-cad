namespace Novolis.Cad.Dxf;

internal static class DxfOpeningKinds
{
    internal static string Classify(float clearWidthMeters, string? layerHint)
    {
        if (!string.IsNullOrEmpty(layerHint))
        {
            if (layerHint.Contains("GLAZ", StringComparison.OrdinalIgnoreCase)
                || layerHint.Contains("WINDOW", StringComparison.OrdinalIgnoreCase))
                return "window";
            if (layerHint.Contains("DOOR", StringComparison.OrdinalIgnoreCase))
                return "door";
        }

        return clearWidthMeters < 1.05f ? "door" : "window";
    }
}