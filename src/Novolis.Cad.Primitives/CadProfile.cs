namespace Novolis.Cad.Primitives;

public sealed record CadBlock(float[] L,float[] H)
{
    internal bool Has(float[] p)=>Enumerable.Range(0,3).All(k=>p[k]>L[k] && p[k]<H[k]);
}

public sealed record CadProfileOperation(Guid Source,string Detail,CadBlock Region,bool Add);
public sealed record CadProfile(string Kind,CadBlock Stock,List<CadProfileOperation> Operations)
{
    internal const float Eps=.00001f;
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidDataException("Solid fit: "+reason);
    }
    // Partition on every tool face. Emit only exposed quads with shared vertices.
    internal CadBoundary Build()
    {
        var tools=Operations;
        var regions=tools.Select(t=>t.Region).Prepend(Stock).ToArray();
        Check(regions.All(b=>b.L.Length==3 && b.H.Length==3 && Enumerable.Range(0,3)
            .All(i=>float.IsFinite(b.L[i]) && float.IsFinite(b.H[i]) && b.H[i]>b.L[i])),"invalid block");
        var axes=new List<float>[3];
        for(int i=0;i<3;i++)
        {
            var line=axes[i]=new();
            foreach(float f in regions.SelectMany(b=>new[]{b.L[i],b.H[i]}).Order())
                if(line.Count==0 || f-line[^1]>Eps)line.Add(f);
        }
        var filled=new HashSet<(int,int,int)>();
        var pieces=new List<CadBlock>();
        float[] Point(int x,int y,int z)=>[axes[0][x],axes[1][y],axes[2][z]];
        for(int x=0;x<axes[0].Count-1;x++)
        for(int y=0;y<axes[1].Count-1;y++)
        for(int z=0;z<axes[2].Count-1;z++)
        {
            var lo=Point(x,y,z);var hi=Point(x+1,y+1,z+1);
            float[] p=[(lo[0]+hi[0])/2,(lo[1]+hi[1])/2,(lo[2]+hi[2])/2];
            if(!Stock.Has(p) && !tools.Any(t=>t.Add && t.Region.Has(p)))continue;
            if(tools.Any(t=>!t.Add && t.Region.Has(p)))continue;
            filled.Add((x,y,z));pieces.Add(new(lo,hi));
        }
        Check(pieces.Count>0,"empty profile");
        var vertices=new List<float[]>();var indices=new List<int>();
        var ids=new Dictionary<(int,int,int),int>();
        int Vertex(int[] q)
        {
            var key=(q[0],q[1],q[2]);
            if(ids.TryGetValue(key,out int id))return id;
            ids[key]=id=vertices.Count;vertices.Add(Point(q[0],q[1],q[2]));return id;
        }
        foreach(var (x,y,z) in filled.Order())
        for(int axis=0;axis<3;axis++)
        foreach(int sign in new[]{-1,1})
        {
            int[] q=[x,y,z];q[axis]+=sign;
            if(filled.Contains((q[0],q[1],q[2])))continue;
            if(sign<0)q[axis]++;
            int u=(axis+(sign>0?1:2))%3,v=(axis+(sign>0?2:1))%3;
            int a=Vertex(q);q[u]++;int b=Vertex(q);q[v]++;int c=Vertex(q);q[u]--;int d=Vertex(q);
            indices.AddRange([a,b,c,a,c,d]);
        }
        var edges=new Dictionary<(int,int),int>();
        for(int i=0;i<indices.Count;i+=3)
        for(int j=0;j<3;j++)
        {
            var k=(indices[i+j],indices[i+(j+1)%3]);
            edges[k]=edges.GetValueOrDefault(k)+1;
        }
        Check(edges.All(e=>e.Value==1 && edges.ContainsKey((e.Key.Item2,e.Key.Item1))),"open or non-manifold edge");
        return new(vertices,indices,pieces.ToArray());
    }

}
