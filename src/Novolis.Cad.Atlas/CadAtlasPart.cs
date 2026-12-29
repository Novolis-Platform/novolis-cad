using System.Numerics;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Atlas;

public sealed class CadAtlasPart
{
    public required CadEntity Entity { get; init; }

    public required Vector3[] Vertices { get; init; }

    public required int[] Triangles { get; init; }

    public required Vector3 Lo { get; init; }

    public required Vector3 Hi { get; init; }

    public required int Color { get; init; }

    public string Name => Entity.Name ?? Entity.Id.ToString("N");

    public CadAtlasPart WithMesh(Vector3[] vertices, int[] triangles) => new()
    {
        Entity = Entity,
        Vertices = vertices,
        Triangles = triangles,
        Lo = vertices.Aggregate(Vector3.Min),
        Hi = vertices.Aggregate(Vector3.Max),
        Color = Color,
    };
}

internal static class CadAtlasGeom
{
    public static Vector3 Vec(float[] a) => new(a[0], a[1], a[2]);

    public static Vector3 Pad(float[]? pad) => pad is { Length: >= 3 } ? Vec(pad) : Vector3.Zero;

    public static bool HasProperty(CadEntity entity, string key) =>
        entity.Properties is not null && entity.Properties.ContainsKey(key);

    public static bool Matches(CadDocument document, CadAtlasPart part, CadAtlasFilter? filter)
    {
        if (filter is null)
            return true;
        if (filter.Any is { Count: > 0 })
            return filter.Any.Any(item => Matches(document, part, item)) && MatchesLeaf(document, part, WithoutAny(filter));
        return MatchesLeaf(document, part, filter);
    }

    static CadAtlasFilter WithoutAny(CadAtlasFilter filter) => new()
    {
        NamePrefix = filter.NamePrefix,
        NameContains = filter.NameContains,
        NameSuffix = filter.NameSuffix,
        NameEquals = filter.NameEquals,
        Tags = filter.Tags,
        Layers = filter.Layers,
        Spaces = filter.Spaces,
        Assemblies = filter.Assemblies,
        EntityIds = filter.EntityIds,
        HasProperty = filter.HasProperty,
        Level = filter.Level,
    };

    static bool MatchesLeaf(CadDocument document, CadAtlasPart part, CadAtlasFilter filter)
    {
        var name = part.Name;
        if (filter.NamePrefix is { Count: > 0 } && !filter.NamePrefix.Any(name.StartsWith))
            return false;
        if (filter.NameContains is { Count: > 0 } && !filter.NameContains.Any(name.Contains))
            return false;
        if (filter.NameSuffix is { Count: > 0 } && !filter.NameSuffix.Any(name.EndsWith))
            return false;
        if (filter.NameEquals is { Count: > 0 } && !filter.NameEquals.Any(n => string.Equals(n, name, StringComparison.Ordinal)))
            return false;
        if (filter.EntityIds is { Count: > 0 } && !filter.EntityIds.Contains(part.Entity.Id))
            return false;
        if (filter.HasProperty is { Count: > 0 } && !filter.HasProperty.Any(key => HasProperty(part.Entity, key)))
            return false;
        if (filter.Level is { } level && part.Entity.Level != level)
            return false;
        if (filter.Tags is { Count: > 0 } && (part.Entity.Tags is null || !filter.Tags.Any(tag => CadClassification.HasTag(part.Entity, tag))))
            return false;
        if (filter.Layers is { Count: > 0 })
        {
            var layer = document.Layers.FirstOrDefault(l => l.Id == part.Entity.LayerId);
            if (layer is null || !filter.Layers.Any(n => string.Equals(n, layer.Name, StringComparison.OrdinalIgnoreCase)))
                return false;
        }

        if (filter.Spaces is { Count: > 0 })
        {
            var ids = CadClassification.SpaceMembership(part.Entity);
            var spaces = document.Entities.Where(e => e.Kind == "space" && e.Name is not null && filter.Spaces.Contains(e.Name)).Select(e => e.Id).ToHashSet();
            if (!ids.Any(spaces.Contains) && !(part.Entity.Kind == "space" && part.Entity.Name is not null && filter.Spaces.Contains(part.Entity.Name)))
                return false;
        }

        return true;
    }

    public static CadAtlasPart? Crop(CadAtlasPart part, Vector3 lo, Vector3 hi)
    {
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (var i = 0; i < part.Triangles.Length; i += 3)
        {
            var poly = new List<Vector3>
            {
                part.Vertices[part.Triangles[i]],
                part.Vertices[part.Triangles[i + 1]],
                part.Vertices[part.Triangles[i + 2]],
            };
            for (var axis = 0; axis < 3; axis++)
            {
                foreach (var side in new[] { -1, 1 })
                {
                    if (poly.Count == 0)
                        break;
                    var limit = side < 0 ? Axis(lo, axis) : Axis(hi, axis);
                    var clipped = new List<Vector3>();
                    var a = poly[^1];
                    foreach (var b in poly)
                    {
                        var da = side * (Axis(a, axis) - limit);
                        var db = side * (Axis(b, axis) - limit);
                        if ((da > 0) != (db > 0))
                            clipped.Add(Vector3.Lerp(a, b, da / (da - db)));
                        if (db <= 0)
                            clipped.Add(b);
                        a = b;
                    }

                    poly = clipped;
                }
            }

            for (var j = 2; j < poly.Count; j++)
            {
                triangles.Add(vertices.Count);
                triangles.Add(vertices.Count + j - 1);
                triangles.Add(vertices.Count + j);
            }

            vertices.AddRange(poly);
        }

        return triangles.Count == 0 ? null : part.WithMesh(vertices.ToArray(), triangles.ToArray());
    }

    public static CadAtlasPart Weld(CadAtlasPart part, float epsilon = 1e-5f)
    {
        var map = new Dictionary<(int X, int Y, int Z), int>();
        var vertices = new List<Vector3>();
        var remap = new int[part.Vertices.Length];
        for (var i = 0; i < part.Vertices.Length; i++)
        {
            var p = part.Vertices[i];
            var key = ((int)System.Math.Round(p.X / epsilon), (int)System.Math.Round(p.Y / epsilon), (int)System.Math.Round(p.Z / epsilon));
            if (!map.TryGetValue(key, out var index))
            {
                index = vertices.Count;
                map[key] = index;
                vertices.Add(p);
            }

            remap[i] = index;
        }

        var triangles = new List<int>(part.Triangles.Length);
        for (var i = 0; i + 2 < part.Triangles.Length; i += 3)
        {
            var a = remap[part.Triangles[i]];
            var b = remap[part.Triangles[i + 1]];
            var c = remap[part.Triangles[i + 2]];
            if (a == b || b == c || c == a)
                continue;
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        return triangles.Count == 0 ? part : part.WithMesh(vertices.ToArray(), triangles.ToArray());
    }

    public static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    public static int AxisIndex(string axis) => axis.ToLowerInvariant() switch
    {
        "x" => 0,
        "y" => 1,
        _ => 2,
    };

    public static string Slug(string text)
    {
        var chars = text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--", StringComparison.Ordinal))
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        return slug.Trim('-');
    }

    public static string UniqueSlug(string text, HashSet<string> used)
    {
        var slug = Slug(text);
        if (string.IsNullOrWhiteSpace(slug))
            slug = "sheet";
        var candidate = slug;
        var n = 2;
        while (!used.Add(candidate))
            candidate = slug + "-" + n++;
        return candidate;
    }
}
