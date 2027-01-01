using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml;
using Novolis.Cad.Drawing;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Atlas;

internal static class CadAtlasSvg
{
    public static string Plate(CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, string display, string sourceHash, bool validated, Vector3 lo, Vector3 hi, IReadOnlyList<CadAtlasView> views, string limits, string note)
    {
        using var stream = new MemoryStream();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { OmitXmlDeclaration = false, Indent = false, Encoding = new UTF8Encoding(false) });
        writer.WriteStartElement("svg", "http://www.w3.org/2000/svg");
        writer.WriteAttributeString("width", "1920");
        writer.WriteAttributeString("height", "1280");
        writer.WriteAttributeString("viewBox", "0 0 1920 1280");
        writer.WriteAttributeString("data-cad-title", display);
        writer.WriteAttributeString("data-cad-group", job.Group);
        writer.WriteAttributeString("data-cad-source", sourceHash);
        var drawing = views.All(v => v.Drawing);
        Rect(writer, 0, 0, 1920, 1280, drawing ? "#F3F7F7" : "#102B3D");
        var fg = drawing ? "#102B3D" : "#FFFFFF";
        var accent = drawing ? "#007D79" : "#61D5C4";
        Text(writer, (atlas.Title ?? atlas.Name) + "  /  " + job.Group.ToUpperInvariant(), 52, 54, 24, accent, true);
        Text(writer, display, 50, 117, 46, fg, true);
        Text(writer, (validated ? "REFERENCE" : "WORKING DESIGN") + "  /  " + job.Id, 1470, 59, 26, fg, true);
        Text(writer, drawing ? "ORTHOGRAPHIC  /  METRES" : job.Station != null ? "ELEVATION  /  MODEL VIEW" : "AXONOMETRIC  /  MODEL VIEW", 1470, 109, 21, accent, false);
        Line(writer, 52, 148, 1868, 148, accent);
        var welded = job.Parts.Select(p => CadAtlasGeom.Weld(p)).ToArray();
        var geometry = welded.Select(ToDrawable).ToArray();
        foreach (var view in views)
        {
            writer.WriteStartElement("g");
            writer.WriteAttributeString("data-cad-view", view.Caption);
            writer.WriteAttributeString("transform", string.Create(CultureInfo.InvariantCulture, $"translate({view.X} {view.Y + 44})"));
            DrawTechnical(writer, atlas, job, welded, geometry, view, accent);
            writer.WriteEndElement();
            Text(writer, view.Caption, view.X + 6, view.Y + 26, 23, accent, true);
            if (drawing && view.Caption != "D    AXONOMETRIC")
            {
                var size = hi - lo;
                Text(writer, $"{Span(size, view.Right):F3} x {Span(size, view.Up):F3} m", view.X + view.Width - 240, view.Y + 26, 21, fg, false);
            }

            if (drawing && job.Floor is not null)
                DrawDeckMarks(writer, atlas, document, collected, job, view, accent, fg);
        }

        Line(writer, 52, 1114, 1868, 1114, accent);
        Text(writer, limits, 52, 1164, 25, fg, true);
        Text(writer, $"{job.Parts.Length} model items  /  {note}  /  NTS  /  Model {sourceHash[..System.Math.Min(12, sourceHash.Length)]}", 52, 1222, 23, fg, false);
        Text(writer, validated ? "REFERENCE  /  NOT FOR FABRICATION" : "DRAFT  /  NOT FOR FABRICATION", 1420, 1222, 22, accent, true);
        writer.WriteEndElement();
        writer.Flush();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    static void DrawTechnical(XmlWriter writer, CadAtlasDocument atlas, CadAtlasJob job, CadAtlasPart[] welded, DrawableGeometry[] geometry, CadAtlasView view, string accent)
    {
        var stroke = view.Drawing ? "#21485B" : "#D7EEF2";
        var cut = job.Floor ?? (view.Drawing && view.Up == -Vector3.UnitX ? job.CutFloor : null);
        var depth = CadAtlasRaster.Depth(job.Parts, view.Width, view.Height - 46, view.Right, view.Up, view.Eye, view.Scale, view.Origin, cut);
        if (Orientation(view) is { } orientation)
        {
            var byId = welded.GroupBy(p => p.Entity.Id).ToDictionary(g => g.Key, g => g.Last());
            var projected = ViewProjector.ProjectOrthographic(geometry, orientation, ViewProjector.EdgeMode.Silhouette, false);
            foreach (var group in projected.Segments.GroupBy(s => s.SourceEntityId))
            {
                var visible = group.Select(segment => (A: Project(Unmap(segment.A, orientation), view), B: Project(Unmap(segment.B, orientation), view)))
                    .Where(edge => Visible(edge.A, edge.B, depth, view.Width, view.Height - 46))
                    .ToArray();
                if (visible.Length == 0)
                    continue;
                writer.WriteStartElement("g");
                writer.WriteAttributeString("data-cad-id", group.Key.ToString("D"));
                writer.WriteAttributeString("data-cad-name", byId.TryGetValue(group.Key, out var part) ? part.Name : group.First().SourceName);
                foreach (var edge in visible)
                    WriteLine(writer, edge.A, edge.B, stroke, "1.1");
                writer.WriteEndElement();
            }
        }
        else
        {
            foreach (var part in welded)
            {
                var visible = SilhouetteEdges(part, view).Where(edge => Visible(edge.A, edge.B, depth, view.Width, view.Height - 46)).ToArray();
                if (visible.Length == 0)
                    continue;
                writer.WriteStartElement("g");
                writer.WriteAttributeString("data-cad-id", part.Entity.Id.ToString("D"));
                writer.WriteAttributeString("data-cad-name", part.Name);
                foreach (var (a, b) in visible)
                    WriteLine(writer, a, b, stroke, "1.1");
                writer.WriteEndElement();
            }
        }

        if (job.Floor is float deck)
            WriteSections(writer, geometry, view, Vector3.UnitY, deck + 1.25f, accent);
        if (job.CutFloor is float walking)
            WriteSections(writer, (job.SectionParts ?? job.Parts).Select(p => ToDrawable(CadAtlasGeom.Weld(p))).ToArray(), view, Vector3.UnitY, walking + 1.25f, accent);
        if (job.Station is float station)
            WriteSections(writer, geometry, view, Vector3.UnitZ, (atlas.StationOriginM ?? 0) - station, accent);
    }

    static IEnumerable<(Vector3 A, Vector3 B)> SilhouetteEdges(CadAtlasPart part, CadAtlasView view)
    {
        var pts = part.Vertices.Select(p => Project(p, view)).ToArray();
        var faces = new Dictionary<(int, int), List<bool>>();
        for (var i = 0; i < part.Triangles.Length; i += 3)
        {
            var i0 = part.Triangles[i];
            var i1 = part.Triangles[i + 1];
            var i2 = part.Triangles[i + 2];
            var n = Vector3.Cross(part.Vertices[i1] - part.Vertices[i0], part.Vertices[i2] - part.Vertices[i0]);
            var facing = Vector3.Dot(n, view.Eye) >= 0;
            foreach (var (a, b) in new[] { (i0, i1), (i1, i2), (i2, i0) })
            {
                var key = a < b ? (a, b) : (b, a);
                if (!faces.TryGetValue(key, out var list))
                    faces[key] = list = [];
                list.Add(facing);
            }
        }

        foreach (var (edge, facing) in faces)
        {
            if (facing.Count == 1 || facing.Distinct().Count() > 1)
                yield return (pts[edge.Item1], pts[edge.Item2]);
        }
    }

    static void WriteSections(XmlWriter writer, DrawableGeometry[] geometry, CadAtlasView view, Vector3 normal, float offset, string color)
    {
        var plane = DrawingPlane.FromPointNormal(normal * offset, normal);
        foreach (var edge in MeshSectioner.Section(geometry, plane))
            WriteWorldLine(writer, view, edge.A, edge.B, color, "1.6");
    }

    static void WriteWorldLine(XmlWriter writer, CadAtlasView view, Vector3 a, Vector3 b, string color, string width) =>
        WriteLine(writer, Project(a, view), Project(b, view), color, width);

    static bool Visible(Vector3 a, Vector3 b, float[] depth, int w, int h)
    {
        if ((b - a).LengthSquared() < 0.04f)
            return false;
        var mid = (a + b) * 0.5f;
        var x = (int)System.Math.Clamp(mid.X, 0, w - 1);
        var y = (int)System.Math.Clamp(mid.Y, 0, h - 1);
        var front = depth[y * w + x];
        return float.IsNegativeInfinity(front) || mid.Z >= front - 4f;
    }

    static void WriteLine(XmlWriter writer, Vector3 a, Vector3 b, string color, string width)
    {
        writer.WriteStartElement("line");
        writer.WriteAttributeString("x1", a.X.ToString("0.###", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y1", a.Y.ToString("0.###", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("x2", b.X.ToString("0.###", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y2", b.Y.ToString("0.###", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("stroke", color);
        writer.WriteAttributeString("stroke-width", width);
        writer.WriteEndElement();
    }

    static Vector3 Project(Vector3 p, CadAtlasView view)
    {
        var a = p - view.Origin;
        return new Vector3(view.Width * 0.5f + view.Scale * Vector3.Dot(a, view.Right), (view.Height - 46) * 0.5f - view.Scale * Vector3.Dot(a, view.Up), view.Scale * Vector3.Dot(a, view.Eye));
    }

    static StandardViewOrientation? Orientation(CadAtlasView view)
    {
        if (view.Right == Vector3.UnitZ && view.Up == -Vector3.UnitX)
            return StandardViewOrientation.PlanSternLeft;
        if (view.Right == Vector3.UnitZ && view.Up == Vector3.UnitY)
            return StandardViewOrientation.ProfileSternLeft;
        if (view.Right == -Vector3.UnitX && view.Up == Vector3.UnitY)
            return StandardViewOrientation.TransverseLookingAft;
        return null;
    }

    static Vector3 Unmap(ViewProjector.ViewPoint2 point, StandardViewOrientation orientation) => orientation switch
    {
        StandardViewOrientation.PlanSternLeft => new Vector3(-point.V, point.Depth, point.U),
        StandardViewOrientation.ProfileSternLeft => new Vector3(point.Depth, point.V, point.U),
        StandardViewOrientation.TransverseLookingAft => new Vector3(-point.U, point.V, -point.Depth),
        _ => new Vector3(point.Depth, point.V, point.U),
    };

    static DrawableGeometry ToDrawable(CadAtlasPart part) => new()
    {
        SourceEntityId = part.Entity.Id,
        SourceName = part.Name,
        SemanticNodeId = part.Entity.Id.ToString("D"),
        Kind = DrawablePrimitiveKind.Mesh,
        Vertices = part.Vertices,
        Indices = part.Triangles,
        Bounds = new DrawingBounds3(part.Lo, part.Hi),
    };

    static void DrawDeckMarks(XmlWriter writer, CadAtlasDocument atlas, CadDocument document, Dictionary<Guid, CadAtlasPart> collected, CadAtlasJob job, CadAtlasView view, string accent, string fg)
    {
        if (view.Up != -Vector3.UnitX)
            return;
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
            Text(writer, label, tx - label.Length * 4.2f, ty + 6, 17, fg, true);
        }

        foreach (var callout in atlas.Callouts ?? [])
        {
            if (!TryCalloutBounds(document, collected, job, callout.Entity, out var clo, out var chi))
                continue;
            var pos = (clo + chi - lo - hi) / 2;
            var lx = cx + Vector3.Dot(pos, view.Right) * view.Scale;
            var ly = cy - Vector3.Dot(pos, view.Up) * view.Scale;
            Line(writer, lx, ly, lx, ly - 60, accent);
            Text(writer, callout.Text, lx - 50, ly - 67, 17, accent, true);
        }

        if (atlas.StationTicks is { } ticks && atlas.StationOriginM is { } origin)
        {
            for (var station = ticks.From; station <= ticks.To + 0.001f; station += ticks.Step)
            {
                var xx = (int)(cx + (origin - station) * view.Scale);
                Line(writer, xx, 998, xx, 1010, accent);
                Text(writer, station.ToString(CultureInfo.InvariantCulture), xx - 8, 1038, 17, accent, false);
            }

            if (!string.IsNullOrWhiteSpace(ticks.Caption))
                Text(writer, ticks.Caption, view.X + 8, 1082, 20, accent, false);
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

    static void Rect(XmlWriter writer, float x, float y, float w, float h, string fill)
    {
        writer.WriteStartElement("rect");
        writer.WriteAttributeString("x", x.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y", y.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("width", w.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("height", h.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("fill", fill);
        writer.WriteEndElement();
    }

    static void Line(XmlWriter writer, float x, float y, float u, float v, string color)
    {
        writer.WriteStartElement("line");
        writer.WriteAttributeString("x1", x.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y1", y.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("x2", u.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y2", v.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("stroke", color);
        writer.WriteAttributeString("stroke-width", "2");
        writer.WriteEndElement();
    }

    static void Text(XmlWriter writer, string message, float x, float y, float size, string color, bool strong)
    {
        writer.WriteStartElement("text");
        writer.WriteAttributeString("x", x.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("y", y.ToString(CultureInfo.InvariantCulture));
        writer.WriteAttributeString("fill", color);
        writer.WriteAttributeString("font-family", "Segoe UI, sans-serif");
        writer.WriteAttributeString("font-size", size.ToString(CultureInfo.InvariantCulture));
        if (strong)
            writer.WriteAttributeString("font-weight", "700");
        writer.WriteString(message);
        writer.WriteEndElement();
    }
}

internal sealed record CadAtlasView(bool Drawing, int X, int Y, int Width, int Height, Vector3 Right, Vector3 Up, Vector3 Eye, float Scale, Vector3 Origin, string Caption);
