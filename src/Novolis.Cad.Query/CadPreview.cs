using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Markup.Svg;
using Novolis.Math.Geometry;
using SkiaSharp;

namespace Novolis.Cad.Query;

/// <summary>Shaded PNG and SVG previews of an evaluated CAD mesh.</summary>
public static class CadPreview
{
    public static void WritePng(CadDocument document, string path, CadView? view = null, Guid? solidId = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var bitmap = Render(document, view, solidId);
        SavePng(bitmap, path);
    }

    /// <summary>Front, right, top, and iso tiles in one PNG, aimed at the solid bounds center.</summary>
    public static void WriteContactSheet(CadDocument document, string path, Guid? solidId = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        const int tileWidth = 400;
        const int tileHeight = 300;
        var aim = AimOf(document, solidId);
        (string Label, float Orbit, float Elevation)[] views =
        [
            ("front", 180f, 0f),
            ("right", 90f, 0f),
            ("top", 0f, 89f),
            ("iso", 45f, 45f),
        ];

        using var sheet = new SKBitmap(tileWidth * 2, tileHeight * 2);
        using var canvas = new SKCanvas(sheet);
        canvas.Clear(new SKColor(236, 238, 242));
        using var font = new SKFont(SKTypeface.Default, 18f);
        using var label = new SKPaint { Color = new SKColor(40, 44, 52), IsAntialias = true };
        for (var i = 0; i < views.Length; i++)
        {
            var view = new CadView()
                .Orbit(views[i].Orbit)
                .Elevation(views[i].Elevation)
                .AimAt(aim)
                .Size(tileWidth, tileHeight);
            using var tile = Render(document, view, solidId);
            var x = (i % 2) * tileWidth;
            var y = (i / 2) * tileHeight;
            canvas.DrawBitmap(tile, x, y, new SKSamplingOptions(SKFilterMode.Linear));
            canvas.DrawText(views[i].Label, x + 12f, y + 24f, SKTextAlign.Left, font, label);
        }

        SavePng(sheet, path);
    }

    public static void WriteSvg(CadDocument document, string path, CadView? view = null, Guid? solidId = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var frame = BuildFrame(document, view, solidId);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        var svg = SvgMarkup.Document(doc =>
        {
            doc.Width(frame.View.PixelWidth)
                .Height(frame.View.PixelHeight)
                .ViewBox(0, 0, frame.View.PixelWidth, frame.View.PixelHeight);
            doc.Rect(0, 0, frame.View.PixelWidth, frame.View.PixelHeight, r =>
                r.Fill(SvgPaint.Color("#eceef2")).Stroke(SvgPaint.None));
            foreach (var tri in frame.Triangles)
            {
                doc.Polygon(
                    [
                        new SvgPoint(tri.A.X, tri.A.Y),
                        new SvgPoint(tri.B.X, tri.B.Y),
                        new SvgPoint(tri.C.X, tri.C.Y),
                    ],
                    p => p.Fill(SvgPaint.Color(tri.Hex)).Stroke(SvgPaint.Color("#282c34")).StrokeWidth(0.6));
            }
        });
        File.WriteAllText(path, svg.ToString());
    }

    internal static CadView Resolve(Func<CadView, CadView>? camera)
    {
        var view = new CadView();
        return camera is null ? view : camera(view) ?? view;
    }

    private static SKBitmap Render(CadDocument document, CadView? view, Guid? solidId)
    {
        var frame = BuildFrame(document, view, solidId);
        var bitmap = new SKBitmap(frame.View.PixelWidth, frame.View.PixelHeight);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(236, 238, 242));
        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(40, 44, 52),
            StrokeWidth = 1f,
        };
        foreach (var tri in frame.Triangles)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(tri.A.X, tri.A.Y);
            builder.LineTo(tri.B.X, tri.B.Y);
            builder.LineTo(tri.C.X, tri.C.Y);
            builder.Close();
            using var path2d = builder.Detach();
            fill.Color = tri.Color;
            canvas.DrawPath(path2d, fill);
            canvas.DrawPath(path2d, stroke);
        }

        return bitmap;
    }

    private static void SavePng(SKBitmap bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }

    private static Vector3 AimOf(CadDocument document, Guid? solidId)
    {
        if (solidId is { } id)
        {
            var entity = document.Entities.FirstOrDefault(e => e.Id == id);
            if (entity is not null && CadSolidBounds.TryGet(document, entity, out var min, out var max))
                return (min + max) * 0.5f;
        }

        if (!CadQuery.TryBounds(document, out var bounds))
            throw new InvalidOperationException("Document has no bounds for preview.");
        return bounds.Center;
    }

    private static PreviewFrame BuildFrame(CadDocument document, CadView? view, Guid? solidId)
    {
        view ??= new CadView();
        var mesh = CadStlWriter.Collect(document, solidId);
        if (mesh.TriangleCount == 0)
            throw new InvalidOperationException("Document has no evaluable mesh for preview.");
        if (!CadQuery.TryBounds(document, out var bounds))
            throw new InvalidOperationException("Document has no bounds for preview.");

        var target = view.Aim;
        var radius = MathF.Max((bounds.Max - bounds.Min).Length() * 0.5f, 1e-4f);
        var fov = view.FieldOfViewDegrees * (MathF.PI / 180f);
        var distance = view.DistanceMeters ?? radius / MathF.Sin(fov * 0.5f) * 1.2f;
        var yaw = view.OrbitDegrees * (MathF.PI / 180f);
        var pitch = view.ElevationDegrees * (MathF.PI / 180f);
        var eye = target + new Vector3(
            MathF.Sin(yaw) * MathF.Cos(pitch),
            MathF.Sin(pitch),
            MathF.Cos(yaw) * MathF.Cos(pitch)) * distance;

        var forward = Vector3.Normalize(target - eye);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        if (right.LengthSquared() < 1e-8f)
            right = Vector3.UnitX;
        var up = Vector3.Normalize(Vector3.Cross(right, forward));
        var aspect = view.PixelWidth / (float)view.PixelHeight;
        var tanHalf = MathF.Tan(fov * 0.5f);

        var triangles = new List<PreviewTriangle>(mesh.TriangleCount);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var wa = mesh.Vertices[mesh.Indices[i]];
            var wb = mesh.Vertices[mesh.Indices[i + 1]];
            var wc = mesh.Vertices[mesh.Indices[i + 2]];
            if (!TryProject(wa, eye, right, up, forward, tanHalf, aspect, view, out var pa)
                || !TryProject(wb, eye, right, up, forward, tanHalf, aspect, view, out var pb)
                || !TryProject(wc, eye, right, up, forward, tanHalf, aspect, view, out var pc))
                continue;
            var normal = Vector3.Cross(wb - wa, wc - wa);
            if (normal.LengthSquared() < 1e-24f)
                continue;
            normal = Vector3.Normalize(normal);
            if (Vector3.Dot(normal, eye - wa) <= 0f)
                continue;
            var light = Vector3.Normalize(new Vector3(0.35f, 0.8f, 0.45f));
            var shade = 0.28f + 0.72f * MathF.Max(0f, Vector3.Dot(normal, light));
            var depth = Vector3.Dot((wa + wb + wc) / 3f - eye, forward);
            triangles.Add(new PreviewTriangle(pa, pb, pc, Shade(shade), depth));
        }

        triangles.Sort((x, y) => y.Depth.CompareTo(x.Depth));
        return new PreviewFrame(view, triangles);
    }

    private static bool TryProject(
        Vector3 world,
        Vector3 eye,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float tanHalf,
        float aspect,
        CadView view,
        out Vector2 pixel)
    {
        var rel = world - eye;
        var z = Vector3.Dot(rel, forward);
        if (z <= 1e-5f)
        {
            pixel = default;
            return false;
        }

        var x = Vector3.Dot(rel, right) / (z * tanHalf * aspect);
        var y = Vector3.Dot(rel, up) / (z * tanHalf);
        pixel = new Vector2(
            (x * 0.5f + 0.5f) * view.PixelWidth,
            (0.5f - y * 0.5f) * view.PixelHeight);
        return true;
    }

    private static (SKColor Color, string Hex) Shade(float shade)
    {
        var r = (byte)System.Math.Clamp((int)(70 + 140 * shade), 0, 255);
        var g = (byte)System.Math.Clamp((int)(92 + 130 * shade), 0, 255);
        var b = (byte)System.Math.Clamp((int)(120 + 110 * shade), 0, 255);
        return (new SKColor(r, g, b), $"#{r:x2}{g:x2}{b:x2}");
    }

    private readonly record struct PreviewTriangle(Vector2 A, Vector2 B, Vector2 C, (SKColor Color, string Hex) Paint, float Depth)
    {
        public SKColor Color => Paint.Color;
        public string Hex => Paint.Hex;
    }

    private sealed record PreviewFrame(CadView View, List<PreviewTriangle> Triangles);
}
