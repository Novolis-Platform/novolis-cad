using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Shared revision tracking for the editor and headless document clients.</summary>
public static class CadDocumentFile
{
    private sealed record Revision(string Path, string Hash);
    private static readonly ConditionalWeakTable<CadDocument, Revision> Versions = new();

    public static bool TryGetPath(CadDocument document, out string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (Versions.TryGetValue(document, out var revision))
        {
            path = revision.Path;
            return true;
        }

        path = "";
        return false;
    }

    public static CadDocument Clone(CadDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, CadJson.Options);
        return JsonSerializer.Deserialize<CadDocument>(bytes, CadJson.Options)
            ?? throw new InvalidDataException("Document clone failed.");
    }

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
        CadLayersSidecar.BindFromFile(doc, path);
        if (doc.Instances is { Count: > 0 })
            CadAssembly.Sync(doc, path);
        CadClassificationAxes.ConfigureShip(doc);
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
        var liveEntities = doc.Entities;
        var saved = false;
        try
        {
            doc.ModifiedAt = DateTime.UtcNow.ToString("O");
            RetargetSidecars(doc, path);
            var library = CadMaterialLibrary.For(doc);
            library.SidecarPath = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + ".cadshapejson");
            if (library.Dirty && library.Shapes.Shapes.Count > 0)
                doc.ShapesDocument ??= Path.GetFileName(library.SidecarPath);
            CadClassificationAxes.ConfigureShip(doc);
            if (CadInsertDisplay.IsExpanded(doc))
                doc.Entities = CadInsertDisplay.Local(doc);
            var bytes = CadAssembly.Serialize(doc,path);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
            CadMaterialLibrary.SaveSidecar(doc, path);
            CadLayersSidecar.Save(doc, path);
            Versions.AddOrUpdate(doc, new(path, Convert.ToHexString(SHA256.HashData(bytes))));
            saved = true;
        }
        catch
        {
            doc.ModifiedAt = previous;
            throw;
        }
        finally
        {
            doc.Entities = liveEntities;
            if (saved && (doc.Definitions != null || doc.Instances != null))
            {
                CadAssembly.Sync(doc, path);
                CadClassificationAxes.ConfigureShip(doc);
            }
            File.Delete(temp);
        }
    }

    private static void RetargetSidecars(CadDocument doc, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        doc.LayersDocument = stem + ".cadlayers.json";
        if (!string.IsNullOrWhiteSpace(doc.ShapesDocument))
            doc.ShapesDocument = stem + ".cadshapejson";
        if (string.IsNullOrWhiteSpace(doc.Name) || doc.Name.Equals("Untitled", StringComparison.OrdinalIgnoreCase))
            doc.Name = stem;
    }
}
