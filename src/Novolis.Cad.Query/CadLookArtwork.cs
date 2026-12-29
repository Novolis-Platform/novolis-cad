using Novolis.Cad.Primitives;
using SkiaSharp;

namespace Novolis.Cad.Query;

/// <summary>Built-in and file artwork for face decals.</summary>
public static class CadLookArtwork
{
    public static readonly string[] BuiltIn = ["warning-stripe", "bootprint", "scorch", "sticker"];

    public static SKBitmap Load(string artwork, string? documentDirectory = null) =>
        Load(artwork, documentDirectory, catalog: null);

    public static SKBitmap Load(CadDocument document, string artwork)
    {
        ArgumentNullException.ThrowIfNull(document);
        var library = CadMaterialLibrary.For(document);
        return Load(artwork, library.DocumentDirectory, library.Shapes.Decals);
    }

    public static SKBitmap Load(
        string artwork,
        string? documentDirectory,
        IReadOnlyList<CadCatalogDecal>? catalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artwork);
        var name = artwork.Trim();
        if (IsBuiltIn(name))
            return DrawBuiltIn(name);

        if (catalog is not null)
        {
            foreach (var item in catalog)
            {
                if (!string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrWhiteSpace(item.Artwork))
                    name = item.Artwork.Trim();
                break;
            }

            if (IsBuiltIn(name))
                return DrawBuiltIn(name);
        }

        var path = Path.IsPathRooted(name)
            ? name
            : Path.Combine(documentDirectory ?? ".", name);
        if (!File.Exists(path))
            return Missing();
        return SKBitmap.Decode(path) ?? Missing();
    }

    public static bool IsBuiltIn(string artwork) =>
        BuiltIn.Any(name => string.Equals(name, artwork, StringComparison.OrdinalIgnoreCase));

    private static SKBitmap Missing()
    {
        var bitmap = new SKBitmap(1, 1, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(SKColors.Transparent);
        return bitmap;
    }

    private static SKBitmap DrawBuiltIn(string name)
    {
        var bitmap = new SKBitmap(256, 256, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        switch (name.Trim().ToLowerInvariant())
        {
            case "warning-stripe":
                DrawWarning(canvas);
                break;
            case "bootprint":
                DrawBoot(canvas);
                break;
            case "scorch":
                DrawScorch(canvas);
                break;
            default:
                DrawSticker(canvas);
                break;
        }

        return bitmap;
    }

    private static void DrawWarning(SKCanvas canvas)
    {
        using var yellow = new SKPaint { Color = new SKColor(237, 189, 31), IsAntialias = true };
        using var black = new SKPaint { Color = new SKColor(18, 18, 18), IsAntialias = true };
        canvas.DrawRect(0, 0, 256, 256, yellow);
        for (var x = -256; x < 320; x += 48)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(x, 256);
            builder.LineTo(x + 28, 256);
            builder.LineTo(x + 284, 0);
            builder.LineTo(x + 256, 0);
            builder.Close();
            using var path = builder.Detach();
            canvas.DrawPath(path, black);
        }
    }

    private static void DrawBoot(SKCanvas canvas)
    {
        using var ink = new SKPaint { Color = new SKColor(28, 24, 20, 210), IsAntialias = true };
        canvas.DrawOval(new SKRect(78, 36, 178, 150), ink);
        canvas.DrawRoundRect(new SKRect(70, 138, 186, 214), 18, 18, ink);
    }

    private static void DrawScorch(SKCanvas canvas)
    {
        using var outer = new SKPaint { Color = new SKColor(42, 28, 18, 90), IsAntialias = true };
        using var inner = new SKPaint { Color = new SKColor(18, 12, 10, 170), IsAntialias = true };
        canvas.DrawOval(new SKRect(28, 40, 228, 220), outer);
        canvas.DrawOval(new SKRect(78, 86, 176, 176), inner);
    }

    private static void DrawSticker(SKCanvas canvas)
    {
        using var fill = new SKPaint { Color = new SKColor(46, 122, 196), IsAntialias = true };
        using var rim = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 10 };
        canvas.DrawCircle(128, 128, 96, fill);
        canvas.DrawCircle(128, 128, 96, rim);
    }
}
