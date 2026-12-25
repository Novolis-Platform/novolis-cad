using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Either inline entities or a pinned, self-contained sibling document.</summary>
public sealed record CadDefinition(Guid Id, string Name, List<CadEntity>? Entities = null,
    string? Import = null, string? Sha256 = null);

public sealed record CadInstanceFinish(Guid? ShapeId, string? Material, float[]? Color);

/// <summary>Fixed translation in parent coordinates. Member keys are local definition IDs.</summary>
public sealed record CadInstance(Guid Id, Guid DefinitionId, string Name, float[] Translation,
    Dictionary<Guid,Guid> Members, Guid? LayerId = null, int Deck = 0,
    Dictionary<Guid,CadInstanceFinish>? Finishes = null,
    Dictionary<Guid,Dictionary<string,JsonElement>>? Properties = null, Guid? RootMember = null, Dictionary<string,JsonElement>? CommonProperties = null);

/// <summary>Expand one-level rigid mesh and box assemblies for ordinary editor, collider and rendering APIs.</summary>
public static class CadAssembly
{
    private sealed record Snapshot(Dictionary<Guid,string> Members);
    private static readonly ConditionalWeakTable<CadDocument,Snapshot> Expanded = new();

    public static CadDefinition Import(Guid id,string path)
    {
        var bytes=File.ReadAllBytes(path);
        return new(id,Parse(bytes).Name,Import:Path.GetFileName(path),Sha256:Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static CadDocument Parse(byte[] bytes) =>
        JsonSerializer.Deserialize<CadDocument>(bytes,CadJson.Options) ?? throw new InvalidDataException("Empty definition");

    private static List<CadEntity> Read(CadDefinition definition,CadDocument owner,string path)
    {
        if(definition.Import is not string file)
            return definition.Entities ?? throw new InvalidDataException("Missing local definition");
        if(definition.Entities!=null || file.IndexOfAny(['/', '\\', ':'])>=0 ||
            !file.EndsWith(".cadjson",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a sibling .cadjson file");
        var sibling=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,file);
        if(new FileInfo(sibling).LinkTarget!=null)throw new InvalidDataException("Linked definition path");
        var bytes=File.ReadAllBytes(sibling);
        if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(definition.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Definition revision requires approval: "+file);
        var child=Parse(bytes);
        if(child.Format!=owner.Format || child.SchemaVersion!=owner.SchemaVersion ||
            child.UnitScaleMeters!=owner.UnitScaleMeters || child.LinearUnit!=owner.LinearUnit ||
            JsonSerializer.Serialize(child.CoordinateSystem)!=JsonSerializer.Serialize(owner.CoordinateSystem) ||
            child.Instances?.Count>0 || child.Definitions?.Count>0 || child.ShapesDocument!=null || child.LayersDocument!=null)
            throw new InvalidDataException("Expected a self-contained definition with matching units and axes: "+file);
        return child.Entities;
    }

    private static string Signature(CadEntity e) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(e,CadJson.Options)));

    private static IEnumerable<CadEntity> Resolve(CadDocument doc,string path)
    {
        var definitions=(doc.Definitions??[]).ToDictionary(d=>d.Id,d=>Read(d,doc,path));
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
        e.Id=instance.Members[part.Id];
        e.Name=instance.Name+(part.Id==instance.RootMember || string.IsNullOrEmpty(part.Name)?"":"-"+part.Name);
        e.LayerId=instance.LayerId??part.LayerId;
        e.Deck=instance.Deck;
        if(part.ParentId is Guid parent)e.ParentId=instance.Members[parent];
        void Move(float[] point)
        {
            if(point.Length!=3)throw new InvalidDataException("Invalid coordinate");
            for(int axis=0;axis<3;axis++)point[axis]+=instance.Translation[axis];
        }
        if(e.Points is {Count:2})Move(e.Points[0]);
        else if(e.Points!=null || e.Kind=="box")throw new InvalidDataException("Expected centre and half extents");
        if(e.Kind=="mesh" && e.MeshVertices is not {Count:>0})throw new InvalidDataException("Missing mesh");
        foreach(var v in e.MeshVertices??[])Move(v);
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
        var members=Resolve(doc,path).ToList();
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
        if(doc.Definitions==null && doc.Instances==null && !Expanded.TryGetValue(doc,out _))
            return JsonSerializer.SerializeToUtf8Bytes(doc,CadJson.Options);
        Refresh(doc,path);
        var saved=doc.Entities;
        try
        {
            doc.Entities=Local(doc);
            return JsonSerializer.SerializeToUtf8Bytes(doc,CadJson.Options);
        }
        finally {doc.Entities=saved;}
    }
}
