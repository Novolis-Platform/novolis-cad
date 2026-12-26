using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Load, emit, and check <c>novolis.cadspec</c> bounds files. Cadspec does not generate geometry.</summary>
public static class CadSpec
{
    public static CadSpecDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var spec = JsonSerializer.Deserialize<CadSpecDocument>(File.ReadAllBytes(path), CadJson.Options)
            ?? throw new InvalidDataException(path);
        Require(spec);
        return spec;
    }

    public static void Save(CadSpecDocument spec, string path)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Require(spec);
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(spec, CadJson.Options));
    }

    public static CadSpecReport CheckFile(string specPath, string? modelPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(specPath);
        specPath = Path.GetFullPath(specPath);
        var spec = Load(specPath);
        var specDir = Path.GetDirectoryName(specPath)!;
        string documentPath;
        if (!string.IsNullOrWhiteSpace(modelPath))
            documentPath = Path.GetFullPath(modelPath);
        else
        {
            if (string.IsNullOrWhiteSpace(spec.Document))
                throw new InvalidOperationException("cadspec.document is required.");
            documentPath = Path.IsPathRooted(spec.Document)
                ? spec.Document
                : Path.GetFullPath(Path.Combine(specDir, spec.Document));
        }

        if (!File.Exists(documentPath))
            throw new InvalidOperationException("Missing CAD document: " + documentPath);

        var report = Check(spec, CadQuery.Load(documentPath));
        report.Spec = specPath;
        report.Document = documentPath;
        return report;
    }

    public static CadSpecReport Check(CadSpecDocument spec, CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(document);
        Require(spec);
        if (!string.Equals(document.Format, "novolis.cad", StringComparison.Ordinal))
            throw new InvalidOperationException("Document is not novolis.cad.");

        var findings = new List<string>();
        var tol = spec.ToleranceM > 0 ? spec.ToleranceM : 0.002;

        if (!string.Equals(spec.Units, "meter", StringComparison.Ordinal))
            findings.Add("cadspec.units must be meter.");
        if (!string.Equals(document.LinearUnit, "meter", StringComparison.Ordinal))
            findings.Add("CAD linearUnit must be meter.");
        if (spec.CoordinateSystem is { } specCs)
        {
            CompareAxis(findings, "handedness", specCs.Handedness, document.CoordinateSystem.Handedness);
            CompareAxis(findings, "upAxis", specCs.UpAxis, document.CoordinateSystem.UpAxis);
            CompareAxis(findings, "forwardAxis", specCs.ForwardAxis, document.CoordinateSystem.ForwardAxis);
        }

        var byName = document.Entities
            .Where(e => !string.IsNullOrWhiteSpace(e.Name))
            .GroupBy(e => e.Name!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

        if (spec.Envelopes is { Count: > 0 })
        {
            foreach (var envelope in spec.Envelopes)
                CheckEnvelope(findings, document, byName, envelope, tol);
        }

        var spaces = document.Entities.Where(e => Kind(e) == "space").ToArray();
        if (spec.Levels is { Count: > 0 })
            CheckLevels(findings, document, spaces, spec.Levels, tol);

        if (spec.Spaces is { Count: > 0 })
        {
            foreach (var want in spec.Spaces)
                CheckSpace(findings, document, spaces, want, tol);
        }

        var openings = document.Entities.Where(e => Kind(e) == "opening").ToArray();
        if (spec.Openings is { Count: > 0 })
        {
            foreach (var want in spec.Openings)
                CheckOpening(findings, openings, want, tol);
        }

        if (spec.Stations is { Count: > 0 })
        {
            foreach (var station in spec.Stations)
                CheckStation(findings, document, byName, station, tol);
        }

        return new CadSpecReport
        {
            Status = findings.Count == 0 ? "pass" : "fail",
            Findings = findings,
        };
    }

    public static CadSpecDocument Emit(CadDocument document, string documentFileName)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(documentFileName);
        var spec = new CadSpecDocument
        {
            Name = string.IsNullOrWhiteSpace(document.Name) ? Path.GetFileNameWithoutExtension(documentFileName) : document.Name,
            Document = Path.GetFileName(documentFileName),
            Units = "meter",
            CoordinateSystem = document.CoordinateSystem,
            ToleranceM = 0.002,
            Notes = "Emitted from CAD geometry. Envelopes, levels, spaces, and openings are measurements. Stations and design limits still need to be stated.",
            Envelopes = [],
            Levels = [],
            Spaces = [],
            Openings = [],
        };

        if (CadSpecMeasure.TryGetAll(document, out var all))
        {
            spec.Envelopes.Add(new CadSpecEnvelope
            {
                Id = "measured-all",
                Mode = "inside",
                Scope = "all",
                Min = Vec(all.Min),
                Max = Vec(all.Max),
            });
        }

        var spaces = document.Entities.Where(e => Kind(e) == "space").ToArray();
        foreach (var group in spaces.GroupBy(e => e.Level).OrderBy(g => g.Key))
        {
            var floors = group
                .Select(space => CadSpecMeasure.TryGet(document, space, out var box) ? box.Min.Y : float.NaN)
                .Where(y => !float.IsNaN(y))
                .OrderBy(y => y)
                .ToArray();
            if (floors.Length == 0)
                continue;
            spec.Levels.Add(new CadSpecLevel
            {
                Id = "level-" + group.Key.ToString(CultureInfo.InvariantCulture),
                Index = group.Key,
                ElevationM = floors[floors.Length / 2],
            });
        }

        foreach (var space in spaces.OrderBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.Level))
        {
            var item = new CadSpecSpace
            {
                Id = space.Name ?? "",
                Level = space.Level,
                HeightM = space.Height > 0 ? space.Height : null,
            };
            if (CadSpecMeasure.TryGet(document, space, out var box))
            {
                item.Min = Vec(box.Min);
                item.Max = Vec(box.Max);
            }

            spec.Spaces.Add(item);
        }

        foreach (var opening in document.Entities.Where(e => Kind(e) == "opening").OrderBy(o => o.Name, StringComparer.Ordinal))
        {
            var item = new CadSpecOpening
            {
                Id = opening.Name ?? "",
                Level = opening.Level,
            };
            var connects = Connects(opening);
            if (connects.Length == 2)
                item.Connects = [.. connects];
            if (TryPropNumber(opening, "clearWidth", out var width))
                item.ClearWidthM = width;
            if (TryPropNumber(opening, "clearHeight", out var height))
                item.ClearHeightM = height;
            spec.Openings.Add(item);
        }

        return spec;
    }

    public static CadSpecDocument EmitFile(string cadPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        cadPath = Path.GetFullPath(cadPath);
        return Emit(CadQuery.Load(cadPath), cadPath);
    }

    static void CheckEnvelope(
        List<string> findings,
        CadDocument document,
        Dictionary<string, CadEntity[]> byName,
        CadSpecEnvelope envelope,
        double defaultTol)
    {
        var id = envelope.Id;
        if (string.IsNullOrWhiteSpace(id))
        {
            findings.Add("envelope: missing id");
            return;
        }

        if (envelope.Min is not { Length: >= 3 } || envelope.Max is not { Length: >= 3 })
        {
            findings.Add($"envelope {id}: min and max must be vec3");
            return;
        }

        var envTol = envelope.ToleranceM is > 0 ? envelope.ToleranceM.Value : defaultTol;
        var scope = envelope.Scope ?? (envelope.Entities is { Count: > 0 } ? "entities" : "all");
        CadQueryBounds measured;
        if (scope == "all")
        {
            if (!CadSpecMeasure.TryGetAll(document, out measured))
            {
                findings.Add($"envelope {id}: no measurable geometry");
                return;
            }
        }
        else if (scope == "entities")
        {
            if (envelope.Entities is not { Count: > 0 })
            {
                findings.Add($"envelope {id}: entities required for scope=entities");
                return;
            }

            var boxMin = new Vector3(float.MaxValue);
            var boxMax = new Vector3(float.MinValue);
            var any = false;
            foreach (var name in envelope.Entities)
            {
                if (!byName.TryGetValue(name, out var hits))
                {
                    findings.Add($"envelope {id}: missing entity {name}");
                    continue;
                }

                foreach (var hit in hits)
                {
                    if (!CadSpecMeasure.TryGet(document, hit, out var part))
                        continue;
                    boxMin = Vector3.Min(boxMin, part.Min);
                    boxMax = Vector3.Max(boxMax, part.Max);
                    any = true;
                }
            }

            if (!any)
            {
                findings.Add($"envelope {id}: no measurable geometry");
                return;
            }

            measured = new CadQueryBounds(boxMin, boxMax);
        }
        else
        {
            findings.Add($"envelope {id}: unknown scope {scope}");
            return;
        }

        if (envelope.Mode == "inside")
        {
            for (var i = 0; i < 3; i++)
            {
                if (Axis(measured.Min, i) < envelope.Min[i] - envTol)
                    findings.Add($"envelope {id}: min[{AxisName(i)}] {Fmt(Axis(measured.Min, i))} < {Fmt(envelope.Min[i])}");
                if (Axis(measured.Max, i) > envelope.Max[i] + envTol)
                    findings.Add($"envelope {id}: max[{AxisName(i)}] {Fmt(Axis(measured.Max, i))} > {Fmt(envelope.Max[i])}");
            }
        }
        else if (envelope.Mode == "match")
        {
            for (var i = 0; i < 3; i++)
            {
                if (System.Math.Abs(Axis(measured.Min, i) - envelope.Min[i]) > envTol)
                    findings.Add($"envelope {id}: min[{AxisName(i)}] {Fmt(Axis(measured.Min, i))} != {Fmt(envelope.Min[i])}");
                if (System.Math.Abs(Axis(measured.Max, i) - envelope.Max[i]) > envTol)
                    findings.Add($"envelope {id}: max[{AxisName(i)}] {Fmt(Axis(measured.Max, i))} != {Fmt(envelope.Max[i])}");
            }
        }
        else findings.Add($"envelope {id}: unknown mode {envelope.Mode}");
    }

    static void CheckLevels(List<string> findings, CadDocument document, CadEntity[] spaces, List<CadSpecLevel> levels, double tol)
    {
        var elevations = levels.Select(l => l.ElevationM).ToArray();
        var indexed = levels.Where(l => l.Index is not null).Select(l => l.Index!.Value).ToHashSet();
        foreach (var space in spaces)
        {
            if (!indexed.Contains(space.Level))
                continue;
            if (!CadSpecMeasure.TryGet(document, space, out var box))
                continue;
            if (!elevations.Any(e => System.Math.Abs(box.Min.Y - e) <= tol))
                findings.Add($"space {space.Name} level {space.Level}: floor {Fmt(box.Min.Y)} matches no declared level");
        }
    }

    static void CheckSpace(List<string> findings, CadDocument document, CadEntity[] spaces, CadSpecSpace want, double tol)
    {
        var id = want.Id;
        var hits = spaces.Where(s => s.Name == id && (want.Level is null || s.Level == want.Level)).ToArray();
        if (hits.Length == 0)
        {
            findings.Add(want.Level is null ? $"space {id}: missing" : $"space {id} level {want.Level}: missing");
            return;
        }

        if (hits.Length > 1)
        {
            findings.Add(want.Level is null ? $"space {id}: ambiguous without level" : $"space {id} level {want.Level}: duplicate");
            return;
        }

        var space = hits[0];
        if (want.HeightM is { } height && System.Math.Abs(space.Height - height) > tol)
            findings.Add($"space {id}: height {Fmt(space.Height)} != {Fmt(height)}");
        if (want.Min is { Length: >= 3 } && want.Max is { Length: >= 3 })
        {
            if (!CadSpecMeasure.TryGet(document, space, out var box))
                findings.Add($"space {id}: no geometry");
            else
            {
                for (var i = 0; i < 3; i++)
                {
                    if (System.Math.Abs(Axis(box.Min, i) - want.Min[i]) > tol)
                        findings.Add($"space {id}: min[{AxisName(i)}] {Fmt(Axis(box.Min, i))} != {Fmt(want.Min[i])}");
                    if (System.Math.Abs(Axis(box.Max, i) - want.Max[i]) > tol)
                        findings.Add($"space {id}: max[{AxisName(i)}] {Fmt(Axis(box.Max, i))} != {Fmt(want.Max[i])}");
                }
            }
        }
    }

    static void CheckOpening(List<string> findings, CadEntity[] openings, CadSpecOpening want, double tol)
    {
        var id = want.Id;
        var hits = openings.Where(o => o.Name == id).ToArray();
        if (hits.Length == 0)
        {
            findings.Add($"opening {id}: missing");
            return;
        }

        if (hits.Length > 1)
        {
            findings.Add($"opening {id}: duplicate");
            return;
        }

        var opening = hits[0];
        if (want.Level is { } level && opening.Level != level)
            findings.Add($"opening {id}: level {opening.Level} != {level}");
        if (want.Connects is { Count: > 0 })
        {
            var expected = want.Connects.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var actual = Connects(opening).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            if (expected.Length != actual.Length || !expected.SequenceEqual(actual, StringComparer.Ordinal))
                findings.Add($"opening {id}: connects [{string.Join(",", actual)}] != [{string.Join(",", expected)}]");
        }

        CheckClear(findings, opening, want.ClearWidthM, "clearWidth", tol);
        CheckClear(findings, opening, want.ClearHeightM, "clearHeight", tol);
    }

    static void CheckStation(
        List<string> findings,
        CadDocument document,
        Dictionary<string, CadEntity[]> byName,
        CadSpecStation station,
        double defaultTol)
    {
        var id = station.Id;
        if (!byName.TryGetValue(station.Entity, out var hits) || hits.Length == 0)
        {
            findings.Add($"station {id}: missing entity {station.Entity}");
            return;
        }

        var boxMin = new Vector3(float.MaxValue);
        var boxMax = new Vector3(float.MinValue);
        var any = false;
        foreach (var hit in hits)
        {
            if (!CadSpecMeasure.TryGet(document, hit, out var part))
                continue;
            boxMin = Vector3.Min(boxMin, part.Min);
            boxMax = Vector3.Max(boxMax, part.Max);
            any = true;
        }

        if (!any)
        {
            findings.Add($"station {id}: entity {station.Entity} has no geometry");
            return;
        }

        var axis = station.Axis.ToLowerInvariant() switch { "x" => 0, "y" => 1, "z" => 2, _ => -1 };
        if (axis < 0)
        {
            findings.Add($"station {id}: unknown axis {station.Axis}");
            return;
        }

        var mid = (Axis(boxMin, axis) + Axis(boxMax, axis)) / 2;
        var tol = station.ToleranceM is > 0 ? station.ToleranceM.Value : defaultTol;
        if (System.Math.Abs(mid - station.PositionM) > tol)
            findings.Add($"station {id}: {station.Axis} midpoint {Fmt(mid)} != {Fmt(station.PositionM)}");
    }

    static void CheckClear(List<string> findings, CadEntity opening, double? expected, string cadKey, double tol)
    {
        if (expected is null)
            return;
        if (!TryPropNumber(opening, cadKey, out var got) && !TryMeasureClear(opening, cadKey, out got))
        {
            findings.Add($"opening {opening.Name}: missing {cadKey}");
            return;
        }

        if (System.Math.Abs(got - expected.Value) > tol)
            findings.Add($"opening {opening.Name}: {cadKey} {Fmt(got)} != {Fmt(expected.Value)}");
    }

    static string[] Connects(CadEntity opening)
    {
        if (opening.Properties is not null
            && opening.Properties.TryGetValue("connects", out var connects)
            && connects.ValueKind == JsonValueKind.Array)
        {
            return connects.EnumerateArray()
                .Select(x => x.GetString() ?? "")
                .Where(x => x.Length > 0)
                .ToArray();
        }

        return [];
    }

    static bool TryMeasureClear(CadEntity opening, string cadKey, out double value)
    {
        value = 0;
        if (cadKey == "clearHeight" && opening.Height > 0)
        {
            value = opening.Height;
            return true;
        }

        if (cadKey != "clearWidth")
            return false;

        if (opening.Leaves is { Count: > 0 })
        {
            value = opening.Leaves.Sum(leaf => leaf.Width);
            return value > 0;
        }

        return false;
    }

    static bool TryPropNumber(CadEntity entity, string key, out double value)
    {
        value = 0;
        if (entity.Properties is null || !entity.Properties.TryGetValue(key, out var n) || n.ValueKind != JsonValueKind.Number)
            return false;
        value = n.GetDouble();
        return true;
    }

    static void Require(CadSpecDocument spec)
    {
        if (!string.Equals(spec.Format, "novolis.cadspec", StringComparison.Ordinal))
            throw new InvalidOperationException("Expected format=novolis.cadspec.");
        if (spec.SchemaVersion != 1)
            throw new InvalidOperationException("Unsupported cadspec schemaVersion.");
        if (string.IsNullOrWhiteSpace(spec.Name))
            throw new InvalidOperationException("cadspec.name is required.");
    }

    static void CompareAxis(List<string> findings, string key, string spec, string cad)
    {
        if (!string.Equals(spec, cad, StringComparison.Ordinal))
            findings.Add($"coordinateSystem.{key} spec={spec} cad={cad}");
    }

    static string Kind(CadEntity entity) => entity.Kind.ToLowerInvariant();

    static double[] Vec(Vector3 v) => [v.X, v.Y, v.Z];

    static double Axis(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;

    static string AxisName(int i) => i == 0 ? "x" : i == 1 ? "y" : "z";

    static string Fmt(double v) => v.ToString("G9", CultureInfo.InvariantCulture);
}
