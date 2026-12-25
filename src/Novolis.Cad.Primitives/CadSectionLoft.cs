using V=System.Numerics.Vector3;

namespace Novolis.Cad.Primitives;

/// <summary>Paired outer and inner section curves, with optional intermediate inner breaks.</summary>
public sealed record CadSection(float[][] Outer,float[][] Inner,float[][] EndOuter,float[][] EndInner,float[][][]? InnerBreaks=null,bool FanFromEnd=false);

internal sealed class CadSectionLoft
{
    internal CadBoundary Build(CadSection[] sections)
    {
        if(sections.Length<1 || sections[0].Outer.Length<2)throw new InvalidDataException("Missing sections");
        V[] Line(float[][] line)
        {
            if(line.Length!=sections[0].Outer.Length || line.Any(p=>p.Length!=3 || !p.All(float.IsFinite)))
                throw new InvalidDataException("Inconsistent sections");
            return line.Select(p=>new V(p[0],p[1],p[2])).ToArray();
        }
        for(int i=0;i<sections.Length;i++)
        {
            var a=sections[i];
            Band(Line(a.Outer),Line(a.Inner),Line(a.EndOuter),Line(a.EndInner),i==0,i==sections.Length-1,true,
                a.InnerBreaks?.Select(Line).ToArray(),a.FanFromEnd);
        }
        var edges=new HashSet<(int,int)>();
        double volume=0;
        foreach(var f in indices.Chunk(3))
        {
            for(int j=0;j<3;j++)
                if(!edges.Add((f[j],f[(j+1)%3])))throw new InvalidDataException("Repeated loft edge");
            V At(int j)=>points[f[j]]-points[0];
            volume+=V.Dot(At(0),V.Cross(At(1),At(2)));
        }
        if(!double.IsFinite(volume) || System.Math.Abs(volume)<=1e-8 || edges.Any(e=>!edges.Contains((e.Item2,e.Item1))))
            throw new InvalidDataException("Invalid section loft");
        if(volume<0)indices.Reverse();
        return new(points.Select(p=>new[]{p.X,p.Y,p.Z}).ToList(),indices);
    }

    readonly List<V> points=[];
    readonly List<int> indices=[];
    int Id(V p)
    {
        int i=points.IndexOf(p);
        if(i>=0)return i;
        points.Add(p);
        return points.Count-1;
    }
    public void Tri(V a,V b,V c)
    {
        if(a==b || a==c || b==c)return;
        if(V.Cross(b-a,c-a).Length()<=1e-10f)throw new InvalidDataException("Degenerate section");
        indices.AddRange([Id(a),Id(b),Id(c)]);
    }
    public void Quad(V a,V b,V c,V d)
    {
        Tri(a,b,c);
        Tri(a,c,d);
    }
    // Pair outward and inward polylines. The radial end faces are shared
    // between adjacent panels and absent inside an annular frame.
    public void Band(V[] a,V[] b,V[] c,V[] d,bool fore,bool aft,bool sides,V[][]? splits=null,bool aftFan=false)
    {
        for(int j=0;j<a.Length-1;j++)
        {
            int k=j+1;

            Quad(a[j],a[k],c[k],c[j]);
            var start=b;
            foreach(var finish in (splits??[]).Append(d))
            {
                Quad(start[j],finish[j],finish[k],start[k]);
                start=finish;
            }
            if(fore)Quad(a[j],b[j],b[k],a[k]);
            if(aft)Quad(c[j],c[k],d[k],d[j]);
        }
        if(!sides)return;
        if(splits==null || splits.Length==0)
        {
            Quad(a[0],c[0],d[0],b[0]);
            Quad(a[^1],b[^1],d[^1],c[^1]);
            return;
        }
        if(aftFan)
        {
            Tri(a[0],c[0],b[0]);Tri(a[^1],b[^1],c[^1]);
            var prev=b;
            foreach(var next in splits.Append(d))
            {
                Tri(c[0],next[0],prev[0]);Tri(c[^1],prev[^1],next[^1]);
                prev=next;
            }
            return;
        }
        Tri(a[0],c[0],d[0]);Tri(a[^1],d[^1],c[^1]);
        var last=b;
        foreach(var end in (splits??[]).Append(d))
        {
            Tri(a[0],end[0],last[0]);Tri(a[^1],last[^1],end[^1]);
            last=end;
        }
    }
}
