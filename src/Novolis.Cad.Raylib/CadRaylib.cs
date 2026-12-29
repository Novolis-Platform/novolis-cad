using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Rendering;

namespace Novolis.Cad.Raylib;

/// <summary>
/// Tessellates remaining CAD roots and writes Raylib stills or movies.
/// Same remaining-root path as Cycles; cameras, lamps, and bounce scale to the document.
/// </summary>
public static class CadRaylib
{
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Writes named PNG stills for a CAD document. Default views are iso, front, and top.
    /// Documents with spaces get one bounce volume unless <paramref name="volumes"/> is supplied.
    /// </summary>
    public static IReadOnlyList<string> RenderDocument(
        string folder,
        CadDocument document,
        RenderPreset preset = RenderPreset.Preview,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyList<string>? views = null,
        IReadOnlyList<CadRenderView>? cameras = null,
        IReadOnlyList<AmbientVolume>? volumes = null,
        RenderOptions? options = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(document);
        var prepared = Prepare(document, solidId, classification, solidIds, views, cameras, volumes);
        var quality = options ?? RenderOptions.For(preset);
        folder = Directory.CreateDirectory(folder).FullName;
        var scale = quality.Width <= 1920 ? 2 : 1;
        CadStills.Render(
            folder,
            prepared.Resources,
            prepared.Lights,
            prepared.Views,
            quality.Width,
            quality.Height,
            prepared.Volumes,
            scale);
        return prepared.Views.Select(view => Path.Combine(folder, view.Name + ".png")).ToArray();
    }

    /// <summary>Encodes an orbit, flyby, or walk movie. Width and height must be even for 4:2:0.</summary>
    public static string EncodeMove(
        string output,
        CadDocument document,
        string move,
        RenderPreset preset = RenderPreset.Preview,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyList<AmbientVolume>? volumes = null,
        int fps = 24,
        double seconds = 2,
        RenderOptions? options = null,
        IReadOnlyCollection<Guid>? solidIds = null,
        CancellationToken cancellation = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        if (seconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(seconds));

        var prepared = Prepare(document, solidId, classification, solidIds, views: null, cameras: null, volumes);
        var quality = options ?? RenderOptions.For(preset);
        if ((quality.Width & 1) != 0 || (quality.Height & 1) != 0)
            throw new ArgumentException("Video width and height must be even.");

        var frames = System.Math.Max(1, (int)System.Math.Round(fps * seconds));
        var cameras = CadCameraMoves.For(move, prepared.Resources.Solids, frames);
        var path = Path.GetFullPath(output);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var textureFolder = dir ?? Path.GetTempPath();
        CadStills.Release();
        using var renderer = new CadGpuRenderer(
            prepared.Resources,
            prepared.Lights,
            textureFolder,
            quality.Width,
            quality.Height,
            prepared.Volumes,
            scale: 1);
        CadVideo.Encode(renderer, path, fps, cameras.Length, i => cameras[i], cancellation);
        return path;
    }

    public static CadRenderView[] LoadCameras(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var root = doc.RootElement;
        JsonElement array = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("cameras", out var cameras) ? cameras
            : root.TryGetProperty("views", out var views) ? views
            : throw new InvalidDataException("Camera JSON must be an array or an object with cameras or views.");
        var loaded = array.Deserialize<CameraDto[]>(Json)
            ?? throw new InvalidDataException("Camera JSON contained no views.");
        if (loaded.Length == 0)
            throw new InvalidDataException("Camera JSON contained no views.");
        return loaded.Select(ToView).ToArray();
    }

    public static AmbientVolume[] LoadVolumes(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var root = doc.RootElement;
        JsonElement array = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("volumes", out var volumes) ? volumes
            : throw new InvalidDataException("Ambient JSON must be an array or an object with volumes.");
        var loaded = array.Deserialize<VolumeDto[]>(Json)
            ?? throw new InvalidDataException("Ambient JSON contained no volumes.");
        if (loaded.Length > 16)
            throw new ArgumentOutOfRangeException(nameof(path), "Raylib accepts at most 16 ambient volumes.");
        return loaded.Select(ToVolume).ToArray();
    }

    /// <summary>One bounce box covering a document that already has spaces. Parts stay unboxed.</summary>
    public static AmbientVolume[] DefaultVolumes(CadDocument document, IReadOnlyList<CadTourSolid> solids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(solids);
        if (!document.Entities.Any(entity => CadEntityKinds.Is(entity, CadEntityKind.Space)))
            return [];
        var (min, max, center, size) = CadStillRig.Bounds(solids);
        var half = (max - min) * 0.5f + new Vector3(0.15f);
        var irradiance = size > 8f
            ? new Vector3(0.12f, 0.12f, 0.11f)
            : new Vector3(0.18f, 0.17f, 0.16f);
        return [new AmbientVolume(center, half, irradiance)];
    }

    internal static PreparedScene Prepare(
        CadDocument document,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds,
        IReadOnlyList<string>? views,
        IReadOnlyList<CadRenderView>? cameras,
        IReadOnlyList<AmbientVolume>? volumes)
    {
        var solids = CadTourSolids.Remaining(document, solidId, classification, solidIds);
        if (solids.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");

        var resources = CadCyclesResources.Translate(document, solids);
        var lights = resources.Lights.Where(light => light.Watts > 0).ToArray();
        if (lights.Length == 0)
            lights = CadStillRig.DefaultLights(resources.Solids);

        CadRenderView[] camerasResolved = cameras is { Count: > 0 }
            ? cameras.ToArray()
            : CadStillRig.DefaultViews(resources.Solids, views);
        var bounce = volumes ?? DefaultVolumes(document, resources.Solids);
        return new PreparedScene(resources, lights, camerasResolved, bounce);
    }

    static CadRenderView ToView(CameraDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Name))
            throw new InvalidDataException("Each camera needs a name.");
        var eye = Vec(dto.Eye, "eye");
        var target = Vec(dto.Target, "target");
        if (eye == target)
            throw new InvalidDataException($"Camera '{dto.Name}' eye collapsed onto the target.");
        var lens = dto.LensMm <= 0 ? 35 : dto.LensMm;
        return new CadRenderView(dto.Name.Trim(), eye, target, lens, dto.FillWatts);
    }

    static AmbientVolume ToVolume(VolumeDto dto) =>
        new(Vec(dto.Center, "center"), Vec(dto.Half, "half"), Vec(dto.Irradiance, "irradiance"));

    static Vector3 Vec(float[]? values, string field)
    {
        if (values is not { Length: >= 3 })
            throw new InvalidDataException($"Expected {field} as [x, y, z].");
        return new Vector3(values[0], values[1], values[2]);
    }

    internal sealed record PreparedScene(
        CadCyclesResources Resources,
        CadAreaLight[] Lights,
        CadRenderView[] Views,
        IReadOnlyList<AmbientVolume> Volumes);

    sealed class CameraDto
    {
        public string Name { get; set; } = "";
        public float[]? Eye { get; set; }
        public float[]? Target { get; set; }
        public double LensMm { get; set; } = 35;
        public double FillWatts { get; set; }
    }

    sealed class VolumeDto
    {
        public float[]? Center { get; set; }
        public float[]? Half { get; set; }
        public float[]? Irradiance { get; set; }
    }
}
