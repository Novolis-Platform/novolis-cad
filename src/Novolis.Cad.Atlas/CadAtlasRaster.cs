using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Novolis.Cad.Atlas;

internal static class CadAtlasRaster
{
    public static SKBitmap Draw(CadAtlasPart[] parts, int w, int h, Vector3 right, Vector3 up, Vector3 eye, float scale, Vector3 origin, float? floor, bool drawing, int? shadeNoiseRgb = null)
    {
        var image = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var z = new float[w * h];
        Array.Fill(z, float.NegativeInfinity);
        var pixel = new int[w * h];
        var labels = new int[w * h];
        var background = drawing ? 0xF3F7F7 : 0x102B3D;
        var index = 0;
        var light = Vector3.Normalize(eye + up * 0.85f - right * 0.42f);
        if (!drawing && !floor.HasValue && parts.Length > 0)
        {
            var projected = parts.SelectMany(p => p.Vertices).Select(p => new Vector3(Vector3.Dot(p - origin, right), Vector3.Dot(p - origin, up), 0)).ToArray();
            var d = (projected.Aggregate(Vector3.Min) + projected.Aggregate(Vector3.Max)) / 2;
            origin += right * d.X + up * d.Y;
        }

        foreach (var part in parts)
        {
            index++;
            var pts = part.Vertices.Select(p =>
            {
                var a = p - origin;
                return new Vector3(w * 0.5f + scale * Vector3.Dot(a, right), h * 0.5f - scale * Vector3.Dot(a, up), scale * Vector3.Dot(a, eye));
            }).ToArray();
            var triangles = part.Triangles;
            for (var j = 0; j < triangles.Length; j += 3)
            {
                var a = pts[triangles[j]];
                var b = pts[triangles[j + 1]];
                var c = pts[triangles[j + 2]];
                var ab = b - a;
                var ac = c - a;
                var area = ab.X * ac.Y - ab.Y * ac.X;
                if (System.Math.Abs(area) < 0.0001f)
                    continue;
                var min = Vector3.Max(Vector3.Zero, Vector3.Min(a, Vector3.Min(b, c)));
                var max = Vector3.Min(new Vector3(w - 1, h - 1, 0), Vector3.Max(a, Vector3.Max(b, c)));
                var normal = Vector3.Normalize(Vector3.Cross(part.Vertices[triangles[j + 1]] - part.Vertices[triangles[j]], part.Vertices[triangles[j + 2]] - part.Vertices[triangles[j]]));
                if (Vector3.Dot(normal, eye) < 0)
                    normal *= -1;
                var lit = System.Math.Clamp(Vector3.Dot(light, normal), 0, 1);
                var tint = drawing ? 0xDFEAED : part.Color;
                var shade = drawing ? 0.87f + 0.13f * lit : 0.52f + 0.60f * lit;
                int Channel(int n) => System.Math.Min(255, (int)(((tint >> n) & 255) * shade)) << n;
                var rgb = Channel(0) | Channel(8) | Channel(16);
                for (var y = (int)MathF.Ceiling(min.Y); y <= max.Y; y++)
                for (var x = (int)MathF.Ceiling(min.X); x <= max.X; x++)
                {
                    var u = ((x - a.X) * ac.Y - (y - a.Y) * ac.X) / area;
                    var v = (ab.X * (y - a.Y) - ab.Y * (x - a.X)) / area;
                    if (u < -1e-6f || v < -1e-6f || u + v > 1.000001f)
                        continue;
                    var depth = a.Z + ab.Z * u + ac.Z * v;
                    var k = y * w + x;
                    if (depth <= z[k])
                        continue;
                    if (floor.HasValue)
                    {
                        var level = origin.Y + ((h * 0.5f - y) * up.Y + depth * eye.Y) / scale;
                        if (level < floor - 0.01f || level > floor + 1.25f)
                            continue;
                    }

                    if (!drawing && shadeNoiseRgb is { } noise && tint == noise)
                    {
                        var p = part.Vertices[triangles[j]] * (1 - u - v) + part.Vertices[triangles[j + 1]] * u + part.Vertices[triangles[j + 2]] * v;
                        var cellX = (int)MathF.Floor((p.X + 0.48f * p.Z) * 95);
                        var cellY = (int)MathF.Floor(p.Y * 95);
                        int Noise(int a, int b) => ((a * 317 + b * 887) ^ (a * 1871 + b * 73)) & 15;
                        var delta = (Noise(cellX >> 2, cellY >> 2) + Noise(cellX >> 1, cellY >> 1) + Noise(cellX, cellY) / 3 - 17) * 2;
                        rgb = (Channel(0) + delta) | ((Channel(8) + (delta << 8)) & 0xff00) | ((Channel(16) + (delta << 16)) & 0xff0000);
                    }

                    z[k] = depth;
                    pixel[k] = rgb;
                    labels[k] = index;
                }
            }
        }

        for (var i = 0; i < z.Length; i++)
        {
            if (labels[i] == 0)
                pixel[i] = background;
            else if (i >= w && i < z.Length - w && (labels[i] != labels[i - 1] || labels[i] != labels[i - w]
                || System.Math.Abs(z[i] - z[i - 1]) > 4 || System.Math.Abs(z[i] - z[i - w]) > 4))
                pixel[i] = drawing ? 0x21485B : 0x163447;
            pixel[i] |= unchecked((int)0xff000000);
        }

        Marshal.Copy(pixel, 0, image.GetPixels(), pixel.Length);
        return image;
    }

    public static float[] Depth(CadAtlasPart[] parts, int w, int h, Vector3 right, Vector3 up, Vector3 eye, float scale, Vector3 origin, float? floor)
    {
        var z = new float[w * h];
        Array.Fill(z, float.NegativeInfinity);
        foreach (var part in parts)
        {
            var pts = part.Vertices.Select(p =>
            {
                var a = p - origin;
                return new Vector3(w * 0.5f + scale * Vector3.Dot(a, right), h * 0.5f - scale * Vector3.Dot(a, up), scale * Vector3.Dot(a, eye));
            }).ToArray();
            var triangles = part.Triangles;
            for (var j = 0; j < triangles.Length; j += 3)
            {
                var a = pts[triangles[j]];
                var b = pts[triangles[j + 1]];
                var c = pts[triangles[j + 2]];
                var ab = b - a;
                var ac = c - a;
                var area = ab.X * ac.Y - ab.Y * ac.X;
                if (System.Math.Abs(area) < 0.0001f)
                    continue;
                var min = Vector3.Max(Vector3.Zero, Vector3.Min(a, Vector3.Min(b, c)));
                var max = Vector3.Min(new Vector3(w - 1, h - 1, 0), Vector3.Max(a, Vector3.Max(b, c)));
                for (var y = (int)MathF.Ceiling(min.Y); y <= max.Y; y++)
                for (var x = (int)MathF.Ceiling(min.X); x <= max.X; x++)
                {
                    var u = ((x - a.X) * ac.Y - (y - a.Y) * ac.X) / area;
                    var v = (ab.X * (y - a.Y) - ab.Y * (x - a.X)) / area;
                    if (u < -1e-6f || v < -1e-6f || u + v > 1.000001f)
                        continue;
                    var depth = a.Z + ab.Z * u + ac.Z * v;
                    var k = y * w + x;
                    if (depth <= z[k])
                        continue;
                    if (floor.HasValue)
                    {
                        var level = origin.Y + ((h * 0.5f - y) * up.Y + depth * eye.Y) / scale;
                        if (level < floor - 0.01f || level > floor + 1.25f)
                            continue;
                    }

                    z[k] = depth;
                }
            }
        }

        return z;
    }

    public static void Section(SKCanvas canvas, CadAtlasPart[] parts, Vector3 normal, float offset, Vector3 right, Vector3 up, Vector3 origin, float scale, float cx, float cy)
    {
        using var fill = new SKPaint { Color = SKColor.Parse("#235065") };
        foreach (var part in parts)
        {
            var hits = new Dictionary<int, List<float>>();
            for (var j = 0; j < part.Triangles.Length; j += 3)
            {
                Vector3 first = default, last = default;
                var count = 0;
                for (var k = 0; k < 3; k++)
                {
                    var a = part.Vertices[part.Triangles[j + k]];
                    var b = part.Vertices[part.Triangles[j + (k + 1) % 3]];
                    var d = Vector3.Dot(normal, a) - offset;
                    var e = Vector3.Dot(normal, b) - offset;
                    if ((d < 0) == (e < 0))
                        continue;
                    var point = Vector3.Lerp(a, b, d / (d - e)) - origin;
                    var projected = new Vector3(cx + scale * Vector3.Dot(point, right), cy - scale * Vector3.Dot(point, up), 0);
                    if (count++ == 0)
                        first = projected;
                    else
                        last = projected;
                }

                if (count != 2)
                    continue;
                if (first.Y > last.Y)
                    (first, last) = (last, first);
                for (var y = (int)MathF.Ceiling(first.Y); y < last.Y; y++)
                {
                    if (!hits.TryGetValue(y, out var xs))
                        hits[y] = xs = [];
                    xs.Add(first.X + (last.X - first.X) * (y - first.Y) / (last.Y - first.Y));
                }
            }

            foreach (var (y, xs) in hits)
            {
                xs.Sort();
                for (var i = 0; i + 1 < xs.Count; i += 2)
                    canvas.DrawRect(xs[i], y, System.Math.Max(1, xs[i + 1] - xs[i]), 1, fill);
            }
        }
    }
}
