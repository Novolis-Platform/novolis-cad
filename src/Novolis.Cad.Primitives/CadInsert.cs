using System.Numerics;

namespace Novolis.Cad.Primitives;

/// <summary>Placement of a self-contained <c>.cadjson</c> unit inside a parent document.</summary>
public static class CadInsert
{
    public const string Kind = "insert";

    public static bool Is(CadEntity entity) =>
        entity.Kind.Equals(Kind, StringComparison.OrdinalIgnoreCase);

    public static bool Is(string? kind) =>
        !string.IsNullOrWhiteSpace(kind)
        && kind.Equals(Kind, StringComparison.OrdinalIgnoreCase);

    /// <summary>Create an unresolved insert. Scale stays 1. <paramref name="yawRadians"/> is about +Y.</summary>
    public static CadEntity Create(string name, string source, Vector3 center, float yawRadians = 0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        return new CadEntity
        {
            Kind = Kind,
            Name = name,
            Source = NormalizeSource(source),
            Transform = new CadTransform
            {
                Center = CadVec.From(center),
                RotationY = yawRadians,
            },
        };
    }

    /// <summary>Store a unit path with forward slashes. Relative paths stay relative to the parent file.</summary>
    public static string NormalizeSource(string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        return source.Replace('\\', '/');
    }

    /// <summary>Relative path from the parent document directory to the unit file, using forward slashes.</summary>
    public static string RelativeSource(string parentPath, string unitPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parentPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitPath);
        var parentDir = Path.GetDirectoryName(Path.GetFullPath(parentPath));
        if (string.IsNullOrWhiteSpace(parentDir))
            parentDir = Directory.GetCurrentDirectory();
        var relative = Path.GetRelativePath(parentDir, Path.GetFullPath(unitPath));
        return NormalizeSource(relative);
    }

    /// <summary>Resolve an insert source against the directory of the file that contains it.</summary>
    public static string ResolvePath(string documentPath, string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(documentPath));
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(baseDir, source.Replace('/', Path.DirectorySeparatorChar)));
    }
}
