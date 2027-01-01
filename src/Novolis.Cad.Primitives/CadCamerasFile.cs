using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Load and save <c>&lt;model-name&gt;.cameras.json</c> beside a CAD document.</summary>
public static class CadCamerasFile
{
    public const string Format = "novolis.cameras";

    public static string SiblingPath(string cadPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadPath);
        var full = Path.GetFullPath(cadPath);
        var directory = Path.GetDirectoryName(full) ?? ".";
        return Path.Combine(directory, Path.GetFileNameWithoutExtension(full) + ".cameras.json");
    }

    public static bool TrySiblingPath(CadDocument document, out string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (CadDocumentFile.TryGetPath(document, out var cadPath))
        {
            path = SiblingPath(cadPath);
            return true;
        }

        path = "";
        return false;
    }

    public static CadCamerasDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        using var doc = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        return Read(doc.RootElement, path);
    }

    public static CadCamerasDocument? TryLoadSibling(string cadPath)
    {
        var path = SiblingPath(cadPath);
        return File.Exists(path) ? Load(path) : null;
    }

    public static CadCamerasDocument? TryLoadSibling(CadDocument document)
    {
        if (!TrySiblingPath(document, out var path) || !File.Exists(path))
            return null;
        return Load(path);
    }

    public static void Save(CadCamerasDocument cameras, string path)
    {
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        cameras.Format = Format;
        cameras.SchemaVersion = 1;
        File.WriteAllText(path, JsonSerializer.Serialize(cameras, CadJson.Options));
    }

    public static IReadOnlyList<CadNamedCamera> Select(
        CadCamerasDocument cameras,
        IReadOnlyList<string>? names = null,
        string? group = null)
    {
        ArgumentNullException.ThrowIfNull(cameras);
        IEnumerable<CadNamedCamera> selected = cameras.Cameras;
        if (!string.IsNullOrWhiteSpace(group))
        {
            selected = selected.Where(camera =>
                string.Equals(camera.Group, group.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        if (names is { Count: > 0 } && !IsAll(names))
        {
            var wanted = names
                .Select(name => name.Trim())
                .Where(name => name.Length > 0)
                .ToArray();
            selected = selected.Where(camera =>
                wanted.Any(name => string.Equals(camera.Name, name, StringComparison.OrdinalIgnoreCase)));
            var found = selected.Select(camera => camera.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = wanted.Where(name => !found.Contains(name)).ToArray();
            if (missing.Length > 0)
                throw new InvalidDataException("Camera file has no views named " + string.Join(", ", missing) + ".");
        }

        return selected.ToArray();
    }

    public static bool IsAll(IReadOnlyList<string>? names) =>
        names is { Count: 1 } && string.Equals(names[0].Trim(), "all", StringComparison.OrdinalIgnoreCase);

    static CadCamerasDocument Read(JsonElement root, string path)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return new CadCamerasDocument
            {
                Cameras = root.Deserialize<List<CadNamedCamera>>(CadJson.Options) ?? [],
            };
        }

        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Camera JSON must be an array or an object with cameras or views.");

        if (root.TryGetProperty("cameras", out var cameras) || root.TryGetProperty("views", out cameras))
        {
            var document = root.Deserialize<CadCamerasDocument>(CadJson.Options) ?? new CadCamerasDocument();
            document.Cameras = cameras.Deserialize<List<CadNamedCamera>>(CadJson.Options) ?? [];
            return document;
        }

        throw new InvalidDataException($"Camera JSON '{path}' must be an array or an object with cameras or views.");
    }
}
