using Novolis.Cad.Primitives;
using Novolis.Cad.Rendering;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>Batch Cycles stills from Y-up CAD geometry. Workers share a scene description.</summary>
public static class CadCycles
{
  public static void Render(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, int width, int height, int samples)
    => Render(folder, solids, finish, lights, views, new RenderOptions(width, height, samples));

  /// <summary>
  /// Loads a CAD file, tessellates remaining solids once, and writes one Cycles still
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
  /// Tessellates remaining roots once, lights the subject from CAD fixtures and sun/sky, and writes one Cycles still per camera.
  /// Sibling cameras are used when present. Default views are iso, front, and top. Default preset is Preview.
  /// An empty sibling camera list writes nothing.
  /// </summary>
  public static IReadOnlyList<string> RenderDocument(
      string folder,
      CadDocument document,
      RenderPreset preset = RenderPreset.Preview,
      Guid? solidId = null,
      CadClassificationFilter? classification = null,
      IReadOnlyList<string>? views = null,
      RenderOptions? options = null,
      Action<string>? ready = null,
      CancellationToken cancellation = default,
      IReadOnlyCollection<Guid>? solidIds = null,
      IReadOnlyList<CadRenderView>? cameras = null,
      string? group = null)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(folder);
    ArgumentNullException.ThrowIfNull(document);
    if (cameras is not { Count: > 0 } && CadCameras.EmptySibling(document) &&
        string.IsNullOrWhiteSpace(group) && (views is null || views.Count == 0 || CadCamerasFile.IsAll(views)))
      return [];

    var resources = CadCyclesResources.Translate(
        document,
        CadTourSolids.Remaining(document, solidId, classification, solidIds));
    if (resources.Solids.Count == 0)
      throw new InvalidOperationException("Document has no drawable mesh.");

    var resolved = CadCameras.Resolve(document, resources.Solids, cameras, views, group);
    if (resolved.Length == 0)
      return [];
    var lights = resources.Lights;
    var quality = options ?? RenderOptions.For(preset);
    quality = quality with { CacheDirectory = quality.CacheDirectory ?? Path.Combine(folder, "cache") };
    Render(folder, resources.Solids, resources.Finish, lights, resolved, quality, ready, cancellation, resources.Environment);
    return resolved.Select(view => Path.Combine(Path.GetFullPath(folder), view.Name + ".png")).ToArray();
  }

  /// <summary>Renders posed or tessellated solids with finishes and lamps translated from the CAD document.</summary>
  public static void Render(
      string folder,
      CadDocument document,
      IEnumerable<CadTourSolid> solids,
      IReadOnlyList<CadRenderView> views,
      RenderOptions options,
      Func<CadTourSolid, CadFinish?>? overlay = null,
      IEnumerable<CadAreaLight>? environment = null,
      Action<string>? ready = null,
      CancellationToken cancellation = default)
  {
    ArgumentNullException.ThrowIfNull(document);
    var resources = CadCyclesResources.Translate(document, solids, overlay);
    var lights = environment is null ? resources.Lights : resources.Lights.Concat(environment);
    Render(folder, resources.Solids, resources.Finish, lights, views, options, ready, cancellation, resources.Environment);
  }

  public static void Render(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, RenderOptions options,
      Action<string>? ready = null, CancellationToken cancellation = default,
      CadEnvironment? environment = null)
  {
    if (views.Count == 0 || views.Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != views.Count ||
    views.Any(v => string.IsNullOrWhiteSpace(v.Name) || v.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || v.Eye == v.Target || v.LensMm <= 0))
      throw new ArgumentException("Expected unique valid camera names and nondegenerate views.", nameof(views));
    folder = Directory.CreateDirectory(folder).FullName;
    // Y-up CAD to Z-up Blender is a rotation. [X,Z,Y] is a reflection and points the camera at the opposite side.
    static float[] XYZ(V v) => [v.X, -v.Z, v.Y];
    var geometry = solids as CadTourSolid[] ?? solids.ToArray();
    var rig = lights as CadAreaLight[] ?? lights.ToArray();
    var keep = new CadRenderKeep[views.Count];
    Parallel.For(0, views.Count, i =>
    {
      var (width, height) = CadCameras.FrameSize(views[i], options.Width, options.Height);
      keep[i] = options.Cull
        ? CadRenderCull.ForView(geometry, rig, views[i], width, height)
        : new CadRenderKeep(Enumerable.Range(0, geometry.Length).ToArray(), Enumerable.Range(0, rig.Length).ToArray());
    });
    var objectMap = Map(keep.SelectMany(item => item.Objects), geometry.Length);
    var lightMap = Map(keep.SelectMany(item => item.Lights), rig.Length);
    foreach (var (view, item) in views.Zip(keep))
      Console.WriteLine($"CAD_CULL {view.Name} {item.Objects.Length}/{geometry.Length} {item.Lights.Length}/{rig.Length}");
    var scene = new
    {
      lights = lightMap.Order.Select(i => rig[i]).Select(l => new object[] { XYZ(l.Eye), XYZ(l.Target), l.Watts, l.Width, l.Height, new[] { l.Tint.X, l.Tint.Y, l.Tint.Z } }),
      views = views.Select(v => new object[]
      {
        v.Name, XYZ(v.Eye), XYZ(v.Target), v.LensMm, 0d,
        v.Near ?? 0.025, v.Far ?? 0, v.Up is { } up ? XYZ(up) : Array.Empty<float>(),
        v.Aspect ?? 0,
      }),
      objects = objectMap.Order.Select(i => geometry[i]).Select(o => new { n = o.Name, v = o.Vertices.Select(XYZ), ix = o.Indices, rgb = (int)o.Color.X << 16 | (int)o.Color.Y << 8 | (int)o.Color.Z, material = finish(o) }),
      keep = keep.Select(item => item.Objects.Select(i => objectMap.Index[i]).ToArray()).ToArray(),
      lightKeep = keep.Select(item => item.Lights.Select(i => lightMap.Index[i]).ToArray()).ToArray(),
      environment = PackEnvironment(environment ?? CadEnvironment.CreateDefault()),
    };
    CyclesBatch.Run(folder, options, scene, views.Select(v => v.Name).ToArray(), ready, cancellation);
  }

  static (int[] Order, int[] Index) Map(IEnumerable<int> used, int count)
  {
    var order = used.Distinct().Order().ToArray();
    var index = Enumerable.Repeat(-1, count).ToArray();
    for (int i = 0; i < order.Length; i++) index[order[i]] = i;
    return (order, index);
  }

  static object PackEnvironment(CadEnvironment environment)
  {
    var sun = environment.ResolveSunDirection();
    var sky = environment.ResolveSkyColor();
    return new
    {
      sunDirection = new[] { sun.X, -sun.Z, sun.Y },
      sunIrradiance = environment.SunIrradiance,
      skyColor = new[] { sky.X, sky.Y, sky.Z },
      skyStrength = environment.SkyStrength,
    };
  }

  public static void Benchmark(string folder, CadDocument document, IEnumerable<CadTourSolid> solids,
      IReadOnlyList<CadRenderView> views, RenderPreset preset = RenderPreset.Interactive,
      Func<CadTourSolid, CadFinish?>? overlay = null)
  {
    var resources = CadCyclesResources.Translate(document, solids, overlay);
    Benchmark(folder, resources.Solids, resources.Finish, resources.Lights, views, preset, resources.Environment);
  }

  /// <summary>Compare identical uncached batches with a repeated single-worker baseline.</summary>
  public static void Benchmark(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, RenderPreset preset = RenderPreset.Interactive,
      CadEnvironment? environment = null)
  {
    if (views.Count < 2) throw new ArgumentException("Use at least two benchmark views.", nameof(views));
    var geometry = solids.ToArray();
    var rig = lights.ToArray();
    var rows = new List<string> { "device,workers,frames,seconds" };
    var trials = new[] { (RenderDevice.Optix, 1), (RenderDevice.Optix, 2), (RenderDevice.Hybrid, 1), (RenderDevice.Optix, 1) };
    foreach (var (device, workers) in trials)
    {
      var options = RenderOptions.For(preset) with { Device = device, Workers = workers };
      var clock = System.Diagnostics.Stopwatch.StartNew();
      Render(folder, geometry, finish, rig, views, options, environment: environment);
      clock.Stop();
      var row = FormattableString.Invariant($"{device},{workers},{views.Count},{clock.Elapsed.TotalSeconds:F3}");
      Console.WriteLine("BENCH " + row);
      rows.Add(row);
      File.WriteAllLines(Path.Combine(folder, "timings.csv"), rows);
    }
  }
}
