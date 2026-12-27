using System.Runtime.InteropServices;
using Novolis.Cad.Query;
using SkiaSharp;

namespace Novolis.Cad.Raylib;

/// <summary>Render one batch of named PNG views with one scene upload and lighting bake.</summary>
public static class CadStills
{
    /// <summary>Write each view to a same-named PNG beside the source textures.</summary>
    public static void Render(string folder, CadCyclesResources scene, IEnumerable<CadAreaLight> lights,
        IReadOnlyList<CadRenderView> views, int width, int height,
        IReadOnlyList<AmbientVolume>? volumes = null, int scale = 1)
    {
        if (views.Count == 0) return;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in views)
            if (string.IsNullOrWhiteSpace(view.Name) || view.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !names.Add(view.Name))
                throw new ArgumentException("Invalid or duplicate capture name: " + view.Name, nameof(views));

        Directory.CreateDirectory(folder);
        using var renderer = new CadGpuRenderer(scene, lights, folder, width, height, volumes, scale);
        using var image = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        int stride = checked(width * 4);
        var pixels = new byte[checked(stride * height)];
        foreach (var view in views)
        {
            renderer.Draw(view, pixels);
            for (int y = 0; y < height; y++)
                Marshal.Copy(pixels, (height - y - 1) * stride, image.GetPixels() + y * image.RowBytes, stride);
            image.NotifyPixelsChanged();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException(view.Name);
            using var output = File.Create(Path.Combine(folder, view.Name + ".png"));
            png.SaveTo(output);
        }
    }
}
