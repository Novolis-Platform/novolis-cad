using System.Numerics;
using Novolis.Cad.Primitives;
using Novolis.Markup.Svg;
using Novolis.Math.Geometry;
using SkiaSharp;

namespace Novolis.Cad.Query;

/// <summary>Shaded PNG and SVG previews of an evaluated CAD mesh.</summary>
public static class CadPreview
{
    public static void WritePng(
        CadDocument document,
        string path,
        CadView? view = null,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var bitmap = Render(document, view, solidId, classification, solidIds);
        SavePng(bitmap, path);
    }

    public static void WritePng(
        CadDocument document,
        string path,
        CadRenderView camera,
        int width,
        int height,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var bitmap = Render(document, camera, width, height, solidId, classification, solidIds);
        SavePng(bitmap, path);
    }

    /// <summary>Tessellate once, then write one PNG per world camera.</summary>
    public static IReadOnlyList<string> WritePngs(
        CadDocument document,
        string folder,
        IReadOnlyList<CadRenderView> cameras,
        int width,
        int height,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        Directory.CreateDirectory(folder);
        var parts = CollectPreviewParts(document, solidId, classification, solidIds);
        var written = new List<string>(cameras.Count);
        foreach (var camera in cameras)
        {
            var path = Path.Combine(folder, camera.Name + ".png");
            using var bitmap = Raster(BuildFrame(document, camera, width, height, solidId, classification, solidIds, parts));
            SavePng(bitmap, path);
            written.Add(path);
        }

        return written;
    }

    /// <summary>Front, right, top, and iso tiles in one PNG, aimed at the solid bounds center.</summary>
    public static void WriteContactSheet(
        CadDocument document,
        string path,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        const int tileWidth = 400;
        const int tileHeight = 300;
        var aim = AimOf(document, solidId, classification, solidIds);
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
            using var tile = Render(document, view, solidId, classification, solidIds);
            var x = (i % 2) * tileWidth;
            var y = (i / 2) * tileHeight;
            canvas.DrawBitmap(tile, x, y, new SKSamplingOptions(SKFilterMode.Linear));
            canvas.DrawText(views[i].Label, x + 12f, y + 24f, SKTextAlign.Left, font, label);
        }

        SavePng(sheet, path);
    }

    public static void WriteSvg(
        CadDocument document,
        string path,
        CadView? view = null,
        Guid? solidId = null,
        CadClassificationFilter? classification = null,
        IReadOnlyCollection<Guid>? solidIds = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var frame = BuildFrame(document, view, solidId, classification, solidIds);
        try
        {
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
                        p => p.Fill(SvgPaint.Color(SvgHex(tri))).Stroke(SvgPaint.None));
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
        finally
        {
            foreach (var atlas in frame.Atlases)
                atlas.Dispose();
        }
    }

    internal static CadView Resolve(Func<CadView, CadView>? camera)
    {
        var view = new CadView();
        return camera is null ? view : camera(view) ?? view;
    }

    private static SKBitmap Render(
        CadDocument document,
        CadView? view,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds)
    {
        var frame = BuildFrame(document, view, solidId, classification, solidIds);
        return Raster(frame);
    }

    private static SKBitmap Render(
        CadDocument document,
        CadRenderView camera,
        int width,
        int height,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds)
    {
        var frame = BuildFrame(document, camera, width, height, solidId, classification, solidIds, parts: null);
        return Raster(frame);
    }

    private static SKBitmap Raster(PreviewFrame frame)
    {
        try
        {
            var width = frame.View.PixelWidth;
            var height = frame.View.PixelHeight;
            var pixels = new SKColor[width * height];
            var depth = new float[width * height];
            Array.Fill(pixels, new SKColor(236, 238, 242));
            Array.Fill(depth, float.PositiveInfinity);

            foreach (var tri in frame.Triangles)
                Rasterize(tri, pixels, depth, width, height);

            var ink = new SKColor(40, 44, 52);
            foreach (var edge in frame.Edges)
                RasterizeEdge(edge, pixels, depth, width, height, ink);

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            bitmap.Pixels = pixels;
            return bitmap;
        }
        finally
        {
            foreach (var atlas in frame.Atlases)
                atlas.Dispose();
        }
    }

    private static void Rasterize(PreviewTriangle tri, SKColor[] pixels, float[] depth, int width, int height)
    {
        var minX = System.Math.Max(0, (int)MathF.Floor(MathF.Min(tri.A.X, MathF.Min(tri.B.X, tri.C.X))));
        var maxX = System.Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(tri.A.X, MathF.Max(tri.B.X, tri.C.X))));
        var minY = System.Math.Max(0, (int)MathF.Floor(MathF.Min(tri.A.Y, MathF.Min(tri.B.Y, tri.C.Y))));
        var maxY = System.Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(tri.A.Y, MathF.Max(tri.B.Y, tri.C.Y))));
        var area = Edge(tri.A, tri.B, tri.C);
        if (MathF.Abs(area) < 1e-4f)
            return;

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
                Cover(tri, pixels, depth, width, x, y, area);
        }
    }

    private static void Cover(
        PreviewTriangle tri,
        SKColor[] pixels,
        float[] depth,
        int width,
        int x,
        int y,
        float area)
    {
        if (!TryWeights(tri, x + 0.5f, y + 0.5f, area, out var w0, out var w1, out var w2))
            return;

        var invZa = 1f / MathF.Max(tri.Za, 1e-5f);
        var invZb = 1f / MathF.Max(tri.Zb, 1e-5f);
        var invZc = 1f / MathF.Max(tri.Zc, 1e-5f);
        var invZ = w0 * invZa + w1 * invZb + w2 * invZc;
        if (invZ <= 1e-8f)
            return;

        var z = 1f / invZ;
        var i = y * width + x;
        if (z >= depth[i])
            return;
        depth[i] = z;
        var shaded = Lerp(tri.ColorA, tri.ColorB, tri.ColorC, w0, w1, w2, invZa, invZb, invZc, invZ);
        if (tri.Atlas is { } atlas)
        {
            var u = (w0 * tri.Ua * invZa + w1 * tri.Ub * invZb + w2 * tri.Uc * invZc) / invZ;
            var v = (w0 * tri.Va * invZa + w1 * tri.Vb * invZb + w2 * tri.Vc * invZc) / invZ;
            pixels[i] = Tint(CadLookAtlas.Sample(atlas, u, v), shaded, tri.Albedo);
            return;
        }

        pixels[i] = shaded;
    }

    private static bool TryWeights(
        PreviewTriangle tri,
        float px,
        float py,
        float area,
        out float w0,
        out float w1,
        out float w2)
    {
        var p = new Vector2(px, py);
        w0 = Edge(tri.B, tri.C, p);
        w1 = Edge(tri.C, tri.A, p);
        w2 = Edge(tri.A, tri.B, p);
        if (area < 0f)
        {
            w0 = -w0;
            w1 = -w1;
            w2 = -w2;
        }

        if (w0 < -0.01f || w1 < -0.01f || w2 < -0.01f)
            return false;

        var denom = w0 + w1 + w2;
        if (denom <= 1e-8f)
            return false;
        w0 /= denom;
        w1 /= denom;
        w2 /= denom;
        return true;
    }

    private static void RasterizeEdge(
        PreviewEdge edge,
        SKColor[] pixels,
        float[] depth,
        int width,
        int height,
        SKColor ink)
    {
        var dx = edge.B.X - edge.A.X;
        var dy = edge.B.Y - edge.A.Y;
        var steps = System.Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(dx), MathF.Abs(dy))));
        var invZa = 1f / MathF.Max(edge.Za, 1e-5f);
        var invZb = 1f / MathF.Max(edge.Zb, 1e-5f);
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var x = (int)MathF.Round(edge.A.X + dx * t);
            var y = (int)MathF.Round(edge.A.Y + dy * t);
            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                continue;
            var invZ = invZa + (invZb - invZa) * t;
            if (invZ <= 1e-8f)
                continue;
            var z = 1f / invZ;
            var i = y * width + x;
            if (z > depth[i] + 0.012f)
                continue;
            pixels[i] = ink;
        }
    }

    private static float Edge(Vector2 a, Vector2 b, Vector2 c) =>
        (c.X - a.X) * (b.Y - a.Y) - (c.Y - a.Y) * (b.X - a.X);

    private static SKColor Lerp(
        SKColor a,
        SKColor b,
        SKColor c,
        float w0,
        float w1,
        float w2,
        float invZa,
        float invZb,
        float invZc,
        float invZ)
    {
        var r = (w0 * a.Red * invZa + w1 * b.Red * invZb + w2 * c.Red * invZc) / invZ;
        var g = (w0 * a.Green * invZa + w1 * b.Green * invZb + w2 * c.Green * invZc) / invZ;
        var bl = (w0 * a.Blue * invZa + w1 * b.Blue * invZb + w2 * c.Blue * invZc) / invZ;
        return new SKColor(Channel(r / 255f), Channel(g / 255f), Channel(bl / 255f));
    }

    private static void SavePng(SKBitmap bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }

    private static Vector3 AimOf(
        CadDocument document,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds)
    {
        if (solidIds is { Count: > 0 } || solidId is not null)
        {
            var selected = CadStlWriter.Collect(document, solidId, classification, solidIds: solidIds);
            if (selected.VertexCount > 0)
            {
                var min = selected.Vertices[0];
                var max = selected.Vertices[0];
                foreach (var vertex in selected.Vertices)
                {
                    min = Vector3.Min(min, vertex);
                    max = Vector3.Max(max, vertex);
                }

                return (min + max) * 0.5f;
            }
        }

        if (solidId is { } id)
        {
            var entity = document.Entities.FirstOrDefault(e => e.Id == id);
            if (entity is not null && CadSolidBounds.TryGet(document, entity, out var min, out var max))
                return (min + max) * 0.5f;
        }

        if (classification is { IsEmpty: false })
        {
            var mesh = CadStlWriter.Collect(document, solidId, classification);
            if (mesh.VertexCount > 0)
            {
                var min = mesh.Vertices[0];
                var max = mesh.Vertices[0];
                foreach (var vertex in mesh.Vertices)
                {
                    min = Vector3.Min(min, vertex);
                    max = Vector3.Max(max, vertex);
                }

                return (min + max) * 0.5f;
            }
        }

        if (!CadQuery.TryBounds(document, out var bounds))
            throw new InvalidOperationException("Document has no bounds for preview.");
        return bounds.Center;
    }

    private static PreviewFrame BuildFrame(
        CadDocument document,
        CadView? view,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds)
    {
        view ??= new CadView();
        var mesh = CadStlWriter.Collect(document, solidId, classification, solidIds: solidIds);
        if (mesh.TriangleCount == 0)
            throw new InvalidOperationException("Document has no evaluable mesh for preview.");
        Vector3 boundsMin;
        Vector3 boundsMax;
        if ((classification is { IsEmpty: false } || solidIds is { Count: > 0 } || solidId is not null)
            && mesh.VertexCount > 0)
        {
            boundsMin = mesh.Vertices[0];
            boundsMax = mesh.Vertices[0];
            foreach (var vertex in mesh.Vertices)
            {
                boundsMin = Vector3.Min(boundsMin, vertex);
                boundsMax = Vector3.Max(boundsMax, vertex);
            }
        }
        else if (solidId is not { } id
            || document.Entities.FirstOrDefault(entity => entity.Id == id) is not { } solid
            || !CadSolidBounds.TryGet(document, solid, out boundsMin, out boundsMax))
        {
            if (!CadQuery.TryBounds(document, out var documentBounds))
                throw new InvalidOperationException("Document has no bounds for preview.");
            boundsMin = documentBounds.Min;
            boundsMax = documentBounds.Max;
        }

        var bounds = new CadQueryBounds(boundsMin, boundsMax);

        var target = view.Aim ?? bounds.Center;
        var radius = MathF.Max((bounds.Max - bounds.Min).Length() * 0.5f, 1e-4f);
        var fov = view.FieldOfViewDegrees * (MathF.PI / 180f);
        var distance = view.DistanceMeters ?? radius / MathF.Sin(fov * 0.5f) * 1.2f;
        var yaw = view.OrbitDegrees * (MathF.PI / 180f);
        var pitch = view.ElevationDegrees * (MathF.PI / 180f);
        var eye = target + new Vector3(
            MathF.Sin(yaw) * MathF.Cos(pitch),
            MathF.Sin(pitch),
            MathF.Cos(yaw) * MathF.Cos(pitch)) * distance;

        return FinishFrame(
            document, view, solidId, classification, solidIds,
            eye, target, Vector3.UnitY, fov, parts: null);
    }

    private static PreviewFrame BuildFrame(
        CadDocument document,
        CadRenderView camera,
        int width,
        int height,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds,
        List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)>? parts)
    {
        var (frameWidth, frameHeight) = CadCameras.FrameSize(camera, width, height);
        var aspect = frameWidth / (float)frameHeight;
        var vertical = (float)CadCameraOptics.VerticalFovDeg(camera.HorizontalFovDeg, aspect);
        var view = new CadView().Size(frameWidth, frameHeight).FieldOfView(System.Math.Clamp(vertical, 1.1f, 119f));
        var up = camera.Up is { } authored && authored.LengthSquared() > 1e-8f
            ? Vector3.Normalize(authored)
            : Vector3.UnitY;
        return FinishFrame(
            document, view, solidId, classification, solidIds,
            camera.Eye, camera.Target, up, vertical * (MathF.PI / 180f), parts);
    }

    private static PreviewFrame FinishFrame(
        CadDocument document,
        CadView view,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds,
        Vector3 eye,
        Vector3 target,
        Vector3 worldUp,
        float fov,
        List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)>? parts)
    {
        var forward = Vector3.Normalize(target - eye);
        var right = Vector3.Normalize(Vector3.Cross(forward, worldUp));
        if (right.LengthSquared() < 1e-8f)
            right = Vector3.UnitX;
        var up = Vector3.Normalize(Vector3.Cross(right, forward));
        var aspect = view.PixelWidth / (float)view.PixelHeight;
        var tanHalf = MathF.Tan(fov * 0.5f);
        var light = Vector3.Normalize(new Vector3(0.35f, 0.8f, 0.45f));
        var triangles = new List<PreviewTriangle>();
        var edges = new List<PreviewEdge>();
        var atlases = new List<SKBitmap>();
        parts ??= CollectPreviewParts(document, solidId, classification, solidIds);
        foreach (var part in parts)
        {
            var entity = document.Entities.FirstOrDefault(item => item.Id == part.Id);
            AddPart(document, entity, part.Mesh, part.Color, eye, right, up, forward, tanHalf, aspect, view, light, triangles, edges, atlases);
        }

        if (triangles.Count == 0)
        {
            foreach (var atlas in atlases)
                atlas.Dispose();
            throw new InvalidOperationException("Document has no evaluable mesh for preview.");
        }

        triangles.Sort((x, y) => y.Depth.CompareTo(x.Depth));
        return new PreviewFrame(view, triangles, edges, atlases);
    }

    static List<(Guid Id, string Name, EditableMesh Mesh, float[]? Color)> CollectPreviewParts(
        CadDocument document,
        Guid? solidId,
        CadClassificationFilter? classification,
        IReadOnlyCollection<Guid>? solidIds)
    {
        var parts = CadStlWriter.CollectTourParts(document, solidId, classification, solidIds: solidIds);
        CadTourSolids.DropFullQualityOverlay(document, parts);
        return parts;
    }

    private static void AddPart(
        CadDocument document,
        CadEntity? entity,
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
        List<PreviewEdge> edges,
        List<SKBitmap> atlases)
    {
        var material = entity is null ? null : CadLook.Shade(document, entity, Vector3.UnitY);
        SKBitmap? atlas = null;
        float[][]? uv = null;
        if (entity is not null)
            LoadLook(document, entity, mesh, atlases, out atlas, out uv);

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
            if (!TryProject(wa, eye, right, up, forward, tanHalf, aspect, view, out var pa, out var za)
                || !TryProject(wb, eye, right, up, forward, tanHalf, aspect, view, out var pb, out var zb)
                || !TryProject(wc, eye, right, up, forward, tanHalf, aspect, view, out var pc, out var zc))
                continue;
            var depth = (za + zb + zc) / 3f;
            var ua = 0f;
            var va = 0f;
            var ub = 0f;
            var vb = 0f;
            var uc = 0f;
            var vc = 0f;
            if (uv is not null)
            {
                var ca = CadLookAtlas.CornerUv(uv, mesh.Indices, mesh.Vertices, i);
                var cb = CadLookAtlas.CornerUv(uv, mesh.Indices, mesh.Vertices, i + 1);
                var cc = CadLookAtlas.CornerUv(uv, mesh.Indices, mesh.Vertices, i + 2);
                ua = ca[0];
                va = ca[1];
                ub = cb[0];
                vb = cb[1];
                uc = cc[0];
                vc = cc[1];
            }
            triangles.Add(new PreviewTriangle(
                pa,
                pb,
                pc,
                za,
                zb,
                zc,
                Paint(normals[ia], light, color, material),
                Paint(normals[ib], light, color, material),
                Paint(normals[ic], light, color, material),
                depth,
                atlas,
                ua,
                va,
                ub,
                vb,
                uc,
                vc,
                Albedo(material)));
        }

        var weld = new int[mesh.VertexCount];
        var first = new Dictionary<(int, int, int), int>();
        for (var i = 0; i < mesh.VertexCount; i++)
        {
            var key = Quant(mesh.Vertices[i]);
            if (!first.TryGetValue(key, out var canon))
            {
                canon = i;
                first[key] = i;
            }

            weld[i] = canon;
        }

        var links = new Dictionary<(int, int), List<int>>();
        for (var f = 0; f < faces.Count; f++)
        {
            AddLink(links, weld[faces[f].A], weld[faces[f].B], f);
            AddLink(links, weld[faces[f].B], weld[faces[f].C], f);
            AddLink(links, weld[faces[f].C], weld[faces[f].A], f);
        }

        foreach (var link in links)
        {
            var draw = link.Value.Count == 1;
            if (link.Value.Count == 2)
            {
                var left = faces[link.Value[0]];
                var rightFace = faces[link.Value[1]];
                draw = left.Front != rightFace.Front
                    || Vector3.Dot(left.Normal, rightFace.Normal) < 0.68f;
            }

            if (!draw)
                continue;
            var aWorld = mesh.Vertices[link.Key.Item1];
            var bWorld = mesh.Vertices[link.Key.Item2];
            if (!TryProject(aWorld, eye, right, up, forward, tanHalf, aspect, view, out var a, out var za)
                || !TryProject(bWorld, eye, right, up, forward, tanHalf, aspect, view, out var b, out var zb))
                continue;
            edges.Add(new PreviewEdge(a, b, za, zb));
        }
    }

    private static void LoadLook(
        CadDocument document,
        CadEntity entity,
        EditableMesh mesh,
        List<SKBitmap> atlases,
        out SKBitmap? atlas,
        out float[][]? uv)
    {
        atlas = null;
        uv = null;
        var vertices = mesh.Vertices.ToArray();
        var indices = mesh.Indices.ToArray();
        if (vertices.Length == 0 || indices.Length == 0)
            return;
        if (CadLookAtlas.TryBake(document, vertices, indices, entity, out var baked, out var bakedUv)
            && TryDecode(baked, atlases, out atlas))
            uv = bakedUv;
    }

    private static bool TryDecode(string path, List<SKBitmap> atlases, out SKBitmap? atlas)
    {
        atlas = SKBitmap.Decode(path);
        if (atlas is null)
            return false;
        atlases.Add(atlas);
        return true;
    }

    private static void AddLink(Dictionary<(int, int), List<int>> links, int a, int b, int face)
    {
        if (a == b)
            return;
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

    private static SKColor Albedo(CadResolvedMaterial? material)
    {
        if (material is null)
            return new SKColor(160, 176, 188);
        return new SKColor(Channel(material.Albedo[0]), Channel(material.Albedo[1]), Channel(material.Albedo[2]));
    }

    private static SKColor Tint(SKColor ink, SKColor shaded, SKColor albedo)
    {
        float Scale(byte lit, byte stock) => stock <= 1 ? lit / 255f : lit / (float)stock;
        return new SKColor(
            Channel(ink.Red / 255f * Scale(shaded.Red, albedo.Red)),
            Channel(ink.Green / 255f * Scale(shaded.Green, albedo.Green)),
            Channel(ink.Blue / 255f * Scale(shaded.Blue, albedo.Blue)),
            ink.Alpha);
    }

    private static SKColor Paint(
        Vector3 normal,
        Vector3 light,
        float[]? color,
        CadResolvedMaterial? material)
    {
        if (material is not null)
        {
            CadMaterialShade.EvaluateMeshRgb(material, normal, light, out var r, out var g, out var b);
            return new SKColor(Channel(r), Channel(g), Channel(b));
        }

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

    private static bool TryProject(
        Vector3 world,
        Vector3 eye,
        Vector3 right,
        Vector3 up,
        Vector3 forward,
        float tanHalf,
        float aspect,
        CadView view,
        out Vector2 pixel,
        out float depth)
    {
        var rel = world - eye;
        depth = Vector3.Dot(rel, forward);
        if (depth <= 1e-5f)
        {
            pixel = default;
            return false;
        }

        var x = Vector3.Dot(rel, right) / (depth * tanHalf * aspect);
        var y = Vector3.Dot(rel, up) / (depth * tanHalf);
        pixel = new Vector2(
            (x * 0.5f + 0.5f) * view.PixelWidth,
            (0.5f - y * 0.5f) * view.PixelHeight);
        return true;
    }

    private readonly record struct PreviewTriangle(
        Vector2 A,
        Vector2 B,
        Vector2 C,
        float Za,
        float Zb,
        float Zc,
        SKColor ColorA,
        SKColor ColorB,
        SKColor ColorC,
        float Depth,
        SKBitmap? Atlas,
        float Ua,
        float Va,
        float Ub,
        float Vb,
        float Uc,
        float Vc,
        SKColor Albedo)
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

    private static string SvgHex(PreviewTriangle tri)
    {
        if (tri.Atlas is not { } atlas)
            return tri.Hex;
        var ink = CadLookAtlas.Sample(atlas, (tri.Ua + tri.Ub + tri.Uc) / 3f, (tri.Va + tri.Vb + tri.Vc) / 3f);
        var shaded = new SKColor(
            (byte)((tri.ColorA.Red + tri.ColorB.Red + tri.ColorC.Red) / 3),
            (byte)((tri.ColorA.Green + tri.ColorB.Green + tri.ColorC.Green) / 3),
            (byte)((tri.ColorA.Blue + tri.ColorB.Blue + tri.ColorC.Blue) / 3));
        var tinted = Tint(ink, shaded, tri.Albedo);
        return $"#{tinted.Red:x2}{tinted.Green:x2}{tinted.Blue:x2}";
    }

    private readonly record struct PreviewEdge(Vector2 A, Vector2 B, float Za, float Zb);

    private readonly record struct PreviewFace(int A, int B, int C, Vector3 Normal, bool Front);

    private sealed record PreviewFrame(
        CadView View,
        List<PreviewTriangle> Triangles,
        List<PreviewEdge> Edges,
        List<SKBitmap> Atlases);
}
