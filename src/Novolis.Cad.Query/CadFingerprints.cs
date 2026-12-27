using System.Security.Cryptography;
using System.Text.Json;
using Novolis.Cad.Primitives;

namespace Novolis.Cad.Query;

/// <summary>Evaluated scene keys. Source provenance is deliberately kept outside these keys.</summary>
public sealed record CadFingerprints(string Geometry, string Physics, string Classification,
    string Appearance, string Lighting, string Camera, string Document)
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    public static string Of<T>(T value)
    {
        using var hash = SHA256.Create();
        using var output = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(output, value, Options);
        output.FlushFinalBlock();
        return Convert.ToHexString(hash.Hash!);
    }

    public static string CacheRoot => Path.GetFullPath(Environment.GetEnvironmentVariable("NOVOLIS_CAD_CACHE")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Novolis","CadCache"));

    // The caller supplies a digest covering the source document and every imported sidecar.
    public static CadFingerprints Cached(string sourceDigest, Func<CadFingerprints> evaluate)
    {
        var key=Of(new { sourceDigest, engine=typeof(CadFingerprints).Assembly.ManifestModule.ModuleVersionId,
            primitives=typeof(CadDocument).Assembly.ManifestModule.ModuleVersionId });
        var path=Path.Combine(Directory.CreateDirectory(Path.Combine(CacheRoot,"scenes")).FullName,key+".json");
        if(File.Exists(path))
        {
            try
            {
                var hit=JsonSerializer.Deserialize<Entry>(File.ReadAllBytes(path));
                if(hit?.Scene!=null && Of(new { key, hit.Scene })==hit.Digest)return hit.Scene;
            }
            catch(JsonException) { /* Regenerate a truncated or invalid entry. */ }
        }
        var scene=evaluate();
        var temp=path+"."+Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(new Entry(scene,Of(new { key, Scene=scene }))));
            File.Move(temp,path,true);
        }
        finally { File.Delete(temp); }
        return scene;
    }

    private sealed record Entry(CadFingerprints Scene,string Digest);

    public static CadFingerprints Evaluate(CadDocument document)
    {
        var scene = CadScene.Prepare(document, _ => true);
        var geometry = Of(scene.Select(s => new { s.EntityId, s.Vertices, s.Indices }));
        var entities = document.Entities;
        var classification = Of(new { document.Layers, document.Properties,
            Items = entities.Select(e => new { e.Id, e.Name, e.Kind, e.Tags, e.SpaceIds, e.ParentId, e.LayerId, e.Level, e.Visible }) });
        var appearance = Of(new { CadMaterialLibrary.For(document).Shapes,
            Items = entities.Select(e => new { e.Id, e.Style, e.Material, e.Coating, e.Faces, e.Color, e.ShapeId }) });
        var lighting = Of(entities.Select(e => new { e.Id, e.Intensity }));
        // Keep all properties and features as a conservative guard for application-defined
        // motion, anchors and render treatments that are invisible in a static scene.
        var physics = Of(new { geometry, classification, document.UnitScaleMeters, document.CoordinateSystem,
            Items = entities.Select(e => new { e.Id, e.Properties, e.Travel, e.Hooks, e.Swing, e.Thickness, e.ConnectsSides }) });
        return new(geometry, physics, classification, appearance, lighting, Of(document.Camera), Of(document));
    }

    public static bool Matches(IReadOnlyDictionary<string,string> recorded, IReadOnlyDictionary<string,string> current) =>
        recorded.Count == current.Count && recorded.All(p => current.TryGetValue(p.Key, out var value) && value == p.Value);
}
