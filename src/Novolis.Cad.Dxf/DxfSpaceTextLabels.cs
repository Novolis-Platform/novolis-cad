using ACadSharp.Entities;
using CSMath;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Dxf;

internal static class DxfSpaceTextLabels
{
    internal static void Apply(
        IEnumerable<(Entity Entity, DxfPlanXform Xform)> planEntities,
        CadDocument doc,
        double scale)
    {
        var labels = CollectLabels(planEntities, scale);
        AssignSpaceNames(doc, labels);
    }

    private static List<(float X, float Z, string Text)> CollectLabels(
        IEnumerable<(Entity Entity, DxfPlanXform Xform)> planEntities,
        double scale)
    {
        var labels = new List<(float X, float Z, string Text)>();
        foreach (var (entity, xform) in planEntities)
        {
            var text = ReadEntityText(entity);
            if (string.IsNullOrWhiteSpace(text))
                continue;

            var clean = CleanLabel(text);
            if (!DxfCadImporter.IsRoomLabel(clean))
                continue;

            var origin = ReadInsertPoint(entity);
            if (origin is null)
                continue;

            var mapped = DxfPlanXformMap.Map(xform, origin.Value.X, origin.Value.Y);
            labels.Add(((float)(mapped.X * scale), (float)(mapped.Y * scale), clean));
        }

        return labels;
    }

    private static string? ReadEntityText(Entity entity) =>
        entity switch
        {
            TextEntity t => t.Value,
            MText mt => string.IsNullOrWhiteSpace(mt.PlainText) ? mt.Value : mt.PlainText,
            _ => null,
        };

    private static XYZ? ReadInsertPoint(Entity entity) =>
        entity switch
        {
            TextEntity t => t.InsertPoint,
            MText mt => mt.InsertPoint,
            _ => null,
        };

    private static void AssignSpaceNames(CadDocument doc, List<(float X, float Z, string Text)> labels)
    {
        foreach (var space in doc.Entities.Where(e => e.Kind == "space"))
        {
            var fp = space.Footprint;
            if (fp is not { Count: >= 3 })
                continue;

            if (!TryBestLabel(fp, labels, out var bestText))
                continue;
            space.Name = bestText;
        }
    }

    private static bool TryBestLabel(
        IReadOnlyList<float[]> footprint,
        List<(float X, float Z, string Text)> labels,
        out string bestText)
    {
        bestText = "";
        var cx = footprint.Average(p => p[0]);
        var cz = footprint.Average(p => p[2]);
        var bestDist = double.MaxValue;
        string? candidate = null;
        foreach (var label in labels)
        {
            var ddx = label.X - cx;
            var ddz = label.Z - cz;
            var d = ddx * ddx + ddz * ddz;
            if (d >= bestDist)
                continue;
            bestDist = d;
            candidate = label.Text;
        }

        if (candidate is null || bestDist >= 16)
            return false;

        bestText = candidate;
        return true;
    }

    internal static string CleanLabel(string raw)
    {
        var s = raw.Replace("\\P", " ", StringComparison.Ordinal)
            .Replace("{", "", StringComparison.Ordinal)
            .Replace("}", "", StringComparison.Ordinal);
        s = StripBackslashCodes(s);
        s = StripPercentCodes(s);
        return string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string StripBackslashCodes(string s)
    {
        while (true)
        {
            var i = s.IndexOf('\\');
            if (i < 0) break;
            var j = s.IndexOf(';', i);
            if (j < 0)
                return s[..i];
            s = s[..i] + s[(j + 1)..];
        }

        return s;
    }

    private static string StripPercentCodes(string s)
    {
        while (true)
        {
            var i = s.IndexOf("%%", StringComparison.Ordinal);
            if (i < 0) break;
            if (i + 2 >= s.Length)
                return s[..i];

            var code = s[i + 2];
            if (code is >= '0' and <= '9')
            {
                var end = i + 3;
                while (end < s.Length && end < i + 5 && char.IsDigit(s[end]))
                    end++;
                s = s[..i] + s[end..];
            }
            else
            {
                s = s[..i] + s[(i + 3)..];
            }
        }

        return s;
    }
}