using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Shared revision tracking for the editor and headless document clients.</summary>
public static class CadDocumentFile
{
    private sealed record Revision(string Path, string Hash);
    private static readonly ConditionalWeakTable<CadDocument, Revision> Versions = new();

    public static CadDocument Open(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var data = bytes.AsSpan();
        if(data.StartsWith(System.Text.Encoding.UTF8.Preamble))data=data[3..];
        // Retain BOM detection for older UTF-16/32 drawings.
        using var reader = new StreamReader(new MemoryStream(bytes));
        var doc = (data.Length>1 && (data[0] is 0xff or 0xfe or 0)
            ? JsonSerializer.Deserialize<CadDocument>(reader.ReadToEnd(), CadJson.Options)
            : JsonSerializer.Deserialize<CadDocument>(data, CadJson.Options)) ?? throw new InvalidDataException(path);
        if(doc.Definitions!=null || doc.Instances!=null) CadAssembly.Refresh(doc,path);
        Versions.Add(doc, new(Path.GetFullPath(path), Convert.ToHexString(SHA256.HashData(bytes))));
        CadMaterialLibrary.BindFromFile(doc, path);
        return doc;
    }

    public static void Save(CadDocument doc, string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        if (Versions.TryGetValue(doc, out var prior) &&
            string.Equals(prior.Path, path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            if (!File.Exists(path) || prior.Hash != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))
                throw new IOException("The document changed on disk. Reopen it or save a separate draft.");
        }
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var previous = doc.ModifiedAt;
        try
        {
            doc.ModifiedAt = DateTime.UtcNow.ToString("O");
            var library = CadMaterialLibrary.For(doc);
            if (library.Dirty && library.Shapes.Shapes.Count > 0)
                doc.ShapesDocument ??= Path.GetFileName(library.SidecarPath ?? Path.ChangeExtension(path, ".cadshapejson"));
            var bytes = CadAssembly.Serialize(doc,path);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
            CadMaterialLibrary.SaveSidecar(doc, path);
            Versions.AddOrUpdate(doc, new(path, Convert.ToHexString(SHA256.HashData(bytes))));
        }
        catch
        {
            doc.ModifiedAt = previous;
            throw;
        }
        finally { File.Delete(temp); }
    }
}
