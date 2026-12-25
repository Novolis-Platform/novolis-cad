using System.Text.Json;

namespace Novolis.Cad.Primitives;

/// <summary>Axis-aligned stock in document metres. Grade is independent of the visible coating.</summary>
public sealed record WeldStock(string Feature, string Grade, float[] Low, float[] High);

/// <summary>Exact orthogonal union. Only outside faces survive, including the walls of through openings.</summary>
public static class CadWeldment
{
    /// <summary>Two full-length webs with a centred, constant-pitch bar pattern. Axis 0 or 2 is the run.</summary>
    public static List<WeldStock> Grating(string grade, float[] centre, int runAxis, float length,
        float width, float depth, float webWidth, float barWidth, float barDepth, float pitch)
    {
        if(runAxis is not (0 or 2) || centre.Length!=3 || width<=2*webWidth || webWidth<=0 ||
           barDepth<=0 || barDepth>=depth || barWidth<=0 || barWidth>=pitch || length<barWidth)
            throw new ArgumentException("Invalid grating section");
        int cross=2-runAxis;
        var stock=new List<WeldStock>();
        void Add(string name,float start,float end,float left,float right,float low,float high)
        {
            float[] Point(float x,float y,float z)
            {
                var p=centre.ToArray();
                p[runAxis]+=x;p[1]+=y;p[cross]+=z;
                return p;
            }
            stock.Add(new(name,grade,Point(start,low,left),Point(end,high,right)));
        }
        float h=width/2, seat=depth/2-barDepth;
        Add("web-left",-length/2,length/2,-h,-h+webWidth,-depth/2,seat);
        Add("web-right",-length/2,length/2,h-webWidth,h,-depth/2,seat);
        int count=1+(int)System.Math.Floor((length-barWidth)/pitch);
        for(int i=0;i<count;i++)
        {
            float at=(i-(count-1)*.5f)*pitch;
            Add("bar-"+i,at-barWidth/2,at+barWidth/2,-h,h,seat,depth/2);
        }
        return stock;
    }

    public static void Build(CadEntity body, IReadOnlyList<WeldStock> stock)
    {
        if (stock.Count == 0 || string.IsNullOrWhiteSpace(stock[0].Grade) ||
            stock.Any(s => s.Grade != stock[0].Grade || s.Low.Length != 3 || s.High.Length != 3 ||
                Enumerable.Range(0,3).Any(i => !float.IsFinite(s.Low[i]) || !float.IsFinite(s.High[i]) ||
                    s.High[i]-s.Low[i] <= 0.00001f)))
            throw new InvalidDataException("Invalid stock or incompatible base materials");

        // Collapse numerical noise from centre/half-extent conversion within 5 micrometres.
        var axes = new List<float>[3];
        var lookup = new Dictionary<float,int>[3];
        for (int a=0;a<3;a++)
        {
            axes[a]=[]; lookup[a]=[];
            foreach(var x in stock.SelectMany(s=>new[]{s.Low[a],s.High[a]}).Distinct().Order())
            {
                if(axes[a].Count==0 || x-axes[a][^1]>0.000005f) axes[a].Add(x);
                lookup[a][x]=axes[a].Count-1;
            }
        }
        var n=axes.Select(x=>x.Count-1).ToArray();
        if((long)n[0]*n[1]*n[2]>16_000_000)throw new InvalidDataException("Split this weldment into smaller sections");
        var occupied=new bool[n[0],n[1],n[2]];
        foreach(var s in stock)
            for(int i=lookup[0][s.Low[0]];i<lookup[0][s.High[0]];i++)
            for(int j=lookup[1][s.Low[1]];j<lookup[1][s.High[1]];j++)
            for(int k=lookup[2][s.Low[2]];k<lookup[2][s.High[2]];k++)
                occupied[i,j,k]=true;
        var vertices=new List<float[]>();
        var triangles=new List<int>();
        var ids=new Dictionary<(int,int,int),int>();
        var faces=new List<(int[] start,int[] end,int u,int v)>();
        int Vertex(int[] p)
        {
            var key=(p[0],p[1],p[2]);
            if(ids.TryGetValue(key,out int id))return id;
            ids.Add(key,vertices.Count);
            vertices.Add([axes[0][p[0]],axes[1][p[1]],axes[2][p[2]]]);
            return vertices.Count-1;
        }
        // Join coplanar cells. Save all rectangle corners before triangulating to avoid T junctions.
        for(int a=0;a<3;a++)
        {
            int u=(a+1)%3,v=(a+2)%3;
            var mask=new int[n[u],n[v]];
            var p=new int[3];
            bool Filled(int h)
            {
                p[a]=h;
                return h>=0 && h<n[a] && occupied[p[0],p[1],p[2]];
            }
            for(int h=0;h<=n[a];h++)
            {
                for(int i=0;i<n[u];i++)
                for(int j=0;j<n[v];j++)
                {
                    p[u]=i;p[v]=j;
                    mask[i,j]=(Filled(h-1)?1:0)-(Filled(h)?1:0);
                }
                for(int i=0;i<n[u];i++)
                for(int j=0;j<n[v];j++)
                {
                    int sign=mask[i,j];
                    if(sign==0)continue;
                    int b=i+1,c=j+1;
                    while(b<n[u] && mask[b,j]==sign)b++;
                    while(c<n[v])
                    {
                        int k=i;
                        while(k<b && mask[k,c]==sign)k++;
                        if(k<b)break;
                        c++;
                    }
                    for(int x=i;x<b;x++)for(int y=j;y<c;y++)mask[x,y]=0;
                    p[a]=h;p[u]=i;p[v]=j;
                    var start=p.ToArray();Vertex(p);
                    p[u]=b;Vertex(p);p[v]=c;Vertex(p);
                    var end=p.ToArray();p[u]=i;Vertex(p);
                    faces.Add((start,end,sign>0?u:v,sign>0?v:u));
                }
            }
        }
        foreach(var (start,end,u,v) in faces)
        {
            var p=start.ToArray();
            var ring=new List<int>();
            void Edge(int axis,int stop,int step)
            {
                while(p[axis]!=stop)
                {
                    if(ids.TryGetValue((p[0],p[1],p[2]),out int id))ring.Add(id);
                    p[axis]+=step;
                }
            }
            Edge(u,end[u],1);Edge(v,end[v],1);Edge(u,start[u],-1);Edge(v,start[v],-1);
            if(ring.Count==4)triangles.AddRange([ring[0],ring[1],ring[2],ring[0],ring[2],ring[3]]);
            else
            {
                int centre=vertices.Count;
                vertices.Add(Enumerable.Range(0,3).Select(i=>(axes[i][start[i]]+axes[i][end[i]])/2).ToArray());
                for(int i=0;i<ring.Count;i++)triangles.AddRange([centre,ring[i],ring[(i+1)%ring.Count]]);
            }
        }
        // Require a single connected boundary and exactly two opposed uses of each edge.
        var parent=Enumerable.Range(0,triangles.Count/3).ToArray();
        int Root(int x){while(x!=parent[x])x=parent[x]=parent[parent[x]];return x;}
        var edges=new Dictionary<(int,int),int>();
        for(int i=0;i<triangles.Count;i++)
        {
            int x=triangles[i],y=triangles[i%3==2?i-2:i+1];
            if(!edges.TryAdd((x,y),i/3))throw new InvalidDataException("Non-manifold edge in "+body.Name);
            if(edges.TryGetValue((y,x),out var other))parent[Root(i/3)]=Root(other);
        }
        if(edges.Keys.Any(e=>!edges.ContainsKey((e.Item2,e.Item1))) || parent.Any(x=>Root(x)!=Root(0)))
            throw new InvalidDataException("Disconnected or open weldment "+body.Name);
        body.SolidKernel="weldStock";
        body.SolidOffset=null;
        body.Kind="mesh";
        body.MeshVertices=vertices;body.MeshIndices=triangles;
        body.Points=[axes.Select(a=>(a[0]+a[^1])/2).ToArray(),axes.Select(a=>(a[^1]-a[0])/2).ToArray()];
        (body.Properties??=new())["weldStock"]=JsonSerializer.SerializeToElement(stock);
    }
}
