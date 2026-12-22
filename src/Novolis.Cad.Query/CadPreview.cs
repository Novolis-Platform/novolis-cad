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
                    p => p.Fill(SvgPaint.Color(tri.Hex)).Stroke(SvgPaint.None));
            }

            foreach (var edge in frame.Edges)
            {
                doc.Line(
                    new SvgPoint(edge.A.X, edge.A.Y),
                    new SvgPoint(edge.B.X, edge.B.Y),
                    line => line.Stroke(SvgPaint.Color("#282c34")).StrokeWidth(1.1));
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
            StrokeWidth = 1.15f,
        };
        foreach (var tri in frame.Triangles)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(tri.A.X, tri.A.Y);
            builder.LineTo(tri.B.X, tri.B.Y);
            builder.LineTo(tri.C.X, tri.C.Y);
            builder.Close();
            using var path2d = builder.Detach();
            fill.Color = Average(tri.ColorA, tri.ColorB, tri.ColorC);
            canvas.DrawPath(path2d, fill);
        }

        foreach (var edge in frame.Edges)
            canvas.DrawLine(edge.A.X, edge.A.Y, edge.B.X, edge.B.Y, stroke);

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

        var light = Vector3.Normalize(new Vector3(0.35f, 0.8f, 0.45f));
        var triangles = new List<PreviewTriangle>();
        var edges = new List<PreviewEdge>();
        foreach (var part in CadStlWriter.CollectParts(document, solidId))
            AddPart(part.Mesh, part.Color, eye, right, up, forward, tanHalf, aspect, view, light, triangles, edges);

        if (triangles.Count == 0)
            throw new InvalidOperationException("Document has no evaluable mesh for preview.");

        triangles.Sort((x, y) => y.Depth.CompareTo(x.Depth));
        return new PreviewFrame(view, triangles, edges);
    }

    private static void AddPart(
        EditableMesh mesh,
        float[]? color,
        Vector3 eye,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float tanHalf,
        float aspect,
        CadView view,
        Vector3 light,
        List<PreviewTriangle> triangles,
        List<PreviewEdge> edges)
    {
        var normals = SmoothNormals(mesh);
        var faces = new List<PreviewFace>(mesh.TriangleCount);
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var ia = mesh.Indices[i];
            var ib = mesh.Indices[i + 1];
            var ic = mesh.Indices[i + 2];
            var wa = mesh.Vertices[ia];
            var wb = mesh.Vertices[ib];
            var wc = mesh.Vertices[ic];
            var normal = Vector3.Cross(wb - wa, wc - wa);
            if (normal.LengthSquared() < 1e-24f)
                continue;
            normal = Vector3.Normalize(normal);
            var front = Vector3.Dot(normal, eye - wa) > 0f;
            faces.Add(new PreviewFace(ia, ib, ic, normal, front));
            if (!front)
                continue;
            if (!TryProject(wa, eye, right, up, forward, tanHalf, aspect, view, out var pa)
                || !TryProject(wb, eye, right, up, forward, tanHalf, aspect, view, out var pb)
                || !TryProject(wc, eye, right, up, forward, tanHalf, aspect, view, out var pc))
                continue;
            var depth = Vector3.Dot((wa + wb + wc) / 3f - eye, forward);
            triangles.Add(new PreviewTriangle(
                pa,
                pb,
                pc,
                Paint(normals[ia], light, color),
                Paint(normals[ib], light, color),
                Paint(normals[ic], light, color),
                depth));
        }

        var links = new Dictionary<(int, int), List<int>>();
        for (var f = 0; f < faces.Count; f++)
        {
            AddLink(links, faces[f].A, faces[f].B, f);
            AddLink(links, faces[f].B, faces[f].C, f);
            AddLink(links, faces[f].C, faces[f].A, f);
        }

        foreach (var link in links)
        {
            var draw = link.Value.Count == 1;
            if (link.Value.Count == 2)
            {
                var left = faces[link.Value[0]];
                var rightFace = faces[link.Value[1]];
                draw = left.Front != rightFace.Front
                    || Vector3.Dot(left.Normal, rightFace.Normal) < 0.72f;
            }

            if (!draw)
                continue;
            if (!TryProject(mesh.Vertices[link.Key.Item1], eye, right, up, forward, tanHalf, aspect, view, out var a)
                || !TryProject(mesh.Vertices[link.Key.Item2], eye, right, up, forward, tanHalf, aspect, view, out var b))
                continue;
            edges.Add(new PreviewEdge(a, b));
        }
    }

    private static void AddLink(Dictionary<(int, int), List<int>> links, int a, int b, int face)
    {
        var key = a < b ? (a, b) : (b, a);
        if (!links.TryGetValue(key, out var list))
        {
            list = [];
            links[key] = list;
        }

        list.Add(face);
    }

    private static Vector3[] SmoothNormals(EditableMesh mesh)
    {
        var normals = new Vector3[mesh.VertexCount];
        for (var i = 0; i < mesh.Indices.Count; i += 3)
        {
            var a = mesh.Indices[i];
            var b = mesh.Indices[i + 1];
            var c = mesh.Indices[i + 2];
            var normal = Vector3.Cross(mesh.Vertices[b] - mesh.Vertices[a], mesh.Vertices[c] - mesh.Vertices[a]);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }

        var welded = new Dictionary<(int, int, int), Vector3>();
        for (var i = 0; i < mesh.VertexCount; i++)
        {
            var key = Quant(mesh.Vertices[i]);
            welded[key] = welded.GetValueOrDefault(key) + normals[i];
        }

        for (var i = 0; i < mesh.VertexCount; i++)
        {
            var sum = welded[Quant(mesh.Vertices[i])];
            normals[i] = sum.LengthSquared() < 1e-16f ? Vector3.UnitY : Vector3.Normalize(sum);
        }

        return normals;
    }

    private static (int, int, int) Quant(Vector3 point) =>
        ((int)MathF.Round(point.X * 10000f), (int)MathF.Round(point.Y * 10000f), (int)MathF.Round(point.Z * 10000f));

    private static SKColor Paint(Vector3 normal, Vector3 light, float[]? color)
    {
        var shade = 0.34f + 0.66f * MathF.Max(0f, Vector3.Dot(normal, light));
        if (color is { Length: >= 3 })
        {
            var scale = color[0] > 1f || color[1] > 1f || color[2] > 1f ? 1f / 255f : 1f;
            return new SKColor(
                Channel(color[0] * scale * shade),
                Channel(color[1] * scale * shade),
                Channel(color[2] * scale * shade));
        }

        return new SKColor(
            Channel((70f + 140f * shade) / 255f),
            Channel((92f + 130f * shade) / 255f),
            Channel((120f + 110f * shade) / 255f));
    }

    private static byte Channel(float value) =>
        (byte)System.Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

    private static SKColor Average(SKColor a, SKColor b, SKColor c) => new(
        (byte)((a.Red + b.Red + c.Red) / 3),
        (byte)((a.Green + b.Green + c.Green) / 3),
        (byte)((a.Blue + b.Blue + c.Blue) / 3));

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

    private readonly record struct PreviewTriangle(
        Vector2 A,
        Vector2 B,
        Vector2 C,
        SKColor ColorA,
        SKColor ColorB,
        SKColor ColorC,
        float Depth)
    {
        public string Hex
        {
            get
            {
                var r = (ColorA.Red + ColorB.Red + ColorC.Red) / 3;
                var g = (ColorA.Green + ColorB.Green + ColorC.Green) / 3;
                var b = (ColorA.Blue + ColorB.Blue + ColorC.Blue) / 3;
                return $"#{r:x2}{g:x2}{b:x2}";
            }
        }
    }

    private readonly record struct PreviewEdge(Vector2 A, Vector2 B);

    private readonly record struct PreviewFace(int A, int B, int C, Vector3 Normal, bool Front);

    private sealed record PreviewFrame(CadView View, List<PreviewTriangle> Triangles, List<PreviewEdge> Edges);
}
