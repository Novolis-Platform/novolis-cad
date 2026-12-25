using System.Diagnostics;
using System.Runtime.InteropServices;
using Novolis.Cad.Primitives;
using SkiaSharp;
using V = System.Numerics.Vector3;
using static System.MathF;


namespace Novolis.Cad.Query;

public static class CadWalkthrough
{
  public static List<CadTourSolid> Scene(CadDocument doc, Func<CadEntity, V[], bool> include)
  {
    var library = CadMaterialLibrary.For(doc);
    return Scene(doc, (entity, vertices) =>
    {
      if (!include(entity, vertices))
        return null;
      var albedo = library.Resolve(entity).Albedo;
      int Channel(float value) => (int)System.Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
      return Channel(albedo[0]) << 16 | Channel(albedo[1]) << 8 | Channel(albedo[2]);
    });
  }

  public static List<CadTourSolid> Scene(CadDocument doc, Func<CadEntity, V[], int?> style)
  {
    var entities = doc.Entities.ToDictionary(e => e.Id);
    var phys = Novolis.Cad.Evaluation.StaticColliders.Build(doc);
    var meshes = phys.Meshes.ToDictionary(m => m.Id);
    V Vec(float[] a) => new(a[0], a[1], a[2]);
    var built = new CadTourSolid?[phys.Colliders.Count];
    Parallel.For(0, phys.Colliders.Count, i =>
    {
      var c = phys.Colliders[i];
      if (c.EntityId is not Guid id || !entities.TryGetValue(id, out var e)) return;
      V[] v; int[] ix;
      if (c.MeshId is Guid mid)
      {
        var m = meshes[mid]; v = m.Vertices.Select(Vec).ToArray(); ix = m.Indices.ToArray();
      }
      else
      {
        var center = Vec(c.Center!); var h = Vec(c.HalfExtents!);
        v = Enumerable.Range(0, 8).Select(k => center + h * new V((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)).ToArray();
        ix = [0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5];
      }

      // The callback can pose this private vertex copy before bounds are computed.
      if (style(e, v) is not int rgb) return;
      var lo = v.Aggregate(V.Min); var hi = v.Aggregate(V.Max);
      built[i] = new(v, ix, (lo + hi) / 2, (hi - lo) / 2, new(rgb >> 16, (rgb >> 8) & 255, rgb & 255), e.Name ?? id.ToString(), id) { Tags = e.Tags?.ToArray() ?? [] };
    });
    return built.Where(s => s is not null).Cast<CadTourSolid>().ToList();
  }

  public static void Check(IReadOnlyList<CadTourSolid> solids, IReadOnlyList<CadTourFrame> frames, params V[] offsets)
  {
    int hits = 0;
    if (offsets.Length == 0) offsets = [V.Zero];
    Parallel.For(0, frames.Count, new ParallelOptions { MaxDegreeOfParallelism = System.Math.Clamp(Environment.ProcessorCount - 2, 4, 12) }, i =>
    {
      var frame = frames[i];
      // Reject camera paths which pass through actual mesh triangles between frames.
      V path = i == 0 ? V.Zero : frame.Pos - frames[i - 1].Pos;
      foreach (var offset in offsets)
      {
        var origin = frame.Pos + offset;
        foreach (var s in solids)
        {
          var gap = V.Max(V.Zero, V.Abs(origin - s.Center) - s.Half);
          if (gap.LengthSquared() > path.LengthSquared()) continue;
          for (int j = 0; j < s.Indices.Length; j += 3)
          {
            var a = s.Vertices[s.Indices[j]];
            var b = s.Vertices[s.Indices[j + 1]] - a;
            var c = s.Vertices[s.Indices[j + 2]] - a;
            var p = V.Cross(path, c); float det = V.Dot(b, p);
            if (Abs(det) < 1e-9f) continue;
            var t = origin - path - a;
            float u = V.Dot(t, p) / det;
            var q = V.Cross(t, b);
            float v = V.Dot(path, q) / det, dist = V.Dot(c, q) / det;
            if (u >= 0 && v >= 0 && u + v <= 1 && dist >= 0 && dist <= 1)
            { Interlocked.Increment(ref hits); Console.WriteLine($"Hit {i} {frame.Label} {frame.Pos} {s.Name}"); }
          }
        }
      }

    });
    if (hits != 0) throw new InvalidDataException("Camera path contacts: " + hits);

  }

  public static void Preview(IReadOnlyList<CadTourSolid> solids, CadTourFrame frame, string output, int W, int H, float focalPixels, Action<SKCanvas>? overlay = null, float ambientFill = 0, float fogDensity = .035f)
    => Preview(solids, frame, output, W, H, focalPixels, overlay, ambientFill, fogDensity, null);

  /// <summary>Optional per-entity samplers receive world-space surface points and return RGB values in the range 0..255.</summary>
  public static void Preview(IReadOnlyList<CadTourSolid> solids, CadTourFrame frame, string output, int W, int H,
    float focalPixels, Action<SKCanvas>? overlay, float ambientFill, float fogDensity,
    IReadOnlyDictionary<Guid, Func<V, V>>? samplers)
  {
    if (!float.IsFinite(ambientFill) || ambientFill < 0 || !float.IsFinite(fogDensity) || fogDensity < 0)
      throw new ArgumentOutOfRangeException(nameof(ambientFill), "Fill and fog must be finite and nonnegative.");
    float F = focalPixels, near = .045f;
    float yaw = frame.Yaw * PI / 180;
    var f = frame.Forward;
    V right = new(Cos(yaw), 0, -Sin(yaw)), up = V.Cross(f, right);
    V Camera(V p) => new(V.Dot(p, right), -V.Dot(p, up), V.Dot(p, f));
    var depth = new float[W * H]; var color = new V[W * H]; var normals = new V[W * H];
    void Triangle(V a, V b, V c, V n, V col, Func<V, V>? sample)
    {
      V Project(V p) => new(W * .5f + F * p.X / p.Z, H * .5f + F * p.Y / p.Z, 1 / p.Z);
      a = Project(a); b = Project(b); c = Project(c);
      int x0 = System.Math.Max(0, (int)Ceiling(Min(a.X, Min(b.X, c.X)))), x1 = System.Math.Min(W - 1, (int)Floor(Max(a.X, Max(b.X, c.X))));
      int y0 = System.Math.Max(0, (int)Ceiling(Min(a.Y, Min(b.Y, c.Y)))), y1 = System.Math.Min(H - 1, (int)Floor(Max(a.Y, Max(b.Y, c.Y))));
      if (x0 > x1 || y0 > y1) return;
      b -= a; c -= a;
      float area = b.X * c.Y - c.X * b.Y;
      if (Abs(area) < .01f) return;
      for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
          float u = ((x - a.X) * c.Y - (y - a.Y) * c.X) / area;
          float v = ((y - a.Y) * b.X - (x - a.X) * b.Y) / area;
          if (u < 0 || v < 0 || u + v > 1) continue;
          float z = a.Z + u * b.Z + v * c.Z; int k = y * W + x;
          if (z <= depth[k]) continue;
          depth[k] = z; normals[k] = n;
          // z is reciprocal camera depth. Reconstruct after clipping and depth testing.
          color[k] = sample == null ? col : sample(frame.Pos +
            (f + right * ((x - W * .5f) / F) - up * ((y - H * .5f) / F)) / z);
        }
    }
    var planes = new[] { f, f * (W * .5f / F) + right, f * (W * .5f / F) - right, f * (H * .5f / F) + up, f * (H * .5f / F) - up };
    var clipped = new V[4]; var local = new V[3];
    foreach (var s in solids)
    {
      V delta = s.Center - frame.Pos;
      if (planes.Any(p => V.Dot(p, delta) + V.Dot(V.Abs(p), s.Half) < 0)) continue;
      var sample = samplers?.GetValueOrDefault(s.EntityId);
      var cam = Array.ConvertAll(s.Vertices, p => Camera(p - frame.Pos));
      for (int j = 0; j < s.Indices.Length; j += 3)
      {
        for (int k = 0; k < 3; k++) local[k] = cam[s.Indices[j + k]];
        int count = 0; var prev = local[2];
        foreach (var point in local)
        {
          if ((prev.Z >= near) != (point.Z >= near)) clipped[count++] = V.Lerp(prev, point, (near - prev.Z) / (point.Z - prev.Z));
          if (point.Z >= near) clipped[count++] = point;
          prev = point;
        }
        if (count < 3) continue;
        V n = V.Normalize(V.Cross(local[1] - local[0], local[2] - local[0]));
        if (V.Dot(n, local[0]) > 0) n = -n;
        for (int k = 2; k < count; k++) Triangle(clipped[0], clipped[k - 1], clipped[k], n, s.Color, sample);
      }
    }
    int[] pixels = new int[W * H];
    int Byte(float v) => System.Math.Clamp((int)v, 0, 255);
    float closest = 1 / System.Math.Max(.001f, depth[(H / 2) * W + W / 2]);
    if (closest < .16f) Console.WriteLine($"Tight view {frame.Label} {closest:F2}");

    int[] steps = [-1, 1, -W, W], radii = [1, 5, 15, 32];
    for (int y = 0, k = 0; y < H; y++)
      for (int x = 0; x < W; x++, k++)
      {
        if (depth[k] <= 0) { pixels[k] = unchecked((int)0xff203546); continue; }
        float z = 1 / depth[k], dx = (x - W * .5f) / F, dy = (y - H * .5f) / F;
        var n = normals[k]; V ray = new(dx, dy, 1);
        // Resolve the surface normal in world coordinates so lighting stays put during turns.
        V world = right * n.X - up * n.Y + f * n.Z;
        float light = ambientFill + .70f + .13f * Abs(n.Z) + .19f * world.Y + .04f * world.X - .04f * world.Z;
        float edge = 0, ao = 0;
        foreach (int dist in radii)
          foreach (int step in steps)
          {
            int t = k + step * dist;
            if (t < 0 || t >= depth.Length || depth[t] <= 0 || Abs(step) == 1 && t / W != y) continue;
            float dz = z - 1 / depth[t];
            if (dist == 1 && (Abs(dz) > .036f * z || V.Dot(normals[t], n) < .85f)) edge = .28f;
            if (dz > .004f * z && dz < 1.4f)
            {
              V q = new((t % W - x) * (z - dz) / F, (t / W - y) * (z - dz) / F, 0);
              ao += Max(0, V.Dot(n, V.Normalize(q - ray * dz)) - .04f) * (.10f - .05f * dz);
            }
          }
        light *= 1 - Min(.48f, ao) - edge;
        float fog = Min(.75f, z * fogDensity);
        float lamp = 1 + .063f * Cos((frame.Pos.Z + z * (f.Z + dx * right.Z - dy * up.Z)) * 1.9f);
        if (color[k].X > 240 && color[k].Y > 220) light = 1.23f;
        var rgb = V.Lerp(color[k] * (light * lamp) + new V(11, 16, 18), new V(20, 41, 58), fog);
        rgb *= 1 - .12f * (dx * dx + dy * dy);
        pixels[k] = unchecked((int)0xff000000) | (Byte(rgb.X) << 16) | (Byte(rgb.Y) << 8) | Byte(rgb.Z);
      }
    using var bitmap = new SKBitmap(W, H, SKColorType.Bgra8888, SKAlphaType.Opaque);
    Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
    using var canvas = new SKCanvas(bitmap);

    overlay?.Invoke(canvas);
    Save(bitmap, output);
  }

  public static void Overlay(string output, Action<SKCanvas> draw)
  {
    using var bitmap = SKBitmap.Decode(output) ?? throw new InvalidDataException(output);
    using (var canvas = new SKCanvas(bitmap)) draw(canvas);
    Save(bitmap, output);
  }

  private static void Save(SKBitmap bitmap, string output)
  {
    using var image = SKImage.FromBitmap(bitmap); using var data = image.Encode(SKEncodedImageFormat.Png, 100);

    using var file = File.Create(output);
    data.SaveTo(file);
  }

  /// <summary>Encode a bounded sequence of numbered PNGs in two passes without buffering the tour.</summary>
  public static void Gif(string dir, string output, int start, int count, int fps, int colors = 256, string dither = "sierra2_4a",
      Action<Action<int>>? produce = null)
  {
    ArgumentOutOfRangeException.ThrowIfNegative(start);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
    int end = checked(start + count);
    if (produce is null)
      for (int i = start; i < end; i++)
        if (!File.Exists(Path.Combine(dir, $"{i:0000}.png"))) throw new FileNotFoundException($"Missing frame {i}");
    string palette = Guid.NewGuid() + ".png";
    void Run(params string[] args)
    {
      var info = new ProcessStartInfo("ffmpeg") { WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true };
      foreach (var arg in new[] { "-loglevel", "error", "-y", "-framerate", fps.ToString(), "-start_number", start.ToString(), "-t", (count / (double)fps).ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", "%04d.png" }.Concat(args)) info.ArgumentList.Add(arg);
      using var process = Process.Start(info)!;
      process.WaitForExit();
      if (process.ExitCode != 0) throw new IOException("GIF encoding failed");
    }
    try
    {
      if (produce != null) StreamPalette(dir, palette, start, end, colors, produce);
      else Run("-vf", $"palettegen=max_colors={colors}:stats_mode=full", "-frames:v", "1", palette);
      Run("-i", palette, "-frames:v", count.ToString(), "-filter_complex", $"paletteuse=dither={dither}", "-loop", "-1", output);
    }
    finally { File.Delete(Path.Combine(dir, palette)); }
  }

  // The global palette is independent of delivery order. Only the second pass needs ordered frames.
  private static void StreamPalette(string dir, string palette, int first, int end, int colors, Action<Action<int>> produce)
  {
    var info = new ProcessStartInfo("ffmpeg")
    {
      WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true
    };
    foreach (var arg in new[] { "-loglevel", "error", "-f", "image2pipe", "-c:v", "png", "-i", "pipe:0",
        "-vf", $"palettegen=max_colors={colors}:stats_mode=full", "-frames:v", "1", palette })
      info.ArgumentList.Add(arg);
    using var process = Process.Start(info)!;
    var pending = Enumerable.Range(first, end - first).ToHashSet();
    try
    {
      produce(i =>
      {
        lock (pending)
        {
          if (!pending.Remove(i)) throw new InvalidDataException($"Unexpected frame {i}");
          using var frame = File.OpenRead(Path.Combine(dir, $"{i:0000}.png"));
          frame.CopyTo(process.StandardInput.BaseStream);
        }
      });
      if (pending.Count != 0) throw new InvalidDataException($"Missing {pending.Count} frames");
    }
    finally
    {
      process.StandardInput.Close();
      process.WaitForExit();
    }
    if (process.ExitCode != 0) throw new IOException("Palette generation failed");
  }
}
