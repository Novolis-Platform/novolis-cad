using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;
using Novolis.Cad.Rendering;

namespace Novolis.Cad.Raylib;

/// <summary>
/// Tessellates remaining CAD roots and writes Raylib stills or movies.
/// Same remaining-root path as Cycles; cameras, lamps, and sun/sky come from the CAD document.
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
    /// Loads a CAD file, tessellates remaining solids once, and writes one still
    /// per sibling camera. Default output is <c>&lt;model-name&gt;-stills</c> beside the document.
    /// Default quality is <see cref="RenderPreset.Standard"/>.
    /// </summary>
    public static IReadOnlyList<string> Render(
        string cadPath,
        RenderOptions? config = null,
        string? output = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        cadPath = Path.GetFullPath(cadPath);
        if (!File.Exists(cadPath))
            throw new FileNotFoundException("CAD document is missing.", cadPath);

        var document = CadScene.Load(cadPath);
        var folder = string.IsNullOrWhiteSpace(output)
            ? Path.Combine(
                Path.GetDirectoryName(cadPath)!,
                Path.GetFileNameWithoutExtension(cadPath) + "-stills")
            : Path.GetFullPath(output);
        return RenderDocument(folder, document, options: config ?? RenderOptions.For(RenderPreset.Standard));
    }

    /// <summary>
    /// Writes named PNG stills for a CAD document. The scene is uploaded once, then each
    /// camera only changes pose. Sibling <c>&lt;model-name&gt;.cameras.json</c> cameras are
    /// used when present. An empty sibling list writes nothing. Default views are iso, front, and top.
    /// Caller-supplied bounce volumes stay optional. Default volumes are empty.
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
        IReadOnlyCollection<Guid>? solidIds = null,
        string? group = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(document);
        if (cameras is not { Count: > 0 } && CadCameras.EmptySibling(document) &&
            string.IsNullOrWhiteSpace(group) && (views is null || views.Count == 0 || CadCamerasFile.IsAll(views)))
            return [];
        var prepared = Prepare(document, solidId, classification, solidIds, views, cameras, volumes, group);
        if (prepared.Views.Length == 0)
            return [];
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

        var prepared = Prepare(document, solidId, classification, solidIds, views: null, cameras: null, volumes, namedStills: false);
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
        var loaded = CadCameras.Load(path);
        if (loaded.Length == 0)
            throw new InvalidDataException("Camera JSON contained no views.");
        return loaded;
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

    /// <summary>Default bounce volumes are empty. Indirect light comes from fixtures, emission, and sun/sky.</summary>
    public static AmbientVolume[] DefaultVolumes(CadDocument document, IReadOnlyList<CadTourSolid> solids)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(solids);
        return [];
    }

    /// <summary>Tessellates remaining solids and binds publication lights, cameras, and bounce volumes.</summary>
    public static PreparedScene Prepare(
        CadDocument document,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds,
        IReadOnlyList<string>? views,
        IReadOnlyList<CadRenderView>? cameras,
        IReadOnlyList<AmbientVolume>? volumes,
        string? group = null,
        bool namedStills = true)
    {
        var solids = CadTourSolids.Remaining(document, solidId, classification, solidIds);
        if (solids.Count == 0)
            throw new InvalidOperationException("Document has no drawable mesh.");

        var resources = CadCyclesResources.Translate(document, solids);
        var lights = resources.Lights.Where(light => light.Watts > 0).ToArray();

        var camerasResolved = namedStills
            ? CadCameras.Resolve(document, resources.Solids, cameras, views, group)
            : CadStillRig.DefaultViews(resources.Solids, views);
        var bounce = volumes ?? DefaultVolumes(document, resources.Solids);
        return new PreparedScene(resources, lights, camerasResolved, bounce);
    }

    static AmbientVolume ToVolume(VolumeDto dto) =>
        new(Vec(dto.Center, "center"), Vec(dto.Half, "half"), Vec(dto.Irradiance, "irradiance"));

    static Vector3 Vec(float[]? values, string field)
    {
        if (values is not { Length: >= 3 })
            throw new InvalidDataException($"Expected {field} as [x, y, z].");
        return new Vector3(values[0], values[1], values[2]);
    }

    public sealed record PreparedScene(
        CadCyclesResources Resources,
        CadAreaLight[] Lights,
        CadRenderView[] Views,
        IReadOnlyList<AmbientVolume> Volumes);

    sealed class VolumeDto
    {
        public float[]? Center { get; set; }
        public float[]? Half { get; set; }
        public float[]? Irradiance { get; set; }
    }
}
