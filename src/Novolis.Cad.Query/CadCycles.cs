using Novolis.Cad.Rendering;
using V = System.Numerics.Vector3;

namespace Novolis.Cad.Query;

/// <summary>Batch Cycles stills from Y-up CAD geometry. Workers share a scene description.</summary>
public static class CadCycles
{
  public static void Render(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, int width, int height, int samples)
    => Render(folder, solids, finish, lights, views, new RenderOptions(width, height, samples));

  public static void Render(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, RenderOptions options,
      Action<string>? ready = null, CancellationToken cancellation = default)
  {
    if (views.Count == 0 || views.Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != views.Count ||
    views.Any(v => string.IsNullOrWhiteSpace(v.Name) || v.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || v.Eye == v.Target || v.LensMm <= 0))
      throw new ArgumentException("Expected unique valid camera names and nondegenerate views.", nameof(views));
    folder = Directory.CreateDirectory(folder).FullName;
    static float[] XYZ(V v) => [v.X, v.Z, v.Y];
    var scene = new
    {
      lights = lights.Select(l => new object[] { XYZ(l.Eye), XYZ(l.Target), l.Watts, l.Width, l.Height, new[] { l.Tint.X, l.Tint.Y, l.Tint.Z } }),
      views = views.Select(v => new object[] { v.Name, XYZ(v.Eye), XYZ(v.Target), v.LensMm, v.FillWatts }),
      objects = solids.Select(o => new { n = o.Name, v = o.Vertices.Select(XYZ), ix = o.Indices, rgb = (int)o.Color.X << 16 | (int)o.Color.Y << 8 | (int)o.Color.Z, material = finish(o) })
    };
    CyclesBatch.Run(folder, options, scene, views.Select(v => v.Name).ToArray(), ready, cancellation);
  }

  /// <summary>Compare identical uncached batches with a repeated single-worker baseline.</summary>
  public static void Benchmark(string folder, IEnumerable<CadTourSolid> solids, Func<CadTourSolid, CadFinish> finish,
      IEnumerable<CadAreaLight> lights, IReadOnlyList<CadRenderView> views, RenderPreset preset = RenderPreset.Interactive)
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
      Render(folder, geometry, finish, rig, views, options);
      clock.Stop();
      var row = FormattableString.Invariant($"{device},{workers},{views.Count},{clock.Elapsed.TotalSeconds:F3}");
      Console.WriteLine("BENCH " + row);
      rows.Add(row);
      File.WriteAllLines(Path.Combine(folder, "timings.csv"), rows);
    }
  }
}
