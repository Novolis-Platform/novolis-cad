using System.Text.Json;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Types.Units;
using Novolis.Cad.Primitives;
using CSMath;

namespace Novolis.Cad.Dxf;

/// <summary>
/// Lifts architectural DXF floor plans into <see cref="CadDocument"/> using ACadSharp.
/// Layer-name heuristics map LINE / LWPOLYLINE to walls, spaces, and openings.
/// </summary>
public static class DxfCadImporter
{
    public static DxfImportResult ImportFile(string path, DxfImportOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        options ??= new DxfImportOptions();
        var dxf = DxfReader.Read(path);
        return Import(dxf, options, Path.GetFileNameWithoutExtension(path));
    }

    public static DxfImportResult ImportStream(Stream stream, DxfImportOptions? options = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new DxfImportOptions();
        var dxf = DxfReader.Read(stream);
        return Import(dxf, options, name ?? "dxf-import");
    }

    public static DxfImportResult Import(ACadSharp.CadDocument dxf, DxfImportOptions options, string name)
    {
        ArgumentNullException.ThrowIfNull(dxf);
        ArgumentNullException.ThrowIfNull(options);

        var notes = new List<string>();
        var (scale, reason) = ResolveUnitScale(dxf, options, notes);
        notes.Add(reason);

        var wallLayerId = Guid.Parse("d1000000-0000-4000-8000-000000000001");
        var openingLayerId = Guid.Parse("d1000000-0000-4000-8000-000000000002");
        var spaceLayerId = Guid.Parse("d1000000-0000-4000-8000-000000000003");
        var strokeLayerId = Guid.Parse("d1000000-0000-4000-8000-000000000004");

        var doc = new CadDocument
        {
            Name = options.DocumentName ?? name,
            LinearUnit = "meter",
            UnitScaleMeters = 1f,
            CreatedAt = DateTime.UtcNow.ToString("o"),
            ModifiedAt = DateTime.UtcNow.ToString("o"),
            Generator = new CadGenerator { Name = "Novolis.Cad.Dxf", Version = "1" },
        };
        doc.Layers.Add(new CadLayer { Id = wallLayerId, Name = "A-WALL" });
        doc.Layers.Add(new CadLayer { Id = openingLayerId, Name = "A-OPENING" });
        doc.Layers.Add(new CadLayer { Id = spaceLayerId, Name = "A-SPACE" });
        doc.Layers.Add(new CadLayer { Id = strokeLayerId, Name = "A-DRAWING" });

        var acc = new PlanImportAccumulator();
        var planEntities = EnumeratePlanEntities(dxf, notes).ToList();
        ScanPlanEntities(planEntities, doc, spaceLayerId, wallLayerId, scale, options, acc);

        var (walls, openings) = FinalizeImportedWalls(
            doc, wallLayerId, openingLayerId, acc.WallFaces, acc.GapFaces, acc.OpeningClears, options, notes);
        var spaces = acc.Spaces;
        var skipped = acc.Skipped;
        ApplyTextLabels(planEntities, doc, scale);

        var views = LiftDrawingViews(dxf, doc, strokeLayerId, scale, options, notes);
        PersistDrawingViewCatalog(doc, views);
        var strokeCount = doc.Entities.Count(e => e.Kind is "polyline" or "text"
            && e.Properties is not null
            && e.Properties.ContainsKey("nbp.viewId"));
        notes.Add(
            $"Lifted walls={walls} spaces={spaces} openings={openings} strokes={strokeCount} "
            + $"views={views.Count} skipped={skipped}.");

        return new DxfImportResult
        {
            Document = doc,
            UnitScaleMeters = scale,
            UnitReason = reason,
            WallCount = walls,
            SpaceCount = spaces,
            OpeningCount = openings,
            SkippedEntityCount = skipped,
            StrokeCount = strokeCount,
            Views = views,
            Notes = notes,
        };
    }

    private readonly record struct PlanXform(double Ox, double Oy, double Sx, double Sy, double RotRad)
    {
        public static PlanXform Identity { get; } = new(0, 0, 1, 1, 0);
    }

    private static (double X, double Y) Map(PlanXform x, double px, double py)
    {
        var sx = px * x.Sx;
        var sy = py * x.Sy;
        if (System.Math.Abs(x.RotRad) > 1e-12)
        {
            var c = System.Math.Cos(x.RotRad);
            var s = System.Math.Sin(x.RotRad);
            var rx = sx * c - sy * s;
            var ry = sx * s + sy * c;
            sx = rx;
            sy = ry;
        }

        return (sx + x.Ox, sy + x.Oy);
    }

    private static bool NameLooksLikePlan(string name) =>
        name.Contains("PLAN", StringComparison.OrdinalIgnoreCase)
        || name.Contains("FLOOR", StringComparison.OrdinalIgnoreCase)
        || name.Contains("_GF", StringComparison.OrdinalIgnoreCase)
        || name.Contains("-GF", StringComparison.OrdinalIgnoreCase);

    private static bool NameLooksLikeSection(string name) =>
        name.Contains("SECTION", StringComparison.OrdinalIgnoreCase);

    private static bool NameLooksLikeElevation(string name) =>
        name.Contains("ELEV", StringComparison.OrdinalIgnoreCase)
        && !NameLooksLikeSection(name);

    private static bool NameLooksLikeDetailOr3d(string name) =>
        name.Contains("DETAIL", StringComparison.OrdinalIgnoreCase)
        || name.Contains("3D", StringComparison.OrdinalIgnoreCase);

    private static bool NameLooksLikeSectionOrElevation(string name) =>
        NameLooksLikeSection(name)
        || NameLooksLikeElevation(name)
        || NameLooksLikeDetailOr3d(name);

    private static string? ClassifyDrawingViewKind(string blockName)
    {
        if (NameLooksLikeSection(blockName))
            return "section";
        if (NameLooksLikeElevation(blockName))
            return "elevation";
        if (NameLooksLikePlan(blockName))
            return "plan";
        if (NameLooksLikeDetailOr3d(blockName))
            return "detail";
        return null;
    }

    private static PlanXform InsertXform(Insert ins) =>
        new(
            ins.InsertPoint.X,
            ins.InsertPoint.Y,
            ins.XScale == 0 ? 1 : ins.XScale,
            ins.YScale == 0 ? 1 : ins.YScale,
            ins.Rotation * System.Math.PI / 180.0);

    /// <summary>
    /// Model-space entities, exploding plan-like INSERT blocks (common sheet DXF layout).
    /// </summary>
    private static IEnumerable<(Entity Entity, PlanXform Xform)> EnumeratePlanEntities(
        ACadSharp.CadDocument dxf,
        List<string> notes)
    {
        var inserts = dxf.Entities.OfType<Insert>().Where(i => i.Block is not null).ToList();
        var planInserts = inserts.Where(i => NameLooksLikePlan(i.Block!.Name)).ToList();
        if (planInserts.Count == 0)
        {
            planInserts = inserts
                .Where(i => !NameLooksLikeSectionOrElevation(i.Block!.Name))
                .ToList();
        }

        if (planInserts.Count > 0)
        {
            notes.Add(
                $"Exploding {planInserts.Count} plan INSERT block(s): "
                + string.Join(", ", planInserts.Select(i => i.Block!.Name).Distinct()));
            foreach (var ins in planInserts)
            {
                var xform = InsertXform(ins);
                foreach (var e in ins.Block!.Entities)
                    yield return (e, xform);
            }

            yield break;
        }

        foreach (var e in dxf.Entities)
        {
            if (e is Insert)
                continue;
            yield return (e, PlanXform.Identity);
        }
    }

    private static List<DxfDrawingView> LiftDrawingViews(
        ACadSharp.CadDocument dxf,
        CadDocument doc,
        Guid strokeLayerId,
        double scale,
        DxfImportOptions options,
        List<string> notes)
    {
        var inserts = dxf.Entities.OfType<Insert>().Where(i => i.Block is not null).ToList();
        var discovered = new List<(Insert Ins, string Kind, string BlockName)>();
        foreach (var ins in inserts)
        {
            var blockName = ins.Block!.Name;
            var kind = ClassifyDrawingViewKind(blockName);
            if (kind is null || kind is "detail")
                continue;
            discovered.Add((ins, kind, blockName));
        }

        // Prefer one canonical INSERT per kind (first wins) so sheet packs stay tidy.
        var byKind = discovered
            .GroupBy(d => d.Kind, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(d => d.Kind switch
            {
                "plan" => 0,
                "section" => 1,
                "elevation" => 2,
                _ => 9,
            })
            .ToList();

        if (byKind.Count == 0)
        {
            notes.Add("No named PLAN/SECTION/ELEVATION INSERT views for stroke packs.");
            return [];
        }

        notes.Add(
            $"Drawing views: "
            + string.Join(", ", byKind.Select(d => $"{d.Kind}:{d.BlockName}")));

        var views = new List<DxfDrawingView>();
        var kindCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (ins, kind, blockName) in byKind)
        {
            kindCounts.TryGetValue(kind, out var n);
            n++;
            kindCounts[kind] = n;
            var viewId = $"{kind}-{n}";
            var label = HumanViewLabel(kind, blockName);
            var xform = InsertXform(ins);
            var strokes = 0;
            var texts = 0;
            foreach (var entity in ins.Block!.Entities)
            {
                if (TryLiftStrokeEntity(
                        doc, strokeLayerId, entity, xform, scale, options, viewId, kind, ref texts))
                    strokes++;
            }

            views.Add(new DxfDrawingView
            {
                Id = viewId,
                Kind = kind,
                Label = label,
                ScaleHint = null,
                SourceBlockName = blockName,
                StrokeCount = strokes,
                TextCount = texts,
            });
        }

        return views;
    }

    private static string HumanViewLabel(string kind, string blockName) =>
        kind switch
        {
            "plan" => "Ground floor plan",
            "section" => "Section",
            "elevation" => "Elevation",
            _ => blockName,
        };

    private static void PersistDrawingViewCatalog(CadDocument doc, IReadOnlyList<DxfDrawingView> views)
    {
        if (views.Count == 0)
            return;

        doc.Properties ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var payload = views.Select(v => new Dictionary<string, object?>
        {
            ["id"] = v.Id,
            ["kind"] = v.Kind,
            ["label"] = v.Label,
            ["scaleHint"] = v.ScaleHint,
            ["sourceBlockName"] = v.SourceBlockName,
            ["strokeCount"] = v.StrokeCount,
            ["textCount"] = v.TextCount,
        }).ToList();
        doc.Properties["nbp.drawingViews"] = JsonSerializer.SerializeToElement(payload);
    }

    private static bool TryLiftStrokeEntity(
        CadDocument doc,
        Guid strokeLayerId,
        Entity entity,
        PlanXform xform,
        double scale,
        DxfImportOptions options,
        string viewId,
        string viewKind,
        ref int texts)
    {
        var layerName = entity.Layer?.Name ?? "";
        if (Matches(layerName, options.StrokeExcludeLayerHints))
            return false;

        var stroke = ClassifyStrokeStyle(layerName);
        switch (entity)
        {
            case Line line:
            {
                var a = Map(xform, line.StartPoint.X, line.StartPoint.Y);
                var b = Map(xform, line.EndPoint.X, line.EndPoint.Y);
                AddPolylineStroke(
                    doc, strokeLayerId, viewId, viewKind, stroke, layerName, closed: false,
                    [(a.X, a.Y), (b.X, b.Y)], scale);
                return true;
            }
            case LwPolyline poly:
            {
                var pts = poly.Vertices
                    .Select(v => Map(xform, v.Location.X, v.Location.Y))
                    .Select(p => (p.X, p.Y))
                    .ToList();
                if (pts.Count < 2)
                    return false;
                AddPolylineStroke(
                    doc, strokeLayerId, viewId, viewKind, stroke, layerName, poly.IsClosed, pts, scale);
                return true;
            }
            case Arc arc:
            {
                var pts = SampleArc(xform, arc, segments: 24);
                if (pts.Count < 2)
                    return false;
                AddPolylineStroke(
                    doc, strokeLayerId, viewId, viewKind, stroke, layerName, closed: false, pts, scale);
                return true;
            }
            case Circle circle:
            {
                var pts = SampleCircle(xform, circle, segments: 32);
                AddPolylineStroke(
                    doc, strokeLayerId, viewId, viewKind, stroke, layerName, closed: true, pts, scale);
                return true;
            }
            case TextEntity text:
            {
                if (string.IsNullOrWhiteSpace(text.Value))
                    return false;
                var origin = Map(xform, text.InsertPoint.X, text.InsertPoint.Y);
                var height = (float)System.Math.Max(0.05, text.Height * scale);
                AddTextStroke(
                    doc, strokeLayerId, viewId, viewKind, layerName,
                    DxfSpaceTextLabels.CleanLabel(text.Value), origin.X, origin.Y, height, scale);
                texts++;
                return true;
            }
            case MText mtext:
            {
                var raw = string.IsNullOrWhiteSpace(mtext.PlainText) ? mtext.Value : mtext.PlainText;
                if (string.IsNullOrWhiteSpace(raw))
                    return false;
                var origin = Map(xform, mtext.InsertPoint.X, mtext.InsertPoint.Y);
                var height = (float)System.Math.Max(0.05, mtext.Height * scale);
                AddTextStroke(
                    doc, strokeLayerId, viewId, viewKind, layerName,
                    DxfSpaceTextLabels.CleanLabel(raw), origin.X, origin.Y, height, scale);
                texts++;
                return true;
            }
            default:
                return false;
        }
    }

    private static string ClassifyStrokeStyle(string layerName)
    {
        if (Matches(layerName, ["DIM", "ANNOT"]))
            return "dim";
        if (Matches(layerName, ["GRID", "AXIS"]))
            return "dashed";
        if (Matches(layerName, ["WALL", "A-WALL", "ROOF", "ELEV"]))
            return "heavy";
        return "solid";
    }

    private static List<(double X, double Y)> SampleArc(PlanXform xform, Arc arc, int segments)
    {
        var pts = new List<(double X, double Y)>(segments + 1);
        var start = arc.StartAngle;
        var end = arc.EndAngle;
        // ACadSharp angles are radians; ensure sweep progresses forward.
        var sweep = end - start;
        if (sweep <= 1e-9)
            sweep += System.Math.PI * 2;
        for (var i = 0; i <= segments; i++)
        {
            var t = i / (double)segments;
            var ang = start + sweep * t;
            var px = arc.Center.X + arc.Radius * System.Math.Cos(ang);
            var py = arc.Center.Y + arc.Radius * System.Math.Sin(ang);
            pts.Add(Map(xform, px, py));
        }

        return pts;
    }

    private static List<(double X, double Y)> SampleCircle(PlanXform xform, Circle circle, int segments)
    {
        var pts = new List<(double X, double Y)>(segments);
        for (var i = 0; i < segments; i++)
        {
            var ang = System.Math.PI * 2 * i / segments;
            var px = circle.Center.X + circle.Radius * System.Math.Cos(ang);
            var py = circle.Center.Y + circle.Radius * System.Math.Sin(ang);
            pts.Add(Map(xform, px, py));
        }

        return pts;
    }

    private static void AddPolylineStroke(
        CadDocument doc,
        Guid strokeLayerId,
        string viewId,
        string viewKind,
        string stroke,
        string layerName,
        bool closed,
        IReadOnlyList<(double X, double Y)> pts,
        double scale)
    {
        var points = new List<float[]>(pts.Count);
        foreach (var (x, y) in pts)
            points.Add([(float)(x * scale), 0f, (float)(y * scale)]);

        doc.Entities.Add(new CadEntity
        {
            Kind = "polyline",
            Name = $"{viewId}:{layerName}",
            LayerId = strokeLayerId,
            Closed = closed,
            Points = points,
            Properties = ViewProps(viewId, viewKind, stroke, layerName),
        });
    }

    private static void AddTextStroke(
        CadDocument doc,
        Guid strokeLayerId,
        string viewId,
        string viewKind,
        string layerName,
        string text,
        double x,
        double y,
        float height,
        double scale)
    {
        doc.Entities.Add(new CadEntity
        {
            Kind = "text",
            Name = text,
            LayerId = strokeLayerId,
            Height = height,
            Center = [(float)(x * scale), 0f, (float)(y * scale)],
            Properties = ViewProps(viewId, viewKind, "dim", layerName),
        });
    }

    private static Dictionary<string, JsonElement> ViewProps(
        string viewId,
        string viewKind,
        string stroke,
        string layerName) =>
        new(StringComparer.Ordinal)
        {
            ["nbp.viewId"] = JsonSerializer.SerializeToElement(viewId),
            ["nbp.viewKind"] = JsonSerializer.SerializeToElement(viewKind),
            ["nbp.stroke"] = JsonSerializer.SerializeToElement(stroke),
            ["nbp.layer"] = JsonSerializer.SerializeToElement(layerName),
        };

    private static bool IsWallLayer(string layerName, DxfImportOptions options) =>
        Matches(layerName, options.WallLayerHints)
        && !Matches(layerName, options.OpeningLayerHints)
        && !Matches(layerName, options.SpaceLayerHints);

    private static (double Scale, string Reason) ResolveUnitScale(
        ACadSharp.CadDocument dxf,
        DxfImportOptions options,
        List<string> notes)
    {
        if (options.UnitScaleMeters is { } forced && forced > 0)
            return (forced, $"Forced unit scale {forced} m/du.");

        var (spanX, spanY) = MeasurePlanSpan(dxf);
        var longest = System.Math.Max(spanX, spanY);
        notes.Add($"Raw plan span ≈ {spanX:0.##} × {spanY:0.##} drawing-units (header InsUnits={dxf.Header.InsUnits}).");

        var candidates = new (double Scale, string Label)[]
        {
            (0.001, "millimetres"),
            (0.01, "centimetres"),
            (0.0254, "inches"),
            (0.3048, "feet"),
            (1.0, "metres"),
        };

        var headerScale = InsUnitsToMeters(dxf.Header.InsUnits);
        if (headerScale > 0)
        {
            var headerSpan = longest * headerScale;
            // Trust header only when it already looks like a building footprint.
            if (headerSpan is >= 8 and <= 120)
                return (headerScale, $"Header InsUnits → {headerScale} m/du (span {headerSpan:0.#} m).");
        }

        // Score candidates: prefer ~10–60 m longest span (house / small public building).
        (double Scale, string Label, double Span, double Score)? best = null;
        foreach (var (scale, label) in candidates)
        {
            var meters = longest * scale;
            if (meters is < 5 or > 200)
                continue;
            var score = System.Math.Abs(meters - 25.0);
            if (meters is < 10 or > 60)
                score += 20;
            if (best is null || score < best.Value.Score)
                best = (scale, label, meters, score);
        }

        if (best is { } hit)
            return (hit.Scale, $"Auto-detected {hit.Label} ({hit.Scale} m/du) → span {hit.Span:0.#} m.");

        return (0.0254, $"Fallback inches (0.0254 m/du); raw span {longest:0.#} du → {longest * 0.0254:0.#} m.");
    }

    private static double InsUnitsToMeters(UnitsType units) => units switch
    {
        UnitsType.Millimeters => 0.001,
        UnitsType.Centimeters => 0.01,
        UnitsType.Meters => 1.0,
        UnitsType.Inches => 0.0254,
        UnitsType.Feet => 0.3048,
        UnitsType.Yards => 0.9144,
        UnitsType.Kilometers => 1000.0,
        UnitsType.Miles => 1609.344,
        _ => 0,
    };

    private static (double SpanX, double SpanY) MeasurePlanSpan(ACadSharp.CadDocument dxf)
    {
        var minX = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var minY = double.PositiveInfinity;
        var maxY = double.NegativeInfinity;
        var any = false;

        void Acc(double x, double y)
        {
            any = true;
            minX = System.Math.Min(minX, x);
            maxX = System.Math.Max(maxX, x);
            minY = System.Math.Min(minY, y);
            maxY = System.Math.Max(maxY, y);
        }

        // Silent notes sink — span probe must not pollute import notes.
        var sink = new List<string>();
        foreach (var (e, xform) in EnumeratePlanEntities(dxf, sink))
        {
            switch (e)
            {
                case Line l:
                {
                    var a = Map(xform, l.StartPoint.X, l.StartPoint.Y);
                    var b = Map(xform, l.EndPoint.X, l.EndPoint.Y);
                    Acc(a.X, a.Y);
                    Acc(b.X, b.Y);
                    break;
                }
                case LwPolyline pl:
                    foreach (var v in pl.Vertices)
                    {
                        var p = Map(xform, v.Location.X, v.Location.Y);
                        Acc(p.X, p.Y);
                    }

                    break;
            }
        }

        if (!any)
            return (10, 10);
        return (System.Math.Max(0.1, maxX - minX), System.Math.Max(0.1, maxY - minY));
    }

    private static bool TryCollectWallFace(
        List<WallFace> faces,
        (double X, double Y) a,
        (double X, double Y) b,
        double scale,
        DxfImportOptions options,
        float? minLengthOverride = null)
    {
        var ax = (float)(a.X * scale);
        var az = (float)(a.Y * scale);
        var bx = (float)(b.X * scale);
        var bz = (float)(b.Y * scale);
        var dx = bx - ax;
        var dz = bz - az;
        var len = (float)System.Math.Sqrt(dx * dx + dz * dz);
        var minLen = minLengthOverride ?? options.MinWallLengthMeters;
        if (len < minLen)
            return false;

        var tx = dx / len;
        var tz = dz / len;
        faces.Add(new WallFace(
            ax, az, bx, bz, len, tx, tz, -tz, tx, (ax + bx) * 0.5f, (az + bz) * 0.5f));
        return true;
    }

    /// <summary>
    /// Closed 4-vertex wall poche rectangle → one centerline with measured thickness.
    /// </summary>
    private static bool TryAddClosedWallRectangle(
        CadDocument doc,
        Guid layerId,
        List<(double X, double Y)> pts,
        bool closed,
        double scale,
        DxfImportOptions options) =>
        DxfClosedWallRectangle.TryAdd(doc, layerId, pts, closed, scale, options);

    private static int CommitWalls(
        CadDocument doc,
        Guid layerId,
        List<WallFace> faces,
        DxfImportOptions options,
        List<string> notes)
    {
        if (faces.Count == 0)
            return 0;

        if (!options.PairParallelWallFaces)
        {
            foreach (var f in faces)
                AddWallEntity(doc, layerId, f.Ax, f.Az, f.Bx, f.Bz, options.WallThicknessMeters, options);
            return faces.Count;
        }

        var ordered = faces.OrderByDescending(f => f.Len).ToList();
        var used = new bool[ordered.Count];
        var paired = 0;
        var singles = 0;

        for (var i = 0; i < ordered.Count; i++)
        {
            if (used[i]) continue;
            var a = ordered[i];
            var bestJ = -1;
            var bestSep = float.MaxValue;
            for (var j = i + 1; j < ordered.Count; j++)
            {
                if (used[j]) continue;
                var b = ordered[j];
                if (!TryFacePairSeparation(a, b, options, out var sep))
                    continue;
                if (sep < bestSep)
                {
                    bestSep = sep;
                    bestJ = j;
                }
            }

            if (bestJ >= 0)
            {
                used[i] = true;
                used[bestJ] = true;
                var b = ordered[bestJ];
                // Offset face A toward B by half the measured thickness → centerline.
                var side = (b.Mx - a.Mx) * a.Nx + (b.Mz - a.Mz) * a.Nz;
                var sign = side >= 0 ? 1f : -1f;
                var ox = a.Nx * (bestSep * 0.5f) * sign;
                var oz = a.Nz * (bestSep * 0.5f) * sign;
                AddWallEntity(doc, layerId, a.Ax + ox, a.Az + oz, a.Bx + ox, a.Bz + oz, bestSep, options);
                paired++;
            }
            else if (options.KeepUnpairedWallFaces)
            {
                used[i] = true;
                AddWallEntity(doc, layerId, a.Ax, a.Az, a.Bx, a.Bz, options.WallThicknessMeters, options);
                singles++;
            }
            else
            {
                used[i] = true;
            }
        }

        notes.Add($"Wall faces={faces.Count} → paired={paired} singles={singles}.");
        return paired + singles;
    }

    private static bool TryFacePairSeparation(
        WallFace a,
        WallFace b,
        DxfImportOptions options,
        out float sep)
    {
        sep = 0;
        // Parallel: unit tangents nearly collinear.
        var parallel = System.Math.Abs(a.Tx * b.Tx + a.Tz * b.Tz);
        if (parallel < 0.97f)
            return false;

        sep = System.Math.Abs((b.Mx - a.Mx) * a.Nx + (b.Mz - a.Mz) * a.Nz);
        if (sep < options.MinWallThicknessMeters || sep > options.MaxWallThicknessMeters)
            return false;

        // Require midpoints to overlap along the longer face.
        var along = (b.Mx - a.Mx) * a.Tx + (b.Mz - a.Mz) * a.Tz;
        var half = (a.Len + b.Len) * 0.5f;
        if (System.Math.Abs(along) > half * 0.65f)
            return false;

        // Prefer similar lengths (avoid pairing a long exterior with a short stub).
        var lenRatio = a.Len > b.Len ? b.Len / a.Len : a.Len / b.Len;
        return lenRatio >= 0.25f;
    }

    private static void AddWallEntity(
        CadDocument doc,
        Guid layerId,
        float ax,
        float az,
        float bx,
        float bz,
        float thickness,
        DxfImportOptions options) =>
        DxfWallEntityAdd.Add(doc, layerId, ax, az, bx, bz, thickness, options);

    /// <summary>
    /// Collapse near-collinear overlapping wall runs so door gaps are not
    /// painted over by a twin centerline from a second face pair.
    /// </summary>
    private static int MergeCollinearWalls(CadDocument doc, List<string> notes) =>
        DxfWallCollinearMerge.MergeCollinearWalls(doc, notes);

    /// <summary>
    /// Snap near wall endpoints to line–line intersections so face-pair centerlines
    /// form a connected plan graph instead of floating stubs.
    /// </summary>
    private static void JoinWallCorners(CadDocument doc, DxfImportOptions options, List<string> notes)
    {
        const float maxExtend = 0.75f;
        const float nearEnd = 0.75f;
        var walls = doc.Entities
            .Where(e => e.Kind == "wall" && e.A is { Length: >= 3 } && e.B is { Length: >= 3 })
            .ToList();
        var joins = 0;

        for (var i = 0; i < walls.Count; i++)
        {
            for (var j = i + 1; j < walls.Count; j++)
            {
                var a = walls[i];
                var b = walls[j];
                if (!TryWallIntersection(a, b, maxExtend, out var ix, out var iz, out var hitA, out var hitB))
                    continue;

                if (hitA)
                {
                    if (DxfWallEndpointGeometry.EndpointDist(a.A!, ix, iz) <= nearEnd && DxfWallEndpointGeometry.TryMoveEndpoint(a, isA: true, ix, iz))
                        joins++;
                    else if (DxfWallEndpointGeometry.EndpointDist(a.B!, ix, iz) <= nearEnd && DxfWallEndpointGeometry.TryMoveEndpoint(a, isA: false, ix, iz))
                        joins++;
                }

                if (hitB)
                {
                    if (DxfWallEndpointGeometry.EndpointDist(b.A!, ix, iz) <= nearEnd && DxfWallEndpointGeometry.TryMoveEndpoint(b, isA: true, ix, iz))
                        joins++;
                    else if (DxfWallEndpointGeometry.EndpointDist(b.B!, ix, iz) <= nearEnd && DxfWallEndpointGeometry.TryMoveEndpoint(b, isA: false, ix, iz))
                        joins++;
                }
            }
        }

        var welds = DxfWallEndpointWeld.WeldNearbyEndpoints(walls, 0.28f, options);
        var tees = DxfWallEndpointSnap.SnapDanglingToWalls(walls, 0.40f, options);
        if (joins > 0 || welds > 0 || tees > 0)
            notes.Add($"Joined wall corners: intersects={joins} endpoint-welds={welds} T-snaps={tees}.");
    }

    private static bool TryWallIntersection(
        CadEntity a,
        CadEntity b,
        float maxExtend,
        out float ix,
        out float iz,
        out bool hitA,
        out bool hitB)
    {
        ix = iz = 0;
        hitA = hitB = false;
        var ax = a.A![0];
        var az = a.A[2];
        var bx = a.B![0];
        var bz = a.B[2];
        var cx = b.A![0];
        var cz = b.A[2];
        var dx = b.B![0];
        var dz = b.B[2];
        var adx = bx - ax;
        var adz = bz - az;
        var bdx = dx - cx;
        var bdz = dz - cz;
        var alen = (float)System.Math.Sqrt(adx * adx + adz * adz);
        var blen = (float)System.Math.Sqrt(bdx * bdx + bdz * bdz);
        if (alen < 1e-4f || blen < 1e-4f)
            return false;

        var atx = adx / alen;
        var atz = adz / alen;
        var btx = bdx / blen;
        var btz = bdz / blen;
        if (System.Math.Abs(atx * btx + atz * btz) > 0.97f)
            return false; // parallel

        // Solve ax + at * s = cx + bt * t
        var den = atx * btz - atz * btx;
        if (System.Math.Abs(den) < 1e-6f)
            return false;
        var rx = cx - ax;
        var rz = cz - az;
        var s = (rx * btz - rz * btx) / den;
        var t = (rx * atz - rz * atx) / den;
        if (s < -maxExtend || s > alen + maxExtend || t < -maxExtend || t > blen + maxExtend)
            return false;

        ix = ax + atx * s;
        iz = az + atz * s;
        hitA = DxfWallEndpointGeometry.EndpointDist(a.A!, ix, iz) <= maxExtend || DxfWallEndpointGeometry.EndpointDist(a.B!, ix, iz) <= maxExtend;
        hitB = DxfWallEndpointGeometry.EndpointDist(b.A!, ix, iz) <= maxExtend || DxfWallEndpointGeometry.EndpointDist(b.B!, ix, iz) <= maxExtend;
        return hitA || hitB;
    }

    private static bool TryAddSpace(
        CadDocument doc,
        Guid layerId,
        IReadOnlyList<(double X, double Y)> pts,
        double scale,
        DxfImportOptions options,
        string layerName)
    {
        if (pts.Count < 3)
            return false;

        var footprint = pts.Select(p => new float[]
        {
            (float)(p.X * scale),
            0f,
            (float)(p.Y * scale),
        }).ToList();

        // Ignore tiny annotation loops; keep porch / closet scale (≥ 1 m²).
        if (PlanArea(footprint) < 1.0)
            return false;

        doc.Entities.Add(new CadEntity
        {
            Kind = "space",
            Name = InferSpaceName(layerName, doc.Entities.Count(e => e.Kind == "space") + 1),
            Level = 0,
            Height = options.WallHeightMeters,
            Footprint = footprint,
            LayerId = layerId,
        });
        return true;
    }

    private static void ApplyTextLabels(
        List<(Entity Entity, PlanXform Xform)> planEntities,
        CadDocument doc,
        double scale) =>
        DxfSpaceTextLabels.Apply(
            planEntities.Select(p => (p.Entity, new DxfPlanXform(p.Xform.Ox, p.Xform.Oy, p.Xform.Sx, p.Xform.Sy, p.Xform.RotRad))),
            doc,
            scale);

    /// <summary>Keep human room names; drop dims, codes, notes, roof tags.</summary>
    public static bool IsRoomLabel(string text)
    {
        if (text.Length is < 2 or > 28)
            return false;
        if (text.Contains('\'') || text.Contains('"') || text.Contains('′') || text.Contains('″'))
            return false;
        if (LooksLikeDimension(text))
            return false;

        var letters = text.Count(char.IsLetter);
        var digitsOnly = text.Count(char.IsDigit);
        if (letters == 0)
            return false;
        if (digitsOnly >= 3 && letters <= 2)
            return false;

        // Prefer short room names (Kitchen, Master Bath); drop multi-clause notes.
        if (text.Count(c => c == ' ') >= 3 || text.Contains(','))
            return false;

        ReadOnlySpan<string> banned =
        [
            "ROOF", "NOTE", "SCALE", "DETAIL", "SECTION", "ELEV", "PLAN",
            "NORTH", "REV", "SHEET", "DWG", "DRAWING", "TOP OF", "B.O.",
            "BOTTOM", "HEADER", "JOIST", "BEAM", "DIM", "ALSO", "BEARING",
            "SEE ", "TYP.", "TYP ", "CONT.",
        ];
        foreach (var b in banned)
        {
            if (text.Contains(b, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool LooksLikeDimension(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is not ('x' or 'X' or '×'))
                continue;
            var leftDigit = false;
            for (var j = 0; j < i; j++)
            {
                if (char.IsDigit(text[j])) { leftDigit = true; break; }
            }

            var rightDigit = false;
            for (var j = i + 1; j < text.Length; j++)
            {
                if (char.IsDigit(text[j])) { rightDigit = true; break; }
            }

            if (leftDigit && rightDigit)
                return true;
        }

        return false;
    }

    private static string InferSpaceName(string layerName, int index) =>
        layerName.Contains("FOOTPRINT", StringComparison.OrdinalIgnoreCase)
            ? $"Area {index}"
            : $"Room {index}";

    private static double PlanArea(IReadOnlyList<float[]> ring)
    {
        double a = 0;
        for (var i = 0; i < ring.Count; i++)
        {
            var j = (i + 1) % ring.Count;
            a += ring[i][0] * ring[j][2] - ring[j][0] * ring[i][2];
        }

        return System.Math.Abs(a) * 0.5;
    }


        private sealed class PlanImportAccumulator
    {
        public int Spaces { get; set; }
        public int Skipped { get; set; }
        public List<WallFace> WallFaces { get; } = [];
        public List<WallFace> GapFaces { get; } = [];
        public List<(WallFace Face, string Layer)> OpeningClears { get; } = [];
    }

    private static void ScanPlanEntities(
        IEnumerable<(Entity Entity, PlanXform Xform)> planEntities,
        CadDocument doc,
        Guid spaceLayerId,
        Guid wallLayerId,
        double scale,
        DxfImportOptions options,
        PlanImportAccumulator acc)
    {
        foreach (var (entity, xform) in planEntities)
        {
            var layerName = entity.Layer?.Name ?? "";
            if (Matches(layerName, options.ExcludeLayerHints))
            {
                acc.Skipped++;
                continue;
            }

            IngestPlanEntity(entity, xform, layerName, doc, spaceLayerId, wallLayerId, scale, options, acc);
        }
    }

    private static void IngestPlanEntity(
        Entity entity,
        PlanXform xform,
        string layerName,
        CadDocument doc,
        Guid spaceLayerId,
        Guid wallLayerId,
        double scale,
        DxfImportOptions options,
        PlanImportAccumulator acc)
    {
        switch (entity)
        {
            case Line line when IsWallLayer(layerName, options):
                IngestWallLine(line, xform, scale, options, acc);
                break;
            case Line line when Matches(layerName, options.OpeningLayerHints):
                IngestOpeningClearLine(line, xform, layerName, scale, options, acc);
                break;
            case LwPolyline poly:
                IngestLwPolyline(poly, xform, layerName, doc, spaceLayerId, wallLayerId, scale, options, acc);
                break;
            default:
                acc.Skipped++;
                break;
        }
    }

    private static void IngestWallLine(
        Line line,
        PlanXform xform,
        double scale,
        DxfImportOptions options,
        PlanImportAccumulator acc)
    {
        var a = Map(xform, line.StartPoint.X, line.StartPoint.Y);
        var b = Map(xform, line.EndPoint.X, line.EndPoint.Y);
        if (TryCollectWallFace(acc.WallFaces, a, b, scale, options))
            TryCollectWallFace(acc.GapFaces, a, b, scale, options);
        else
            acc.Skipped++;
    }

    private static void IngestOpeningClearLine(
        Line line,
        PlanXform xform,
        string layerName,
        double scale,
        DxfImportOptions options,
        PlanImportAccumulator acc)
    {
        var a = Map(xform, line.StartPoint.X, line.StartPoint.Y);
        var b = Map(xform, line.EndPoint.X, line.EndPoint.Y);
        var faces = new List<WallFace>();
        if (!TryCollectWallFace(
                faces, a, b, scale, options,
                minLengthOverride: options.MinOpeningLengthMeters))
        {
            acc.Skipped++;
            return;
        }

        acc.OpeningClears.Add((faces[0], layerName));
    }

    private static void IngestLwPolyline(
        LwPolyline poly,
        PlanXform xform,
        string layerName,
        CadDocument doc,
        Guid spaceLayerId,
        Guid wallLayerId,
        double scale,
        DxfImportOptions options,
        PlanImportAccumulator acc)
    {
        var pts = poly.Vertices
            .Select(v => Map(xform, v.Location.X, v.Location.Y))
            .ToList();
        if (pts.Count < 2)
        {
            acc.Skipped++;
            return;
        }

        if (poly.IsClosed && (Matches(layerName, options.SpaceLayerHints)
                              || (options.ClosedWallPolylinesAsSpaces
                                  && IsWallLayer(layerName, options))))
        {
            if (TryAddSpace(doc, spaceLayerId, pts, scale, options, layerName))
                acc.Spaces++;
            else
                acc.Skipped++;
            return;
        }

        if (IsWallLayer(layerName, options)
            && TryAddClosedWallRectangle(doc, wallLayerId, pts, poly.IsClosed, scale, options))
        {
            return;
        }

        if (!IsWallLayer(layerName, options))
        {
            acc.Skipped++;
            return;
        }

        var added = 0;
        for (var i = 0; i < pts.Count - 1; i++)
        {
            if (TryCollectWallFace(acc.WallFaces, pts[i], pts[i + 1], scale, options))
                added++;
        }

        if (poly.IsClosed && pts.Count >= 2
            && TryCollectWallFace(acc.WallFaces, pts[^1], pts[0], scale, options))
            added++;

        if (added == 0)
            acc.Skipped++;
    }

    private static (int Walls, int Openings) FinalizeImportedWalls(
        CadDocument doc,
        Guid wallLayerId,
        Guid openingLayerId,
        List<WallFace> wallFaces,
        List<WallFace> gapFaces,
        List<(WallFace Face, string Layer)> openingClears,
        DxfImportOptions options,
        List<string> notes)
    {
        var walls = CommitWalls(doc, wallLayerId, wallFaces, options, notes);
        walls = MergeCollinearWalls(doc, notes);
        JoinWallCorners(doc, options, notes);
        walls = MergeCollinearWalls(doc, notes);
        var openings = DxfCollinearGapMergeApply.MergeAcrossGapsWithOpenings(doc, openingLayerId, options, notes);
        openings += DxfOpeningFaceGaps.Detect(doc, openingLayerId, gapFaces, options, notes);
        openings += DxfOpeningClears.Detect(doc, openingLayerId, openingClears, options, notes);
        walls = doc.Entities.Count(e => e.Kind == "wall");
        return (walls, openings);
    }

    private static bool Matches(string layerName, IReadOnlyList<string> hints) =>
        hints.Any(h => layerName.Contains(h, StringComparison.OrdinalIgnoreCase));
}
