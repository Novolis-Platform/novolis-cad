using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Novolis.Cad.Primitives;

/// <summary>Either inline entities or a pinned document relative to the importing file.</summary>
public sealed record CadDefinition(Guid Id, string Name, List<CadEntity>? Entities = null,
    string? Import = null, string? Sha256 = null);

public sealed record CadInstanceFinish(Guid? ShapeId, string? Material, float[]? Color);

/// <summary>Translation and quarter turns about local Y. Member keys are local definition IDs.</summary>
public sealed record CadInstance(Guid Id, Guid DefinitionId, string Name, float[] Translation,
    Dictionary<Guid,Guid> Members, Guid? LayerId = null, int Level = 0,
    Dictionary<Guid,CadInstanceFinish>? Finishes = null,
    Dictionary<Guid,Dictionary<string,JsonElement>>? Properties = null, Guid? RootMember = null, Dictionary<string,JsonElement>? CommonProperties = null, int QuarterTurns = 0)
{
    public float? Position { get; init; }
    public List<string>? Tags { get; init; }
    public List<Guid>? SpaceIds { get; init; }
}

/// <summary>Expand nested rigid mesh and box assemblies for ordinary editor, collider and rendering APIs.</summary>
public static class CadAssembly
{
    private sealed record Mechanism(List<CadMotion> Tracks, Dictionary<Guid,CadEntity> Parts);
    private sealed record Snapshot(Dictionary<Guid,string> Members, Dictionary<Guid,Mechanism> Movable);
    private static readonly ConditionalWeakTable<CadDocument,Snapshot> Expanded = new();

    public static CadDefinition Import(Guid id,string path)
        => Import(id,Path.GetFullPath(path),path);

    /// <summary>Store a relocatable path from the importing document to the source document.</summary>
    public static CadDefinition Import(Guid id,string path,string importingFile)
    {
        var directory=Path.GetDirectoryName(Path.GetFullPath(importingFile))!;
        var relative=Path.GetRelativePath(directory,
            Path.GetFullPath(path.Replace('\\','/'),directory)).Replace('\\','/');
        path=ResolvePath(importingFile,relative);
        var bytes=File.ReadAllBytes(path);
        return new(id,Parse(bytes).Name,Import:relative,Sha256:Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static string ResolvePath(string owner,string file)
    {
        file=file.Replace('\\','/');
        if(file.StartsWith('/') || file.Contains(':') || Path.IsPathRooted(file) ||
            !file.EndsWith(".cadjson",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a relative .cadjson path");
        var directory=Path.GetDirectoryName(Path.GetFullPath(owner))!;
        var target=Path.GetFullPath(file,directory);
        var current=directory;
        foreach(var segment in Path.GetRelativePath(directory,target).Split(Path.DirectorySeparatorChar).SkipLast(1))
        {
            current=Path.GetFullPath(segment,current);
            if(segment!=".." && new DirectoryInfo(current).LinkTarget!=null)
                throw new InvalidDataException("Linked definition directory");
        }
        if(new FileInfo(target).LinkTarget!=null)throw new InvalidDataException("Linked definition path");
        return target;
    }

    private static CadDocument Parse(byte[] bytes) =>
        JsonSerializer.Deserialize<CadDocument>(bytes,CadJson.Options) ?? throw new InvalidDataException("Empty definition");

    // Save now stamps the default layers catalog beside every document. That companion
    // does not make the definition depend on a second geometry file.
    private static bool IsDefaultLayersSidecar(string? layersDocument, string file) =>
        layersDocument is null ||
        layersDocument.Equals(Path.GetFileNameWithoutExtension(file) + ".cadlayers.json", StringComparison.OrdinalIgnoreCase);

    private static (List<CadEntity> Parts, List<CadMotion> Tracks) Read(CadDefinition definition,CadDocument owner,string path,HashSet<string> active)
    {
        if(definition.Import is not string file)
            return (definition.Entities ?? throw new InvalidDataException("Missing local definition"), []);
        if(definition.Entities!=null)throw new InvalidDataException("Mixed inline and imported geometry");
        var sibling=ResolvePath(path,file);
        var bytes=File.ReadAllBytes(sibling);
        if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(definition.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Definition revision requires approval: "+file);
        var child=Parse(bytes);
        if(child.Format!=owner.Format || child.SchemaVersion!=owner.SchemaVersion ||
            child.UnitScaleMeters!=owner.UnitScaleMeters || child.LinearUnit!=owner.LinearUnit ||
            JsonSerializer.Serialize(child.CoordinateSystem)!=JsonSerializer.Serialize(owner.CoordinateSystem) ||
            child.ShapesDocument!=null || !IsDefaultLayersSidecar(child.LayersDocument, file))
            throw new InvalidDataException("Expected a self-contained definition with matching units and axes: "+file);
        if(active.Count>=16 || !active.Add(sibling))throw new InvalidDataException("Recursive or excessively deep assembly");
        try {return ([..child.Entities,..Resolve(child,sibling,active)], child.Motion ?? []);}
        finally {active.Remove(sibling);}
    }

    private static string Signature(CadEntity e)
    {
        var tags = e.Tags;
        var spaces = e.SpaceIds;
        var layer = e.LayerId;
        var level = e.Level;
        try
        {
            // Ship configure rewrites these on open. Compact save must stay compact.
            e.Tags = null;
            e.SpaceIds = null;
            e.LayerId = null;
            e.Level = 0;
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(e, CadJson.Options)));
        }
        finally
        {
            e.Tags = tags;
            e.SpaceIds = spaces;
            e.LayerId = layer;
            e.Level = level;
        }
    }

    private static IEnumerable<CadEntity> Resolve(CadDocument doc,string path,HashSet<string> active,Dictionary<Guid,Mechanism>? movable=null)
    {
        var definitions=(doc.Definitions??[]).ToDictionary(d=>d.Id,d=>Read(d,doc,path,active));
        var ids=new HashSet<Guid>();
        foreach(var instance in doc.Instances??[])
        {
            if(instance.Id==Guid.Empty || !ids.Add(instance.Id) || instance.Translation is not {Length:3} ||
                !instance.Translation.All(float.IsFinite) || !definitions.TryGetValue(instance.DefinitionId,out var source))
                throw new InvalidDataException("Invalid placement "+instance.Name);
            var (parts, tracks) = source;

            if (instance.Position is float pos && (!float.IsFinite(pos) || pos < 0 || pos > 100 || tracks.Count == 0))
                throw new InvalidDataException("Invalid position for " + instance.Name);
            var keys=parts.Select(p=>p.Id).ToHashSet();
            if(instance.RootMember is Guid root && !keys.Contains(root) || keys.Count==0 || keys.Count!=parts.Count || keys.Contains(Guid.Empty) || !keys.SetEquals(instance.Members.Keys) ||
                instance.Finishes?.Keys.Any(k=>!keys.Contains(k))==true || instance.Properties?.Keys.Any(k=>!keys.Contains(k))==true)
                throw new InvalidDataException("Invalid member map "+instance.Name);
            var transforms = CadMotion.Compose(tracks, instance.Position ?? 0, keys);
            if (tracks.Count > 0)
                movable?.Add(instance.Id, new(tracks, parts.Where(p => transforms.ContainsKey(p.Id)).ToDictionary(p => p.Id)));
            foreach(var part in parts)
                yield return Place(part,instance,transforms);
        }
    }

    private static CadEntity Place(CadEntity part,CadInstance instance,Dictionary<Guid,System.Numerics.Matrix4x4> transforms)
    {
        if(part.Kind is not ("mesh" or "box") || part.A!=null || part.B!=null || part.Center!=null ||
            part.Min!=null || part.Max!=null || part.Footprint!=null || part.SpaceIds?.Count>0 ||
            part.Hooks?.Count>0 || part.HostWallId!=null || part.Leaves!=null || part.Travel!=null ||
            part.LeftId!=null || part.RightId!=null || part.TargetId!=null || part.CutterId!=null)
            throw new InvalidDataException("Unsupported placement geometry "+part.Name);
        var e=JsonSerializer.Deserialize<CadEntity>(JsonSerializer.SerializeToUtf8Bytes(part,CadJson.Options),CadJson.Options)!;
        if (transforms.TryGetValue(part.Id, out var transform)) CadMotion.Transform(e, transform);
        e.SolidOffset=null;
        e.SolidKernel=null; // The definition owns the recipe. Only the copy moves.
        e.Id=instance.Members[part.Id];
        e.Name=instance.Name+(part.Id==instance.RootMember || string.IsNullOrEmpty(part.Name)?"":"-"+part.Name);
        e.LayerId=instance.LayerId??part.LayerId;
        if(instance.Tags is {Count:>0})e.Tags=[..(e.Tags??[]).Union(instance.Tags)];
        if(instance.SpaceIds is {Count:>0})e.SpaceIds=[..instance.SpaceIds];
        e.Level=instance.Level;
        if(part.ParentId is Guid parent)e.ParentId=instance.Members[parent];
        else if(instance.RootMember is Guid root && part.Id!=root && instance.Members.TryGetValue(root,out var rootId))
            e.ParentId=rootId;
        int turns=((instance.QuarterTurns%4)+4)%4;
        if(turns!=0 && e.RotationY!=0)throw new InvalidDataException("Use axis-aligned local stock");
        void Move(float[] point)
        {
            if(point.Length!=3)throw new InvalidDataException("Invalid coordinate");
            for(int k=0;k<turns;k++)(point[0],point[2])=(point[2],-point[0]);
            for(int axis=0;axis<3;axis++)point[axis]+=instance.Translation[axis];
        }
        void Turn(float[] axis)
        {
            if(axis.Length!=3)throw new InvalidDataException("Invalid coordinate");
            for(int k=0;k<turns;k++)(axis[0],axis[2])=(axis[2],-axis[0]);
        }
        if(e.Faces is not null)
        {
            foreach(var face in e.Faces)
            {
                CadFaceTangents.Ensure(face);
                if(face.Sample is {Length:3} sample)Move(sample);
                if(face.Normal is {Length:3} normal)Turn(normal);
                if(face.Right is {Length:3} right)Turn(right);
                if(face.Up is {Length:3} up)Turn(up);
            }
        }
        var origin=e.Points?.FirstOrDefault()?.ToArray();
        if(e.Points is {Count:2})
        {
            Move(e.Points[0]);
            if(turns%2!=0)(e.Points[1][0],e.Points[1][2])=(e.Points[1][2],e.Points[1][0]);
        }
        else if(e.Points!=null || e.Kind=="box")throw new InvalidDataException("Expected centre and half extents");
        if(e.Kind=="mesh" && e.MeshVertices is not {Count:>0})throw new InvalidDataException("Missing mesh");
        foreach(var v in e.MeshVertices??[])Move(v);
        if(turns!=0 && e.Properties?.TryGetValue("weldStock",out var saved)==true)
        {
            // Rectangular stock can be rotated exactly. Rebuild its boundary in the new axes.
            var stock=saved.Deserialize<WeldStock[]>()!;
            var shift=Enumerable.Range(0,3).Select(i=>origin![i]-(stock.Min(b=>b.Low[i])+stock.Max(b=>b.High[i]))/2).ToArray();
            foreach(var bar in stock)
            {
                for(int i=0;i<3;i++){bar.Low[i]+=shift[i];bar.High[i]+=shift[i];}
                Move(bar.Low);Move(bar.High);
                for(int i=0;i<3;i++)
                    if(bar.Low[i]>bar.High[i])(bar.Low[i],bar.High[i])=(bar.High[i],bar.Low[i]);
            }
            CadFeatureSolid.Weld(e,stock);
        }
        if(instance.Finishes?.TryGetValue(part.Id,out var finish)==true)
        {
            e.Material=finish.Material;
            e.ShapeId=finish.ShapeId;
            e.Color=finish.Color?.ToArray();
        }
        if(instance.CommonProperties!=null)
            foreach(var (name,value) in instance.CommonProperties)(e.Properties??=new())[name]=value;
        if(instance.Properties?.TryGetValue(part.Id,out var props)==true)
            foreach(var (name,value) in props)(e.Properties??=new())[name]=value;
        return e;
    }

    public static void Refresh(CadDocument doc,string path)
    {
        var movable = new Dictionary<Guid,Mechanism>();
        var members=Resolve(doc,path,new(StringComparer.OrdinalIgnoreCase){Path.GetFullPath(path)},movable).ToList();
        var originals=Local(doc);
        var ids=originals.Select(e=>e.Id).ToHashSet();
        if(members.Any(e=>e.Id==Guid.Empty || !ids.Add(e.Id)))throw new InvalidDataException("Duplicate assembly member ID");
        var snapshot=new Snapshot(members.ToDictionary(e=>e.Id,Signature), movable);
        doc.Entities=[..originals,..members];
        Expanded.AddOrUpdate(doc,snapshot);
    }

    /// <summary>Rebuild resolved placement copies from the current instance records.</summary>
    public static void Sync(CadDocument doc, string path)
    {
        if (doc.Instances is { Count: > 0 })
        {
            var ids = doc.Instances.SelectMany(instance => instance.Members.Values).ToHashSet();
            doc.Entities.RemoveAll(entity => ids.Contains(entity.Id));
        }

        Expanded.Remove(doc);
        Refresh(doc, path);
    }

    public static IEnumerable<CadInstance> Movable(CadDocument doc) =>
        Expanded.TryGetValue(doc, out var snapshot)
            ? (doc.Instances ?? []).Where(i => snapshot.Movable.ContainsKey(i.Id)) : [];

    /// <summary>Sample an occurrence timeline. The module maps its own position to each track.</summary>
    public static Dictionary<Guid,float> Interpolate(IReadOnlyDictionary<Guid,float> from,
        IReadOnlyDictionary<Guid,float> to, float fraction)
    {
        if (!(fraction >= 0 && fraction <= 1)) throw new ArgumentOutOfRangeException(nameof(fraction));
        return to.ToDictionary(pair => pair.Key, pair => float.Lerp(from[pair.Key], pair.Value, fraction));
    }

    /// <summary>Repose only the affected meshes from their pinned rest geometry, without accumulating rotations.</summary>
    public static void SetPositions(CadDocument doc, IReadOnlyDictionary<Guid, float> positions)
    {
        if (!Expanded.TryGetValue(doc, out var snapshot) || doc.Instances == null ||
            positions.Any(p => !snapshot.Movable.ContainsKey(p.Key) || !(p.Value >= 0 && p.Value <= 100)))
            throw new InvalidDataException("Unknown or fixed assembly occurrence or invalid position");
        var instances = doc.Instances.ToDictionary(i => i.Id);
        var current = doc.Entities.ToDictionary(e => e.Id);
        var replacements = new Dictionary<Guid,CadEntity>();
        foreach (var (id, value) in positions)
        {
            var instance = instances[id];
            var source = snapshot.Movable[id];
            var transforms = CadMotion.Compose(source.Tracks, value, source.Parts.Keys.ToHashSet());
            foreach (var part in source.Parts.Values)
            {
                var member = instance.Members[part.Id];
                if (!current.TryGetValue(member, out var old) || snapshot.Members[member] != Signature(old))
                    throw new InvalidDataException("Cannot pose a removed or directly edited assembly member");
                replacements.Add(member, Place(part, instance, transforms));
            }
        }
        var signatures = replacements.ToDictionary(p => p.Key, p => Signature(p.Value));
        doc.Entities = doc.Entities.Select(e => replacements.GetValueOrDefault(e.Id, e)).ToList();
        doc.Instances = doc.Instances.Select(i => positions.TryGetValue(i.Id, out float value)
            ? i with { Position = value } : i).ToList();
        foreach (var (id, signature) in signatures) snapshot.Members[id] = signature;
        if (doc.States is not { } states) return;
        states.Current = null;
        foreach (var (id, value) in positions)
        {
            var key = $"instance/{id}/position";
            if (states.Values?.ContainsKey(key) == true) states.Values[key] = value;
        }
    }

    private static bool PlacementDiverged(CadDocument doc, Snapshot snapshot)
    {
        var live = doc.Entities.ToDictionary(entity => entity.Id);
        foreach (var (id, digest) in snapshot.Members)
        {
            if (!live.TryGetValue(id, out var entity) || Signature(entity) != digest)
                return true;
        }

        return false;
    }

    private static byte[] Bake(CadDocument doc)
    {
        var saved = doc.Entities;
        doc.Definitions = null;
        doc.Instances = null;
        Expanded.Remove(doc);
        try
        {
            doc.Entities = saved.Select(CadFeatureSolid.Source).ToList();
            return JsonSerializer.SerializeToUtf8Bytes(doc, CadJson.Options);
        }
        finally
        {
            doc.Entities = saved;
        }
    }

    private static List<CadEntity> Local(CadDocument doc)
    {
        if(!Expanded.TryGetValue(doc,out var snapshot))return doc.Entities;
        var remaining=new Dictionary<Guid,string>(snapshot.Members);
        var local=new List<CadEntity>();
        foreach(var e in doc.Entities)
        {
            if(!snapshot.Members.ContainsKey(e.Id)){local.Add(e);continue;}
            if(!remaining.Remove(e.Id,out var digest) || digest!=Signature(e))
                local.Add(e);
        }
        return local;
    }

    internal static byte[] Serialize(CadDocument doc,string path)
    {
        if (Expanded.TryGetValue(doc, out var snapshot) && PlacementDiverged(doc, snapshot))
            return Bake(doc);
        if(doc.Definitions!=null || doc.Instances!=null || Expanded.TryGetValue(doc,out _))Refresh(doc,path);
        var saved=doc.Entities;
        var definitions=doc.Definitions;
        var properties=doc.Properties;
        try
        {
            doc.Entities=Local(doc).Select(CadFeatureSolid.Source).ToList();
            doc.Definitions=definitions?.Select(d=>d with { Entities=d.Entities?.Select(CadFeatureSolid.Source).ToList() }).ToList();
            CompactRegistry(doc);
            return JsonSerializer.SerializeToUtf8Bytes(doc,CadJson.Options);
        }
        finally {doc.Entities=saved;doc.Definitions=definitions;doc.Properties=properties;}
    }

    private static void CompactRegistry(CadDocument doc)
    {
        if (doc.Properties is null
            || !doc.Properties.TryGetValue(CadSemanticRegistry.DocumentPropertyKey, out var element))
            return;

        var registry = element.Deserialize<CadSemanticRegistry>(CadJson.Options);
        if (registry is null)
            return;

        var live = doc.Entities.Select(entity => entity.Id).ToHashSet();
        registry.Parts.RemoveAll(part => part.EntityId is not { } id || !live.Contains(id));
        doc.Properties = new Dictionary<string, JsonElement>(doc.Properties, StringComparer.OrdinalIgnoreCase)
        {
            [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(registry, CadJson.Options),
        };
    }
}
