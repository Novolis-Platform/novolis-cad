using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Primitives;

public sealed record CadBoundary(List<float[]> Vertices,List<int> Indices,CadBlock[]? Cells=null,List<float[]>? Bounds=null);
public sealed record CadGrating(string Grade,float[] Centre,int RunAxis,float Length,float Width,float Depth,
    float WebWidth,float BarWidth,float BarDepth,float Pitch)
{
    public List<WeldStock> Stock()=>CadWeldment.Grating(Grade,Centre,RunAxis,Length,Width,Depth,WebWidth,BarWidth,BarDepth,Pitch);
}

/// <summary>Source recipes stay on the entity. All downstream consumers see ordinary evaluated meshes.</summary>
public static class CadFeatureSolid
{
    // Bump for any change to topology, winding, numeric settings or payload format.
    const string Version="v2-orthogonal-5um-profile-10um-loft-1e-10";
    public static AsyncLocal<string?> CacheOverride { get; }=new();
    public static string CacheDirectory=>CacheOverride.Value??Environment.GetEnvironmentVariable("NOVOLIS_CAD_CACHE") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Novolis","Cad","geometry");

    // Little-endian single-precision triples and triangle indices. Validate lengths before allocation.
    static byte[] Encode(CadBoundary mesh)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(mesh.Vertices.Count);
        writer.Write(mesh.Indices.Count);
        writer.Write(mesh.Cells?.Length??0);
        writer.Write(mesh.Bounds?.Count??0);
        void Point(float[] p){foreach(float x in p)writer.Write(x);}
        foreach(var p in mesh.Vertices)Point(p);
        foreach(int i in mesh.Indices)writer.Write(i);
        foreach(var cell in mesh.Cells??[]){Point(cell.L);Point(cell.H);}
        foreach(var p in mesh.Bounds??[])Point(p);
        return stream.ToArray();
    }

    static CadBoundary? Decode(byte[] data)
    {
        if(data.Length<48)return null;
        using var reader=new BinaryReader(new MemoryStream(data,32,data.Length-32));
        int nv=reader.ReadInt32(),ni=reader.ReadInt32(),nc=reader.ReadInt32(),nb=reader.ReadInt32();
        if(nv<3 || ni<=0 || ni%3!=0 || nc<0 || nb is not (0 or 2) ||
            data.Length!=48+12L*nv+4L*ni+24L*nc+12L*nb)return null;
        float[] Point()=>[reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()];
        var vertices=new List<float[]>(nv);
        var indices=new List<int>(ni);
        for(int i=0;i<nv;i++)vertices.Add(Point());
        for(int i=0;i<ni;i++)
        {
            int id=reader.ReadInt32();
            if((uint)id>=nv)return null;
            indices.Add(id);
        }
        var cells=nc==0?null:new CadBlock[nc];
        for(int i=0;i<nc;i++)cells![i]=new(Point(),Point());
        return new(vertices,indices,cells,nb==0?null:[Point(),Point()]);
    }

    static CadBoundary Cached<T>(string kernel,T source,Func<CadBoundary> build)
    {
        var key=SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{Version,kernel,source}));
        string file;
        try
        {
            file=Path.Combine(CacheDirectory,Version,Convert.ToHexString(key)+".bin");
            if(File.Exists(file))
            {
                var data=File.ReadAllBytes(file);
                if(data.Length>32 && HMACSHA256.HashData(key,data.AsSpan(32)).AsSpan().SequenceEqual(data.AsSpan(0,32)) &&
                    Decode(data) is { } resultFromDisk)return resultFromDisk;
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            return build();
        }
        var result=build();
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var payload=Encode(result);
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    stream.Write(HMACSHA256.HashData(key,payload));
                    stream.Write(payload);
                }
                File.Move(temp,file,true);
            }
            finally { File.Delete(temp); }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return result;
    }

    public static CadBoundary Profile(JsonElement input)
    {
        var profile=input.Deserialize<CadProfile>()??throw new InvalidDataException("Missing profile");
        return Cached("profile",new{profile.Stock,Operations=profile.Operations.Select(t=>new{t.Region,t.Add})},profile.Build);
    }

    public static void Weld(CadEntity entity,IReadOnlyList<WeldStock> stock)
    {
        var value=Cached("weld",stock,()=>
        {
            var body=new CadEntity{Name=entity.Name};
            CadWeldment.Build(body,stock);
            return new(body.MeshVertices!,body.MeshIndices!,Bounds:body.Points);
        });
        entity.Kind="mesh";
        entity.Points=value.Bounds;
        entity.MeshVertices=value.Vertices;
        entity.MeshIndices=value.Indices;
        (entity.Properties??=new())["weldStock"]=JsonSerializer.SerializeToElement(stock);
    }

    public static void Rebuild(CadEntity entity)
    {
        if(entity.SolidKernel is not string kernel || entity.Properties?.TryGetValue(kernel,out var recipe)!=true)
            throw new InvalidDataException("Missing construction features on "+entity.Name);
        if(kernel is "weldStock" or "grating")
        {
            Weld(entity,kernel=="grating"?recipe.Deserialize<CadGrating>()!.Stock():recipe.Deserialize<WeldStock[]>()!);
            ApplyOffset(entity);
            return;
        }
        var result=kernel switch
        {
            "fittedProfile"=>Profile(recipe),
            "sections"=>Cached("sections",recipe,()=>new CadSectionLoft().Build(recipe.Deserialize<CadSection[]>()!)),
            _=>throw new InvalidDataException("Unknown solid kernel "+kernel)
        };
        entity.Kind="mesh";
        entity.MeshVertices=result.Vertices;
        entity.MeshIndices=result.Indices;
        ApplyOffset(entity);
    }

    static void ApplyOffset(CadEntity entity)
    {
        if(entity.SolidOffset is not { } delta)return;
        if(delta.Length!=3 || !delta.All(float.IsFinite))throw new InvalidDataException("Invalid solid offset");
        void Move(float[] p){for(int i=0;i<3;i++)p[i]+=delta[i];}
        foreach(var p in entity.MeshVertices!)Move(p);
        if(entity.SolidKernel is "weldStock" or "grating")Move(entity.Points![0]);
    }

    internal static CadEntity Source(CadEntity entity)
    {
        if(entity.SolidKernel==null)return entity;
        if(entity.Properties?.TryGetValue(entity.SolidKernel, out _)!=true)
        {
            var mesh=entity.ShallowCopy();
            mesh.SolidKernel=null;
            return mesh;
        }
        var copy=entity.ShallowCopy();
        copy.Properties=new(entity.Properties!);
        Rebuild(copy);
        static bool Equal(List<float[]>? a,List<float[]>? b)=>a!=null && b!=null && a.Count==b.Count &&
            a.Zip(b).All(p=>p.First.SequenceEqual(p.Second));
        if(entity.Kind!="mesh" || !Equal(copy.MeshVertices,entity.MeshVertices) ||
            entity.MeshIndices==null || !copy.MeshIndices!.SequenceEqual(entity.MeshIndices) ||
            (copy.SolidKernel is "weldStock" or "grating" && !Equal(copy.Points,entity.Points)))
            throw new InvalidDataException("Edit the features and rebuild before saving "+entity.Name);
        if(copy.SolidKernel=="grating")copy.Properties.Remove("weldStock");
        if(copy.SolidKernel is "grating" or "weldStock")copy.Points=null;
        copy.Kind="solid";
        copy.MeshVertices=null;
        copy.MeshIndices=null;
        return copy;
    }
}
