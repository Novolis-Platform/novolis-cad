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
    public List<string>? Tags { get; init; }
    public List<Guid>? SpaceIds { get; init; }
}

/// <summary>Expand nested rigid mesh and box assemblies for ordinary editor, collider and rendering APIs.</summary>
public static class CadAssembly
{
    private sealed record Snapshot(Dictionary<Guid,string> Members);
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

    private static List<CadEntity> Read(CadDefinition definition,CadDocument owner,string path,HashSet<string> active)
    {
        if(definition.Import is not string file)
            return definition.Entities ?? throw new InvalidDataException("Missing local definition");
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
        try {return [..child.Entities,..Resolve(child,sibling,active)];}
        finally {active.Remove(sibling);}
    }

    private static string Signature(CadEntity e) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(e,CadJson.Options)));

    private static IEnumerable<CadEntity> Resolve(CadDocument doc,string path,HashSet<string> active)
    {
        var definitions=(doc.Definitions??[]).ToDictionary(d=>d.Id,d=>Read(d,doc,path,active));
        var ids=new HashSet<Guid>();
        foreach(var instance in doc.Instances??[])
        {
            if(instance.Id==Guid.Empty || !ids.Add(instance.Id) || instance.Translation is not {Length:3} ||
                !instance.Translation.All(float.IsFinite) || !definitions.TryGetValue(instance.DefinitionId,out var parts))
                throw new InvalidDataException("Invalid placement "+instance.Name);
            var keys=parts.Select(p=>p.Id).ToHashSet();
            if(instance.RootMember is Guid root && !keys.Contains(root) || keys.Count==0 || keys.Count!=parts.Count || keys.Contains(Guid.Empty) || !keys.SetEquals(instance.Members.Keys) ||
                instance.Finishes?.Keys.Any(k=>!keys.Contains(k))==true || instance.Properties?.Keys.Any(k=>!keys.Contains(k))==true)
                throw new InvalidDataException("Invalid member map "+instance.Name);
            foreach(var part in parts)
                yield return Place(part,instance);
        }
    }

    private static CadEntity Place(CadEntity part,CadInstance instance)
    {
        if(part.Kind is not ("mesh" or "box") || part.A!=null || part.B!=null || part.Center!=null ||
            part.Min!=null || part.Max!=null || part.Footprint!=null || part.SpaceIds?.Count>0 ||
            part.Hooks?.Count>0 || part.HostWallId!=null || part.Leaves!=null || part.Travel!=null ||
            part.LeftId!=null || part.RightId!=null || part.TargetId!=null || part.CutterId!=null)
            throw new InvalidDataException("Unsupported placement geometry "+part.Name);
        var e=JsonSerializer.Deserialize<CadEntity>(JsonSerializer.SerializeToUtf8Bytes(part,CadJson.Options),CadJson.Options)!;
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
        var members=Resolve(doc,path,new(StringComparer.OrdinalIgnoreCase){Path.GetFullPath(path)}).ToList();
        var originals=Local(doc);
        var ids=originals.Select(e=>e.Id).ToHashSet();
        if(members.Any(e=>e.Id==Guid.Empty || !ids.Add(e.Id)))throw new InvalidDataException("Duplicate assembly member ID");
        var snapshot=new Snapshot(members.ToDictionary(e=>e.Id,Signature));
        doc.Entities=[..originals,..members];
        Expanded.AddOrUpdate(doc,snapshot);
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
                throw new InvalidDataException("Edit the definition or placement, not a resolved member: "+e.Name);
        }
        if(remaining.Count!=0)throw new InvalidDataException("Remove the placement instead of individual members");
        return local;
    }

    internal static byte[] Serialize(CadDocument doc,string path)
    {
        if(doc.Definitions!=null || doc.Instances!=null || Expanded.TryGetValue(doc,out _))Refresh(doc,path);
        var saved=doc.Entities;
        var definitions=doc.Definitions;
        try
        {
            doc.Entities=Local(doc).Select(CadFeatureSolid.Source).ToList();
            doc.Definitions=definitions?.Select(d=>d with { Entities=d.Entities?.Select(CadFeatureSolid.Source).ToList() }).ToList();
            return JsonSerializer.SerializeToUtf8Bytes(doc,CadJson.Options);
        }
        finally {doc.Entities=saved;doc.Definitions=definitions;}
    }
}
