using V=System.Numerics.Vector3;
using Silk.NET.OpenGL;

namespace Novolis.Cad.Raylib;

// Approximate diffuse spill from the first visible surface of each fixture.
// Store low-frequency, camera-independent light in a bounded world-space grid.
sealed class RadianceGrid
{
    readonly V origin, extent;
    readonly int w,h,d;
    V[] energy;
    public RadianceGrid(IEnumerable<V> sources)
    {
        var lo=new V(float.MaxValue);
        var hi=new V(float.MinValue);
        foreach(var pos in sources.Append(V.Zero))
        {
            lo=V.Min(lo,pos);
            hi=V.Max(hi,pos);
        }
        origin=lo-new V(5);
        extent=hi+new V(5)-origin;
        var dimensions=V.Clamp(extent*4,new V(4),new V(320));
        (w,h,d)=((int)dimensions.X,(int)dimensions.Y,(int)dimensions.Z);
        energy=new V[w*h*d];
    }

    public void Deposit(V source,V flux)
    {
        var cell=(source-origin)/extent*new V(w,h,d);
        int x=(int)cell.X,y=(int)cell.Y,t=(int)cell.Z;
        if(x<0||x>=w||y<0||y>=h||t<0||t>=d)return;
        energy[(t*h+y)*w+x]+=flux;
    }

    public void Scatter(V source,V axis,V right,V flux,float[] depth,int size,float depthBias,float depthScale)
    {
        var up=V.Cross(axis,right);
        for(int j=1;j<size;j+=2)
        for(int i=1;i<size;i+=2)
        {
            float z=depthScale/(depthBias-depth[j*size+i]);
            if(z>15||z<.045f)continue;
            V dir=axis+right*((2*(i+.5f)/size-1)/.23f)+up*((2*(j+.5f)/size-1)/.23f);
            var cell=(source+dir*(z-.05f)-origin)/extent*new V(w,h,d);
            int x=(int)cell.X,y=(int)cell.Y,t=(int)cell.Z;
            if(x<0||x>=w||y<0||y>=h||t<0||t>=d)continue;
            // Cosine emission and the solid angle of the perspective texel.
            float r=dir.LengthSquared();
            energy[(t*h+y)*w+x]+=flux*(4/(.23f*.23f*size*size*MathF.PI*r*r));
        }
    }

    public unsafe uint Upload(GL gl,uint program)
    {
        var scratch=new V[energy.Length];
        for(int pass=0;pass<2;pass++)
        foreach(var (step,length) in new[]{(1,w),(w,h),(w*h,d)})
        {
            Parallel.For(0,d,z=>{
                for(int i=z*w*h;i<(z+1)*w*h;i++)
                {
                    int k=i/step%length;
                    var sum=V.Zero;
                    for(int j=System.Math.Max(-3,-k);j<=System.Math.Min(3,length-1-k);j++)
                        sum+=energy[i+j*step]*(4-System.Math.Abs(j));
                    scratch[i]=sum/16;
                }
            });
            (scratch,energy)=(energy,scratch);
        }
        gl.UseProgram(program);
        gl.Uniform3(gl.GetUniformLocation(program,"gridOrigin"),origin);
        gl.Uniform3(gl.GetUniformLocation(program,"gridExtent"),extent);
        gl.Uniform1(gl.GetUniformLocation(program,"irradiance"),4);
        var tex=gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture3D,tex);
        fixed(V* data=energy)
            gl.TexImage3D(TextureTarget.Texture3D,0,InternalFormat.Rgb16f,(uint)w,(uint)h,(uint)d,0,PixelFormat.Rgb,PixelType.Float,data);
        gl.TexParameter(TextureTarget.Texture3D,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture3D,TextureParameterName.TextureMagFilter,(int)GLEnum.Linear);
        return tex;
    }
}
