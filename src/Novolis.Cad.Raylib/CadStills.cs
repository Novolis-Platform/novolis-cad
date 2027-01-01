using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Novolis.Cad.Query;
using SkiaSharp;
using V = System.Numerics.Vector3;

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
        var lamps = lights as CadAreaLight[] ?? lights.ToArray();
        lock (CacheGate)
        {
            var renderer = Session(scene, lamps, folder, width, height, volumes, scale);
            renderer.BindContext();
            try
            {
                using var image0 = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
                using var image1 = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque);
                int stride = checked(width * 4);
                var pixels0 = new byte[checked(stride * height)];
                var pixels1 = new byte[checked(stride * height)];
                Task? encode = null;
                int slot = 0;
                foreach (var view in views)
                {
                    var pixels = slot == 0 ? pixels0 : pixels1;
                    var image = slot == 0 ? image0 : image1;
                    renderer.Draw(view, pixels);
                    for (int y = 0; y < height; y++)
                        Marshal.Copy(pixels, (height - y - 1) * stride, image.GetPixels() + y * image.RowBytes, stride);
                    image.NotifyPixelsChanged();
                    encode?.GetAwaiter().GetResult();
                    var name = view.Name;
                    var captured = image;
                    encode = Task.Run(() =>
                    {
                        using var png = captured.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException(name);
                        using var output = File.Create(Path.Combine(folder, name + ".png"));
                        png.SaveTo(output);
                    });
                    slot ^= 1;
                }
                encode?.GetAwaiter().GetResult();
            }
            finally
            {
                renderer.ReleaseContext();
            }
        }
    }

    static readonly object CacheGate = new();
    static CadGpuRenderer? cached;
    static int cachedWidth, cachedHeight, cachedScale;
    static string? cachedScene;

    static CadGpuRenderer Session(CadCyclesResources scene, CadAreaLight[] lights, string folder,
        int width, int height, IReadOnlyList<AmbientVolume>? volumes, int scale)
    {
        var key = SceneKey(scene, lights, folder, volumes);
        if (cached != null && cachedWidth == width && cachedHeight == height && cachedScale == scale)
        {
            cached.BindContext();
            if (!string.Equals(cachedScene, key, StringComparison.Ordinal))
            {
                cached.Reload(scene, lights, folder, volumes);
                cachedScene = key;
            }

            return cached;
        }

        cached?.Dispose();
        cached = new CadGpuRenderer(scene, lights, folder, width, height, volumes, scale);
        cachedWidth = width;
        cachedHeight = height;
        cachedScale = scale;
        cachedScene = key;
        return cached;
    }

    static string SceneKey(
        CadCyclesResources scene,
        CadAreaLight[] lights,
        string folder,
        IReadOnlyList<AmbientVolume>? volumes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(folder)));
        foreach (var solid in scene.Solids)
        {
            hash.AppendData(solid.EntityId.ToByteArray());
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(solid.Name));
            hash.AppendData(MemoryMarshal.AsBytes(solid.Vertices.AsSpan()));
            hash.AppendData(MemoryMarshal.AsBytes(solid.Indices.AsSpan()));
            Append(hash, solid.Color);
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(CadFingerprints.Of(scene.Finish(solid))));
        }

        hash.AppendData(BitConverter.GetBytes(scene.Environment.SunIrradiance));
        hash.AppendData(BitConverter.GetBytes(scene.Environment.SkyStrength));
        Append(hash, scene.Environment.ResolveSunDirection());
        Append(hash, scene.Environment.ResolveSkyColor());

        foreach (var light in lights)
        {
            Append(hash, light.Eye);
            Append(hash, light.Target);
            Append(hash, light.Tint);
            hash.AppendData(BitConverter.GetBytes(light.Watts));
            hash.AppendData(BitConverter.GetBytes(light.Width));
            hash.AppendData(BitConverter.GetBytes(light.Height));
        }

        if (volumes is not null)
        {
            foreach (var volume in volumes)
            {
                Append(hash, volume.Center);
                Append(hash, volume.Half);
                Append(hash, volume.Irradiance);
            }
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    static void Append(IncrementalHash hash, V value) =>
        hash.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref value, 1)));

    /// <summary>Drop the process-wide renderer so a later movie capture can open its own context.</summary>
    public static void Release()
    {
        lock (CacheGate)
        {
            cached?.Dispose();
            cached = null;
            cachedWidth = cachedHeight = cachedScale = 0;
            cachedScene = null;
        }
    }
}
