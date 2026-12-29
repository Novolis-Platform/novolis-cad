using System.Globalization;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Novolis.Cad.Primitives;
using SkiaSharp;

namespace Novolis.Cad.Atlas;

public sealed class CadAtlasExportOptions
{
    public bool Validated { get; init; }

    public string? PdfName { get; init; } = "Atlas.pdf";

    public Func<CadAtlasIndexRow, string>? Reference { get; init; }

    public Func<CadAtlasJob, string>? DisplayTitle { get; init; }

    public Func<string, HashSet<string>, string>? UniqueSlug { get; init; }
}

public static class CadAtlasExport
{
    public const int Width = 1920;
    public const int Height = 1280;

    public static IReadOnlyList<CadAtlasIndexRow> WriteFile(string atlasPath, string outputDirectory, CadAtlasExportOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(atlasPath);
        atlasPath = Path.GetFullPath(atlasPath);
        var atlas = CadAtlasJson.Load(atlasPath);
        var dir = Path.GetDirectoryName(atlasPath)!;
        var documentPath = Path.GetFullPath(Path.Combine(dir, atlas.Document));
        var document = CadDocumentFile.Open(documentPath);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(documentPath)));
        return Write(atlas, document, hash, outputDirectory, options);
    }

    public static IReadOnlyList<CadAtlasIndexRow> Write(CadAtlasDocument atlas, CadDocument document, string sourceHash, string outputDirectory, CadAtlasExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(document);
        options ??= new CadAtlasExportOptions();
        Directory.CreateDirectory(outputDirectory);
        var jobs = CadAtlasResolver.Resolve(atlas, document);
        var collected = CadAtlasResolver.Collect(atlas, document);
        var png = options.Want("png", atlas);
        var svg = options.Want("svg", atlas);
        var index = new List<CadAtlasIndexRow>();
        var cards = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        using var pdf = options.PdfName is null ? null : SKDocument.CreatePdf(Path.Combine(outputDirectory, options.PdfName));
        foreach (var job in jobs)
        {
            var display = options.DisplayTitle?.Invoke(job) ?? job.Title;
            var slug = options.UniqueSlug?.Invoke(job.Group + " " + display, used) ?? CadAtlasGeom.UniqueSlug(job.Group + " " + display, used);
            var plate = slug + "-sheet";
            var image = slug + "-iso";
            var row = new CadAtlasIndexRow
            {
                Id = job.Id,
                Title = job.Title,
                Group = job.Group,
                Plate = plate + ".png",
                Image = image + ".png",
                PlateSvg = plate + ".svg",
                ImageSvg = image + ".svg",
                Entities = job.Parts.Select(p => p.Entity.Id).ToList(),
                Source = sourceHash,
            };
            row.Reference = options.Reference?.Invoke(row) ?? job.Id;
            if (png)
            {
                DrawPair(atlas, document, collected, job, display, sourceHash, options.Validated, outputDirectory, plate + ".png", image + ".png", pdf);
            }

            if (svg)
            {
                File.WriteAllText(Path.Combine(outputDirectory, plate + ".svg"), SvgOf(atlas, document, collected, job, display, sourceHash, options.Validated, true));
                File.WriteAllText(Path.Combine(outputDirectory, image + ".svg"), SvgOf(atlas, document, collected, job, display, sourceHash, options.Validated, false));
            }

            index.Add(row);
            cards.Add($"<article id='{WebUtility.HtmlEncode(row.Reference)}'><a href='{row.Plate}'><img loading=lazy src='{row.Plate}'></a><a href='{row.Image}'><img loading=lazy src='{row.Image}'></a><p><a href='{row.PlateSvg}'>Sheet</a> · <a href='{row.ImageSvg}'>Drawing</a> · {WebUtility.HtmlEncode(row.Reference)} · {WebUtility.HtmlEncode(job.Id)} · {WebUtility.HtmlEncode(job.Group)} / {WebUtility.HtmlEncode(job.Title)}</p></article>");
        }

        pdf?.Close();
        File.WriteAllText(Path.Combine(outputDirectory, "index.json"), JsonSerializer.Serialize(index.Select(row => new
        {
            row.Id,
            reference = row.Reference,
            Title = row.Title,
            Group = row.Group,
            plate = row.Plate,
            image = row.Image,
            plateSvg = row.PlateSvg,
            imageSvg = row.ImageSvg,
            entities = row.Entities,
            source = row.Source,
        })));
        var title = atlas.Title ?? atlas.Name;
        File.WriteAllText(Path.Combine(outputDirectory, "index.html"),
            "<!doctype html><meta charset=utf-8><title>" + WebUtility.HtmlEncode(title) + " atlas</title><style>body{background:#102b3d;color:white;font:18px system-ui;margin:4%}main{display:grid;gap:24px;grid-template-columns:repeat(auto-fit,minmax(510px,1fr))}article{background:#194051;padding:12px}img{width:50%}a{color:#61d5c4}input{padding:14px;width:60%;margin-bottom:30px}</style><h1>" + WebUtility.HtmlEncode(title) + " / " + (options.Validated ? "Reference" : "Working") + " atlas</h1><p>Model " + sourceHash[..System.Math.Min(12, sourceHash.Length)] + (options.PdfName is null ? "" : " · <a href=" + options.PdfName + ">Drawings PDF</a>") + "</p><input placeholder='Filter' oninput=\"for(let a of document.querySelectorAll('article'))a.hidden=!a.textContent.toLowerCase().includes(this.value.toLowerCase())\"><main>" + string.Join("", cards) + "</main>");
        File.WriteAllText(Path.Combine(outputDirectory, "index.md"), IndexMarkdown(title, sourceHash, options.PdfName, index));
        return index;
    }

    static string IndexMarkdown(string title, string hash, string? pdf, IReadOnlyList<CadAtlasIndexRow> index)
    {
        var lines = new List<string>
        {
            "# " + title,
            "",
            "Model " + hash,
            "",
            pdf is null ? "" : "[Drawings](" + pdf + ")",
            "",
            "| Reference | Subject | Drawing | View | SVG |",
            "|---|---|---|---|---|",
        };
        lines.AddRange(index.Select(row => $"| {row.Reference} | {row.Title.Replace("|", "\\|", StringComparison.Ordinal)} | [Sheet]({row.Plate}) | [Image]({row.Image}) | [Sheet]({row.PlateSvg}) [View]({row.ImageSvg}) |"));
        return string.Join('\n', lines) + "\n";
    }

    static void DrawPair(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, string display, string hash, bool validated, string folder, string plate, string image, SKDocument? pdf)
    {
        foreach (var drawing in new[] { true, false })
        {
            using var bitmap = Compose(atlas, document, collected, job, display, hash, validated, drawing);
            using var snap = SKImage.FromBitmap(bitmap);
            using var encoded = snap.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(Path.Combine(folder, drawing ? plate : image));
            encoded.SaveTo(output);
            if (pdf is null)
                continue;
            var page = pdf.BeginPage(Width, Height);
            page.DrawImage(snap, 0, 0, new SKSamplingOptions());
            pdf.EndPage();
        }
    }

    static string SvgOf(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, string display, string hash, bool validated, bool drawing)
    {
        var frame = Frame(atlas, document, job, drawing);
        return CadAtlasSvg.Plate(atlas, document, collected, job, display, hash, validated, frame.Lo, frame.Hi, frame.Views, frame.Limits, frame.Note);
    }

    static SKBitmap Compose(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, string display, string hash, bool validated, bool drawing)
    {
        var frame = Frame(atlas, document, job, drawing);
        var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColor.Parse(drawing ? "#F3F7F7" : "#102B3D"));
        using var ink = new SKPaint { IsAntialias = true };
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        var fg = drawing ? "#102B3D" : "#FFFFFF";
        var accent = drawing ? "#007D79" : "#61D5C4";
        void Text(string message, float x, float y, float pixels, string color, bool strong = false)
        {
            using var font = new SKFont(strong ? bold : regular, pixels);
            ink.Color = SKColor.Parse(color);
            ink.Style = SKPaintStyle.Fill;
            canvas.DrawText(message, x, y, SKTextAlign.Left, font, ink);
        }

        void Line(float x, float y, float u, float v, string color)
        {
            ink.Color = SKColor.Parse(color);
            ink.StrokeWidth = 2;
            canvas.DrawLine(x, y, u, v, ink);
        }

        Text((atlas.Title ?? atlas.Name).ToUpperInvariant() + "    /    " + job.Group.ToUpperInvariant(), 52, 54, 24, accent, true);
        Text(display, 50, 117, 46, fg, true);
        Text((validated ? "REFERENCE     /     " : "WORKING DESIGN     /     ") + job.Id, 1470, 59, 26, fg, true);
        Text(drawing ? "ORTHOGRAPHIC    •    METRES" : job.Station != null ? "ELEVATION    •    MODEL VIEW" : "AXONOMETRIC    •    MODEL VIEW", 1470, 109, 21, accent);
        Line(52, 148, 1868, 148, accent);
        foreach (var view in frame.Views)
        {
            var cut = job.Floor ?? (drawing && view.Up == -Vector3.UnitX ? job.CutFloor : null);
            if (job.Station == null || !drawing)
            {
                using var raster = CadAtlasRaster.Draw(job.Parts, view.Width, view.Height - 46, view.Right, view.Up, view.Eye, view.Scale, view.Origin, cut, drawing, atlas.ShadeNoiseRgb);
                canvas.DrawBitmap(raster, view.X, view.Y + 44, new SKSamplingOptions());
            }

            if (drawing && job.CutFloor is float walking && view.Up == -Vector3.UnitX)
            {
                var cx = view.X + view.Width / 2f;
                var cy = view.Y + 44 + (view.Height - 46) / 2f;
                var size = frame.Hi - frame.Lo;
                var sx = Span(size, view.Right);
                var sy = Span(size, view.Up);
                canvas.Save();
                canvas.ClipRect(new SKRect(cx - sx * view.Scale / 2, cy - sy * view.Scale / 2, cx + sx * view.Scale / 2, cy + sy * view.Scale / 2));
                CadAtlasRaster.Section(canvas, job.SectionParts ?? job.Parts, Vector3.UnitY, walking + 1.25f, view.Right, view.Up, view.Origin, view.Scale, cx, cy);
                canvas.Restore();
            }

            if (drawing && job.Floor is float level)
            {
                var cx = view.X + view.Width / 2f;
                var cy = view.Y + 44 + (view.Height - 46) / 2f;
                CadAtlasRaster.Section(canvas, job.Parts, Vector3.UnitY, level + 1.25f, view.Right, view.Up, view.Origin, view.Scale, cx, cy);
                DrawDeckMarks(atlas, document, collected, job, canvas, view, accent, fg);
            }

            if (drawing && job.Station is float station)
                CadAtlasRaster.Section(canvas, job.Parts, Vector3.UnitZ, (atlas.StationOriginM ?? 0) - station, view.Right, view.Up, view.Origin, view.Scale, view.X + view.Width / 2f, view.Y + 44 + (view.Height - 46) / 2f);
            Text(view.Caption, view.X + 6, view.Y + 26, 23, accent, true);
            if (drawing && view.Caption != "D    AXONOMETRIC")
                Text($"{Span(frame.Hi - frame.Lo, view.Right):F3} × {Span(frame.Hi - frame.Lo, view.Up):F3} m", view.X + view.Width - 240, view.Y + 26, 21, fg);
        }

        Line(52, 1114, 1868, 1114, accent);
        Text(frame.Limits, 52, 1164, 25, fg, true);
        Text($"{job.Parts.Length} model items    /    {frame.Note}    /    NTS    /    Model {hash[..System.Math.Min(12, hash.Length)]}", 52, 1222, 23, fg);
        Text(validated ? "REFERENCE    /    NOT FOR FABRICATION" : "DRAFT    /    NOT FOR FABRICATION", 1420, 1222, 22, accent, true);
        return bitmap;
    }

    static void DrawDeckMarks(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, SKCanvas canvas, CadAtlasView view, string accent, string fg)
    {
        if (view.Up != -Vector3.UnitX)
            return;
        using var ink = new SKPaint { IsAntialias = true };
        using var bold = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        void Text(string message, float x, float y, float pixels, string color, bool strong)
        {
            using var font = new SKFont(strong ? bold : regular, pixels);
            ink.Color = SKColor.Parse(color);
            ink.Style = SKPaintStyle.Fill;
            canvas.DrawText(message, x, y, SKTextAlign.Left, font, ink);
        }

        void Line(float x, float y, float u, float v, string color)
        {
            ink.Color = SKColor.Parse(color);
            ink.StrokeWidth = 2;
            canvas.DrawLine(x, y, u, v, ink);
        }

        var cx = view.X + view.Width / 2f;
        var cy = view.Y + 44 + (view.Height - 46) / 2f;
        var lo = job.Parts.Select(p => p.Lo).Aggregate(Vector3.Min);
        var hi = job.Parts.Select(p => p.Hi).Aggregate(Vector3.Max);
        if (job.Floor is float deck)
        {
            lo.Y = deck - 0.01f;
            hi.Y = deck + 1.25f;
        }

        foreach (var room in document.Entities.Where(e => e.Kind == "space" && e.Points is { Count: > 0 } && InDeckBand(atlas, e, job)))
        {
            var corners = room.Points!.Select(CadAtlasGeom.Vec).ToArray();
            var centre = (corners.Aggregate(Vector3.Min) + corners.Aggregate(Vector3.Max) - lo - hi) / 2;
            var label = Label(atlas, room.Name ?? "");
            var tx = cx + Vector3.Dot(centre, view.Right) * view.Scale;
            var ty = cy - Vector3.Dot(centre, view.Up) * view.Scale;
            using var font = new SKFont(bold, 17);
            var widthText = font.MeasureText(label);
            ink.Color = SKColor.Parse("#EBFFFFFF");
            canvas.DrawRect(tx - widthText / 2 - 4, ty - 12, widthText + 8, 24, ink);
            Text(label, tx - widthText / 2, ty + 6, 17, fg, true);
        }

        foreach (var callout in atlas.Callouts ?? [])
        {
            if (!TryCalloutBounds(document, collected, job, callout.Entity, out var clo, out var chi))
                continue;
            var pos = (clo + chi - lo - hi) / 2;
            var lx = cx + Vector3.Dot(pos, view.Right) * view.Scale;
            var ly = cy - Vector3.Dot(pos, view.Up) * view.Scale;
            Line(lx, ly, lx, ly - 60, accent);
            Text(callout.Text, lx - 50, ly - 67, 17, accent, true);
        }

        if (atlas.StationTicks is { } ticks && atlas.StationOriginM is { } origin)
        {
            for (var station = ticks.From; station <= ticks.To + 0.001f; station += ticks.Step)
            {
                var xx = (int)(cx + (origin - station) * view.Scale);
                Line(xx, 998, xx, 1010, accent);
                Text(station.ToString(CultureInfo.InvariantCulture), xx - 8, 1038, 17, accent, false);
            }

            if (!string.IsNullOrWhiteSpace(ticks.Caption))
                Text(ticks.Caption, view.X + 8, 1082, 20, accent, false);
        }
    }

    static bool InDeckBand(CadAtlasDocument atlas, CadEntity room, CadAtlasJob job)
    {
        if (atlas.AlwaysLabelSpaces is { Count: > 0 } always && room.Name is not null && always.Contains(room.Name, StringComparer.Ordinal))
            return true;
        if (job.Level is { } level)
            return room.Level == level;
        if (job.Floor is not float deck || room.Points is not { Count: > 0 })
            return true;
        var ys = room.Points.Select(p => p[1]).ToArray();
        var mid = (ys.Min() + ys.Max()) * 0.5f;
        return mid >= deck - 0.6f && mid < deck + 2.4f;
    }

    static bool TryCalloutBounds(CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, string name, out Vector3 lo, out Vector3 hi)
    {
        var part = collected.Values.FirstOrDefault(p => p.Name == name) ?? job.Parts.FirstOrDefault(p => p.Name == name);
        if (part is not null)
        {
            lo = part.Lo;
            hi = part.Hi;
            return true;
        }

        var entity = document.Entities.FirstOrDefault(e => e.Name == name);
        if (entity?.MeshVertices is { Count: > 0 } mesh)
        {
            var vertices = mesh.Select(CadAtlasGeom.Vec).ToArray();
            lo = vertices.Aggregate(Vector3.Min);
            hi = vertices.Aggregate(Vector3.Max);
            return true;
        }

        if (entity?.Center is { Length: >= 3 } center && entity.HalfExtents is { Length: >= 3 } half)
        {
            var c = CadAtlasGeom.Vec(center);
            var h = CadAtlasGeom.Vec(half);
            lo = c - h;
            hi = c + h;
            return true;
        }

        lo = default;
        hi = default;
        return false;
    }

    static string Label(CadAtlasDocument atlas, string name)
    {
        var text = name;
        foreach (var rule in atlas.Labels ?? [])
            text = text.Replace(rule.Name, rule.Text, StringComparison.Ordinal);
        return text;
    }

    static float Span(Vector3 size, Vector3 axis) => Vector3.Dot(size, Vector3.Abs(axis));

    static FrameResult Frame(CadAtlasDocument atlas, CadDocument document, CadAtlasJob job, bool drawing)
    {
        var parts = job.Parts;
        var lo = parts.Select(p => p.Lo).Aggregate(Vector3.Min);
        var hi = parts.Select(p => p.Hi).Aggregate(Vector3.Max);
        if (job.Floor is float deck)
        {
            lo.Y = deck - 0.01f;
            hi.Y = deck + 1.25f;
        }

        if (job.Station is float station)
            lo.Z = hi.Z = (atlas.StationOriginM ?? 0) - station;
        var size = hi - lo;
        var origin = (hi + lo) / 2;
        var originM = (double)(atlas.StationOriginM ?? 0);
        var limits = $"X  {lo.X:F3} to {hi.X:F3}     /     Y  {lo.Y:F3} to {hi.Y:F3}     /     Station  {originM - hi.Z:F3} to {originM - lo.Z:F3} m";
        var shelter = job.Note.Contains("shelter", StringComparison.OrdinalIgnoreCase) || job.Group.Contains("Survival", StringComparison.Ordinal);
        var gear = job.Layout == "equipment" || job.Group.Equals("Equipment", StringComparison.Ordinal);
        var iso = shelter ? Vector3.Normalize(new Vector3(-0.75f, 0, -1)) : gear ? Vector3.Normalize(new Vector3(1, 0, 0.32f)) : Vector3.Normalize(new Vector3(0.55f, 0, 1));
        var rise = Vector3.Normalize(Vector3.Cross(iso, shelter ? new Vector3(-1, 0.78f, 0.75f) : gear ? new Vector3(0.32f, 0.29f, -1) : new Vector3(1, 0.78f, -0.55f)));
        var views = new List<CadAtlasView>();
        CadAtlasView View(int x, int y, int width, int height, Vector3 right, Vector3 up, string caption)
        {
            var look = Vector3.Normalize(Vector3.Cross(up, right));
            var scale = System.Math.Min((width - 50) / System.Math.Max(0.001f, Span(size, right)), (height - 70) / System.Math.Max(0.001f, Span(size, up)));
            if (!drawing && job.Floor == null && job.Station == null)
            {
                var projected = parts.SelectMany(p => p.Vertices).Select(p => new Vector3(Vector3.Dot(p, right), Vector3.Dot(p, up), 0));
                var delta = projected.Aggregate(Vector3.Max) - projected.Aggregate(Vector3.Min);
                scale = System.Math.Min((width - 80) / System.Math.Max(0.001f, delta.X), (height - 90) / System.Math.Max(0.001f, delta.Y));
            }

            var view = new CadAtlasView(drawing, x, y, width, height, right, up, look, scale, origin, caption);
            views.Add(view);
            return view;
        }

        if (gear && drawing)
            View(52, 175, 1816, 925, Vector3.UnitX, Vector3.UnitY, "FRONT    /    As seen from the crossing");
        else if (job.Station != null)
            View(52, 175, 1816, 925, -Vector3.UnitX, Vector3.UnitY, drawing ? "TRANSVERSE CUT    /    Looking aft    /    Starboard left" : "SELECTED CROSSING PARTS    /    Looking aft");
        else if (!drawing)
            View(52, 173, 1816, 925, iso, rise, "");
        else if (job.Floor != null)
            View(52, 180, 1816, 886, Vector3.UnitZ, -Vector3.UnitX, "PLAN    /    1.25 m above deck    /    Stern left    /    Bow right    /    Port up    /    Starboard down");
        else
        {
            View(52, 186, 1020, 422, Vector3.UnitZ, -Vector3.UnitX, job.Layout == "passage" ? "A    PLAN    /    Cut 1.25 m above deck    /    Bow right    /    Port up" : "A    PLAN    /    Bow right    /    Port up");
            View(52, 654, 1020, 422, Vector3.UnitZ, Vector3.UnitY, "B    STARBOARD    /    Bow right");
            View(1110, 186, 758, 422, -Vector3.UnitX, Vector3.UnitY, "C    LOOKING AFT    /    Port right");
            View(1110, 654, 758, 422, iso, rise, "D    AXONOMETRIC");
        }

        return new FrameResult(lo, hi, limits, job.Note, views);
    }

    sealed record FrameResult(Vector3 Lo, Vector3 Hi, string Limits, string Note, IReadOnlyList<CadAtlasView> Views);
}

static class CadAtlasOutput
{
    public static bool Want(this CadAtlasExportOptions options, string kind, CadAtlasDocument atlas) =>
        atlas.Outputs is not { Count: > 0 } || atlas.Outputs.Contains(kind, StringComparer.OrdinalIgnoreCase);
}
