using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace Novolis.Cad.Query;

/// <summary>Stable camera targeting in a prepared (possibly posed) scene.</summary>
public sealed class CadTargets(IEnumerable<CadTourSolid> solids)
{
    private readonly Dictionary<Guid,CadTourSolid> _objects=solids.ToDictionary(s=>s.EntityId);
    public Vector3 Point(Guid member,Vector3 offset=default)=>_objects[member].Center+offset;

    public static (float Yaw,float Pitch) Aim(Vector3 eye,Vector3 target)
    {
        var d=target-eye;
        if(d.LengthSquared()<1e-10f)throw new ArgumentException("Camera and target coincide");
        return (MathF.Atan2(d.X,d.Z)*180/MathF.PI,MathF.Asin(Vector3.Normalize(d).Y)*180/MathF.PI);
    }
}

/// <summary>Dependency cache for CPU raster previews without indirect illumination.
/// The caller supplies screen, overlay, font and rendering settings in the context.</summary>
public sealed class CadFrameCache
{
    private readonly (CadTourSolid Solid,byte[] Digest)[] _solids;
    private readonly string _root;
    private readonly string _context;
    private static readonly JsonSerializerOptions Options=new(){IncludeFields=true};

    public CadFrameCache(string root,IEnumerable<CadTourSolid> solids,string context,Func<CadTourSolid,string?>? texture=null)
    {
        _root=Directory.CreateDirectory(root).FullName;
        _context=context+"|"+typeof(CadWalkthrough).Assembly.ManifestModule.ModuleVersionId;
        _solids=solids.Select(s=>(s,SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { solid=s, texture=texture?.Invoke(s) },Options)))).ToArray();
    }

    // Labels and counters are composited after retrieving the clean raster.
    public string RasterKey(CadTourFrame frame,int width,int height,float focal) =>
        Key(frame with { Label="", Level="" },width,height,focal,"");

    public string Key(CadTourFrame frame,int width,int height,float focal,string overlay)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new{frame,width,height,focal,overlay,_context},Options));
        var f=frame.Forward;
        var a=frame.Yaw*MathF.PI/180;
        var right=new Vector3(MathF.Cos(a),0,-MathF.Sin(a));
        var up=Vector3.Cross(f,right);
        var x=f*(width*.5f/focal);
        var y=f*(height*.5f/focal);
        Vector3[] planes=[f,x+right,x-right,y+up,y-up];
        var normals=planes.Select(Vector3.Abs).ToArray();
        foreach(var (solid,digest) in _solids)
        {
            var delta=solid.Center-frame.Pos;
            bool outside=false;
            for(int i=0;i<planes.Length;i++)
            {
                if(Vector3.Dot(planes[i],delta)+Vector3.Dot(normals[i],solid.Half)<-.001f)
                {outside=true;break;}
            }
            if(!outside)hash.AppendData(digest);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public bool Render(string key,string output,Action<string> produce)
    {
        if(key.Length!=64 || !key.All(Uri.IsHexDigit))throw new ArgumentException("Invalid cache key");
        string image=Path.Combine(_root,key+".png"),receipt=image+".sha256";
        if(File.Exists(image) && File.Exists(receipt) && File.ReadAllText(receipt)==CadPublication.Hash(image))
        {
            File.Copy(image,output,true);
            return true;
        }
        var temp=image+"."+Guid.NewGuid().ToString("N")+".png";
        try
        {
            produce(temp);
            var digest=CadPublication.Hash(temp);
            File.Copy(temp,output,true);
            File.Move(temp,image,true);
            File.WriteAllText(receipt,digest);
            return false;
        }
        finally {File.Delete(temp);}
    }
}
